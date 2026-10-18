using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Fusion;
using UnityEngine;

namespace DnD.Multiplayer
{
    [DisallowMultipleComponent, DefaultExecutionOrder(450)]
    public sealed class DnDFusionBattleImages : MonoBehaviour
    {
        [Serializable]
        public sealed class Manifest
        {
            public string id, tokenHash = "", portraitHash = "";
            public int ownerPlayerId, revision, offerSequence;
            public bool removed;
        }
        [Serializable]
        private sealed class Message
        {
            public int protocol = 1;
            public string kind, hash;
            public Manifest manifest;
        }
        private sealed class Prepared
        {
            public string fingerprint;
            public Manifest offer;
            public float retry;
            public bool acknowledged;
        }
        private sealed class Outgoing { public PlayerRef target; public string hash, key; }
        public static DnDFusionBattleImages Current { get; private set; }
        public BattleImageCache Cache { get; private set; }
        public bool Ready { get; private set; }
        public long SentBytes { get; private set; }
        public long ReceivedBytes { get; private set; }
        public int ManifestCount => manifests.Count;
        public int QueuedImages => outgoing.Count;
        public const int MaximumRecords = 384;
        private DnDFusionSession session;
        private BattlePlayerCharacters players;
        private readonly Dictionary<string, Manifest> manifests = new Dictionary<string, Manifest>(StringComparer.Ordinal);
        private readonly Dictionary<string, Prepared> prepared = new Dictionary<string, Prepared>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> nextAsk = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<int, float> nextSync = new Dictionary<int, float>();
        private readonly Dictionary<string, float> sentAt = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly HashSet<string> queued = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<Outgoing> outgoing = new Queue<Outgoing>();
        private readonly Dictionary<string, HashSet<PlayerRef>> waiters = new Dictionary<string, HashSet<PlayerRef>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> sourceErrors = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> encodedSources = new Dictionary<string, string>(StringComparer.Ordinal);
        private int offerSequence;
        private float nextDownloads, budget = 512 * 1024;
        private float nextWarning;
        private bool disposed;

        private IEnumerator Start()
        {
            session = DnDFusionSession.Current; players = GetComponent<BattlePlayerCharacters>();
            if (session == null || !session.Connected || players?.roster == null) yield break;
            if (Current != null && Current != this) { Debug.LogError("[DnD Fusion] Only one shared image controller is supported per editor process.", this); yield break; }
            try { Cache = new BattleImageCache(BattleImageCache.DefaultFolder); }
            catch (Exception error) { Debug.LogWarning("[DnD Fusion] Image cache is unavailable: " + error.Message); yield break; }
            Current = this; session.ImageDataReceived += Receive;
            session.Changed += SynchronizeOwners;
            Ready = session.IsHost;
            StartCoroutine(PublishLoop());
            while (!disposed && session != null && session.Connected && !Ready)
            {
                SendHost(new Message { kind = "sync" });
                yield return new WaitForSecondsRealtime(3);
            }
            if (Ready) Debug.Log("[DnD Fusion] Image sharing ready. Cache: " + Cache.Folder, this);
        }
        public static bool TryGetPath(string id, bool icon, out string path)
        {
            path = null;
            var current = Current;
            if (current == null || current.session == null || !current.session.Connected || current.Cache == null ||
                !current.manifests.TryGetValue(id ?? "", out var manifest) || manifest.removed) return false;
            string hash = icon ? manifest.tokenHash : manifest.portraitHash;
            if (!current.Cache.Has(hash)) return false;
            path = current.Cache.FilePath(hash); return true;
        }
        private bool MayPublish(string id, PlayerRef publisher)
        {
            var entry = players.roster.GetRoster().Find(e => e?.characterData?.id == id);
            if (entry == null) return false;
            if (!entry.isPlayerCharacter) return publisher == session.Runner.LocalPlayer && session.IsHost;
            return players.Network != null && players.Network.TryGetOwner(id, out int owner) && owner == publisher.PlayerId;
        }
        private static bool Refers(Manifest m, string hash) => !m.removed && !string.IsNullOrEmpty(hash) && (m.tokenHash == hash || m.portraitHash == hash);
        private bool Referenced(string hash) => manifests.Values.Any(m => Refers(m, hash));
        private bool IconHash(string hash) => manifests.Values.Any(m => !m.removed && m.tokenHash == hash);
        private bool LocalSource(string hash) => prepared.Values.Any(p => p.offer.tokenHash == hash || p.offer.portraitHash == hash);
        private static bool ValidOptionalHash(string hash) => string.IsNullOrEmpty(hash) || BattleImageCache.ValidHash(hash);
        private static Manifest Copy(Manifest value) => JsonUtility.FromJson<Manifest>(JsonUtility.ToJson(value));

        private IEnumerator PublishLoop()
        {
            while (!disposed && session != null && session.Connected)
            {
                foreach (var entry in players.roster.GetRoster())
                {
                    if (disposed || session == null || !session.Connected) yield break;
                    if (entry?.characterData == null || (entry.isPlayerCharacter ? players.Network?.Owns(entry.characterData.id) != true : !session.IsHost)) continue;
                    try { Prepare(entry); }
                    catch (Exception error)
                    {
                        string id = entry.characterData.id, text = error.Message;
                        if (!sourceErrors.TryGetValue(id, out var old) || old != text)
                        { sourceErrors[id] = text; Debug.LogWarning("[DnD Fusion] Unable to share images for " + entry.characterData.characterName + ": " + text, this); }
                    }
                    yield return null; // At most one character's image preparation per frame.
                }
                if (session.IsHost)
                    foreach (var old in manifests.Values.Where(m => !m.removed && !players.roster.IsInRoster(m.id)).ToArray())
                    {
                        var removed = new Manifest { id = old.id, ownerPlayerId = old.ownerPlayerId, revision = checked(old.revision + 1), removed = true };
                        manifests[old.id] = removed; Broadcast(removed); Refresh(old.id);
                    }
                yield return new WaitForSecondsRealtime(1);
            }
        }
        private void Prepare(RosterManager.RosterEntry entry)
        {
            string id = entry.characterData.id;
            string token, portrait;
            if (entry.isPlayerCharacter)
            {
                // Only the locally imported owner reads Characters/<id>/data.json.
                var original = players.Store.Load(id);
                string folder = Path.GetDirectoryName(players.Store.FilePath(id));
                token = BattleImageCodec.SafePath(folder, original.iconFileName);
                portrait = BattleImageCodec.SafePath(folder, original.portraitFileName);
            }
            else
            {
                token = BattleImageCodec.SafePath(Application.streamingAssetsPath, entry.characterData.tokenImagePath);
                portrait = BattleImageCodec.SafePath(Application.streamingAssetsPath, entry.characterData.portraitImagePath);
                if (portrait != null && !File.Exists(portrait)) portrait = null;
            }
            if (token != null && !File.Exists(token)) token = null;
            if (portrait != null && !File.Exists(portrait)) portrait = null;
            // A character with just one image can still have a useful portrait and token.
            if (token == null) token = portrait;
            if (portrait == null) portrait = token;
            string fingerprint = BattleImageCodec.Fingerprint(token) + "\n" + BattleImageCodec.Fingerprint(portrait);
            if (!prepared.TryGetValue(id, out var value) || value.fingerprint != fingerprint ||
                (manifests.TryGetValue(id, out var published) && published.removed) ||
                (!string.IsNullOrEmpty(value.offer.tokenHash) && !Cache.Has(value.offer.tokenHash)) ||
                (!string.IsNullOrEmpty(value.offer.portraitHash) && !Cache.Has(value.offer.portraitHash)))
            {
                string iconHash = EncodeSource(token, true, !entry.isPlayerCharacter);
                string portraitHash = EncodeSource(portrait, false, !entry.isPlayerCharacter);
                value = new Prepared { fingerprint = fingerprint, offer = new Manifest { id = id, tokenHash = iconHash,
                    portraitHash = portraitHash, offerSequence = checked(++offerSequence) } };
                prepared[id] = value;
                sourceErrors.Remove(id);
            }
            if (!value.acknowledged && Time.unscaledTime >= value.retry)
            {
                value.retry = Time.unscaledTime + 5;
                SendHost(new Message { kind = "offer", manifest = value.offer });
            }
        }
        private string EncodeSource(string path, bool icon, bool allowWebP)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string key = BattleImageCodec.Fingerprint(path) + ":" + icon;
            if (encodedSources.TryGetValue(key, out var cached) && Cache.Has(cached)) return cached;
            byte[] bytes = BattleImageCodec.ReadAndEncode(path, icon, allowWebP);
            string hash = MapImageRules.Hash(bytes); Cache.Put(hash, bytes, icon);
            if (encodedSources.Count >= 512) encodedSources.Clear();
            encodedSources[key] = hash; return hash;
        }

        private static byte[] JsonPacket(Message message)
        {
            byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (json.Length > 4095) throw new FormatException("Image metadata exceeds its limit.");
            var packet = new byte[json.Length + 1]; packet[0] = (byte)'J'; Buffer.BlockCopy(json, 0, packet, 1, json.Length); return packet;
        }
        private void SendHost(Message message)
        {
            if (session.IsHost) HandleHost(session.Runner.LocalPlayer, message);
            else { var packet = JsonPacket(message); session.SendImageDataToHost(packet); SentBytes += packet.Length; }
        }
        private void SendPlayer(PlayerRef player, Message message)
        {
            if (player == session.Runner.LocalPlayer) HandleClient(message);
            else if (session.Runner.ActivePlayers.Contains(player))
            { var packet = JsonPacket(message); session.SendImageDataToPlayer(player, packet); SentBytes += packet.Length; }
        }
        private void Receive(PlayerRef sender, byte[] packet)
        {
            if (disposed || Cache == null || session == null || !session.Connected) return;
            try
            {
                ReceivedBytes += packet.Length;
                if (session.IsHost)
                { if (!session.Runner.ActivePlayers.Contains(sender)) return; }
                else if (session.Runner.GameMode != GameMode.Client ||
                    (session.Runner.Config.Network.ReliableDataTransferModes & NetworkConfiguration.ReliableDataTransfers.ClientToClientWithServerProxy) != 0)
                    throw new InvalidOperationException("Image sharing requires a host session without client-to-client forwarding.");
                if (packet.Length == 0) return;
                if (packet[0] == (byte)'P') { ReceiveBlob(sender, packet); return; }
                if (packet[0] != (byte)'J' || packet.Length > 4096) return;
                var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(packet, 1, packet.Length - 1));
                if (message == null || message.protocol != 1) return;
                if (session.IsHost) HandleHost(sender, message); else HandleClient(message);
            }
            catch (Exception error) { Debug.LogWarning("[DnD Fusion] Image transfer rejected: " + error.Message, this); }
        }
        private void HandleHost(PlayerRef sender, Message message)
        {
            SynchronizeOwners();
            if (message.kind == "sync")
            {
                if (nextSync.TryGetValue(sender.PlayerId, out float next) && Time.unscaledTime < next) return;
                nextSync[sender.PlayerId] = Time.unscaledTime + 2;
                foreach (var manifest in manifests.Values) SendPlayer(sender, new Message { kind = "manifest", manifest = manifest });
                SendPlayer(sender, new Message { kind = "ready" }); return;
            }
            if (message.kind == "offer")
            {
                var offer = message.manifest;
                if (offer == null || offer.offerSequence < 1 || !MayPublish(offer.id, sender) || !ValidOptionalHash(offer.tokenHash) || !ValidOptionalHash(offer.portraitHash)) return;
                BattleCharacterAuthority.ValidateId(offer.id);
                manifests.TryGetValue(offer.id, out var previous);
                if (previous != null && !previous.removed && previous.ownerPlayerId == sender.PlayerId && offer.offerSequence <= previous.offerSequence)
                { SendPlayer(sender, new Message { kind = "manifest", manifest = previous }); return; }
                if (previous == null && manifests.Count >= MaximumRecords) return;
                bool changed = previous == null || previous.removed || previous.ownerPlayerId != sender.PlayerId || previous.tokenHash != offer.tokenHash || previous.portraitHash != offer.portraitHash;
                var accepted = new Manifest { id = offer.id, ownerPlayerId = sender.PlayerId, tokenHash = offer.tokenHash ?? "", portraitHash = offer.portraitHash ?? "",
                    offerSequence = offer.offerSequence, revision = changed ? checked((previous?.revision ?? 0) + 1) : previous.revision };
                manifests[offer.id] = accepted;
                if (changed) { Broadcast(accepted); Refresh(accepted.id); }
                SendPlayer(sender, new Message { kind = "manifest", manifest = accepted });
                RequestOwner(accepted.tokenHash); RequestOwner(accepted.portraitHash);
                return;
            }
            if (message.kind == "get" && BattleImageCache.ValidHash(message.hash) && Referenced(message.hash))
            {
                if (Cache.Has(message.hash)) QueueBlob(sender, message.hash);
                else
                {
                    if (!waiters.TryGetValue(message.hash, out var set))
                    {
                        if (waiters.Count >= MaximumRecords * 2) return;
                        waiters[message.hash] = set = new HashSet<PlayerRef>();
                    }
                    set.Add(sender); RequestOwner(message.hash);
                }
            }
        }
        private void Broadcast(Manifest manifest)
        {
            foreach (var player in session.Runner.ActivePlayers)
                if (player != session.Runner.LocalPlayer)
                    try { SendPlayer(player, new Message { kind = "manifest", manifest = manifest }); }
                    catch (Exception error) { Debug.LogWarning("[DnD Fusion] Image metadata delivery: " + error.Message, this); }
        }
        private void HandleClient(Message message)
        {
            if (message.kind == "ready") { Ready = true; return; }
            if (message.kind == "need")
            {
                if (BattleImageCache.ValidHash(message.hash) && LocalSource(message.hash)) QueueBlob(default(PlayerRef), message.hash);
                return;
            }
            if (message.kind != "manifest") return;
            var incoming = message.manifest;
            if (incoming == null || incoming.revision < 1 || !ValidOptionalHash(incoming.tokenHash) || !ValidOptionalHash(incoming.portraitHash)) return;
            BattleCharacterAuthority.ValidateId(incoming.id);
            if (prepared.TryGetValue(incoming.id, out var own) && incoming.ownerPlayerId == session.LocalPlayerId && incoming.offerSequence == own.offer.offerSequence)
                own.acknowledged = true;
            if (session.IsHost) return;
            if (manifests.TryGetValue(incoming.id, out var previous) && previous.revision >= incoming.revision) return;
            if (previous == null && manifests.Count >= MaximumRecords) return;
            manifests[incoming.id] = Copy(incoming);
            Refresh(incoming.id); nextDownloads = 0;
        }
        private void RequestOwner(string hash)
        {
            if (!BattleImageCache.ValidHash(hash) || Cache.Has(hash)) return;
            if (nextAsk.TryGetValue("owner:" + hash, out float next) && Time.unscaledTime < next) return;
            var manifest = manifests.Values.FirstOrDefault(m => Refers(m, hash) && MayPublish(m.id, Player(m.ownerPlayerId)));
            if (manifest == null) return;
            var owner = Player(manifest.ownerPlayerId);
            if (!session.Runner.ActivePlayers.Contains(owner) || owner == session.Runner.LocalPlayer) return;
            nextAsk["owner:" + hash] = Time.unscaledTime + 5;
            SendPlayer(owner, new Message { kind = "need", hash = hash });
        }
        private PlayerRef Player(int id) => session.Runner.ActivePlayers.FirstOrDefault(p => p.PlayerId == id);
        private void QueueBlob(PlayerRef target, string hash)
        {
            string key = (session.IsHost ? target.PlayerId.ToString() : "host") + ":" + hash;
            if (queued.Contains(key) || sentAt.TryGetValue(key, out float last) && Time.unscaledTime < last + 10 || outgoing.Count >= 128) return;
            queued.Add(key); outgoing.Enqueue(new Outgoing { target = target, hash = hash, key = key });
        }
        private void ReceiveBlob(PlayerRef sender, byte[] packet)
        {
            if (packet.Length <= 65) return;
            string hash = Encoding.ASCII.GetString(packet, 1, 64);
            if (!BattleImageCache.ValidHash(hash) || !Referenced(hash)) return;
            if (session.IsHost && !manifests.Values.Any(m => Refers(m, hash) && m.ownerPlayerId == sender.PlayerId && MayPublish(m.id, sender))) return;
            byte[] data = new byte[packet.Length - 65]; Buffer.BlockCopy(packet, 65, data, 0, data.Length);
            Cache.Put(hash, data, IconHash(hash));
            Debug.Log("[DnD Fusion] Received image " + hash.Substring(0, 12) + " (" + data.Length + " bytes).", this);
            foreach (var manifest in manifests.Values.Where(m => Refers(m, hash)).ToArray()) Refresh(manifest.id);
            if (session.IsHost && waiters.TryGetValue(hash, out var waiting))
            {
                foreach (var player in waiting) if (session.Runner.ActivePlayers.Contains(player)) QueueBlob(player, hash);
                waiters.Remove(hash);
            }
        }
        private void Update()
        {
            try { Tick(); }
            catch (Exception error)
            {
                if (Time.unscaledTime < nextWarning) return;
                nextWarning = Time.unscaledTime + 5;
                Debug.LogWarning("[DnD Fusion] Image synchronization will retry: " + error.Message, this);
            }
        }
        private void Tick()
        {
            if (disposed || Cache == null || session == null || !session.Connected) return;
            budget = Mathf.Min(512 * 1024, budget + Time.unscaledDeltaTime * 256 * 1024);
            if (Time.unscaledTime >= nextDownloads)
            {
                nextDownloads = Time.unscaledTime + 2;
                foreach (string hash in manifests.Values.Where(m => !m.removed).SelectMany(m => new[] { m.tokenHash, m.portraitHash }).Where(BattleImageCache.ValidHash).Distinct().ToArray())
                {
                    if (Cache.Has(hash)) continue;
                    if (session.IsHost) RequestOwner(hash);
                    else if (!nextAsk.TryGetValue(hash, out float next) || Time.unscaledTime >= next)
                    { nextAsk[hash] = Time.unscaledTime + 5; SendHost(new Message { kind = "get", hash = hash }); }
                }
            }
            if (outgoing.Count == 0) return;
            var queuedImage = outgoing.Peek();
            if (Cache.Has(queuedImage.hash) && budget < new FileInfo(Cache.FilePath(queuedImage.hash)).Length + 65) return;
            if ((session.IsHost ? !Referenced(queuedImage.hash) || !session.Runner.ActivePlayers.Contains(queuedImage.target) : !LocalSource(queuedImage.hash)) || !Cache.TryRead(queuedImage.hash, out var bytes))
            { outgoing.Dequeue(); queued.Remove(queuedImage.key); return; }
            if (budget < bytes.Length + 65) return;
            outgoing.Dequeue(); queued.Remove(queuedImage.key);
            var packet = new byte[bytes.Length + 65]; packet[0] = (byte)'P';
            Encoding.ASCII.GetBytes(queuedImage.hash).CopyTo(packet, 1); Buffer.BlockCopy(bytes, 0, packet, 65, bytes.Length);
            try
            {
                if (session.IsHost) session.SendImageDataToPlayer(queuedImage.target, packet); else session.SendImageDataToHost(packet);
                budget -= packet.Length; SentBytes += packet.Length; sentAt[queuedImage.key] = Time.unscaledTime;
            }
            catch (Exception error) { Debug.LogWarning("[DnD Fusion] Image send will be retried: " + error.Message, this); }
        }
        private void Refresh(string id)
        {
            if (players == null) return;
            players.tokenManager?.FindTokenByCharacterId(id)?.RefreshIcon();
            if (CharacterSelectionManager.Instance?.SelectedCharacterId == id) players.rightPanel?.RefreshCharacterViews();
            foreach (var sheet in FindObjectsByType<CharacterSheetUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (sheet.CurrentCharacter?.id == id) sheet.RefreshBattleImages();
        }
        private void SynchronizeOwners()
        {
            if (disposed || session == null || !session.Connected || !session.IsHost || players?.Network == null) return;
            foreach (var previous in manifests.Values.Where(m => !m.removed).ToArray())
            {
                if (!players.Network.TryGetOwner(previous.id, out int owner) || owner == previous.ownerPlayerId) continue;
                var updated = Copy(previous);
                updated.ownerPlayerId = owner; updated.offerSequence = 0;
                updated.revision = checked(previous.revision + 1);
                manifests[updated.id] = updated;
                Broadcast(updated); Refresh(updated.id);
            }
        }
        private void OnDestroy()
        {
            disposed = true; Ready = false;
            if (session != null) { session.ImageDataReceived -= Receive; session.Changed -= SynchronizeOwners; }
            if (Current == this) Current = null;
            outgoing.Clear(); prepared.Clear(); manifests.Clear(); waiters.Clear(); queued.Clear(); encodedSources.Clear();
        }
    }
}
