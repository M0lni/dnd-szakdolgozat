using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fusion;
using UnityEngine;
using DnD.CombatUI.Details;
using TMPro;

namespace DnD.Multiplayer
{
    [DisallowMultipleComponent, DefaultExecutionOrder(475)]
    public sealed class DnDFusionBattleMap : MonoBehaviour
    {
        [Serializable]
        private sealed class Message
        {
            public int protocol = 2, revision, epoch, index, partKind;
            public string kind, hash, requestId, text, drawingKind;
            public bool ok;
            public DrawingStroke stroke;
            public string[] remove, missing;
        }
        private sealed class Job
        {
            public byte kind;
            public int revision, index;
            public string hash;
            public byte[] bytes;
            public MapImageAsset asset;
            public bool awaiting;
            public float sentAt;
        }
        private sealed class Peer
        {
            public PlayerRef player;
            public BattleMapWire.Snapshot sent, applied;
            public int controls;
            public readonly List<Job> jobs = new List<Job>();
            public readonly Dictionary<string, float> requested = new Dictionary<string, float>();
            public float idleSince, nextReset, nextControl, lastImageSend;
        }
        private sealed class DrawingCommand { public PlayerRef player; public Message message; }
        public bool Ready { get; private set; }
        public int AppliedRevision { get; private set; }
        public int AppliedEpoch { get; private set; }
        public long SentBytes { get; private set; }
        public long ReceivedBytes { get; private set; }
        public int MissingImages => Ready && Manager != null ? Manager.GetMapData().imageAssets.Count(a => string.IsNullOrEmpty(a.encodedData)) : 0;
        public int WaitingChunks => peers.Values.Sum(p => p.jobs.Count(j => j.awaiting));
        public MapManager Manager { get; private set; }
        private DnDFusionSession session;
        private BattleMapWire.Snapshot current;
        private BattleMapWire.Document pending;
        private BattleMapImageCache cache;
        private BattleMapWire.Assembly mapAssembly;
        private readonly Dictionary<string, BattleMapWire.Assembly> imageAssemblies = new Dictionary<string, BattleMapWire.Assembly>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> nextNeed = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Queue<DrawingCommand> commands = new Queue<DrawingCommand>();
        private readonly HashSet<string> queuedCommands = new HashSet<string>();
        private readonly Dictionary<string, Message> replies = new Dictionary<string, Message>();
        private readonly Queue<Message> drawingRequests = new Queue<Message>();
        private Message awaitingDrawing;
        private float drawingSentAt;
        private long publishedVersion = -1;
        private string publishedName;
        private int nextRevision, cursor;
        private bool subscribed, wantsReset, acceptCurrentRevision;
        private float nextPublish, nextHello, nextMaintenance, nextApply, nextWarning, lastReceive, nextResetRequest, nextImages;
        private double budget = BattleMapWire.ChunkBytes * 2;
        private float budgetTime;
        private const double BytesPerSecond = 64 * 1024;
        private GameObject transferBox;
        private TMP_Text transferText;
        private float nextProgress;
        public string ImageTransferStatus
        {
            get
            {
                if (session == null || !session.Connected) return "Not connected";
                if (session.IsHost)
                {
                    var jobs = peers.Values.SelectMany(peer => peer.jobs).Where(job => job.kind == (byte)'I').ToArray();
                    if (jobs.Length == 0) return "No map images queued";
                    var job = jobs[0]; long total = job.bytes == null ? EncodedBytes(job.asset.encodedData) : job.bytes.Length;
                    return "Sharing map images • " + jobs.Length + " transfer(s), " + (total == 0 ? 0 : Math.Min(100, job.index * (long)BattleMapWire.ChunkBytes * 100 / total)) + "% acknowledged";
                }
                if (!Ready) return "Waiting for the DM's map…";
                if (MissingImages == 0) return "Map images ready";
                long received = imageAssemblies.Values.Sum(a => (long)a.ReceivedBytes), totalBytes = imageAssemblies.Values.Sum(a => (long)a.Total);
                return totalBytes == 0 ? "Waiting for " + MissingImages + " map image(s)…" :
                    "Downloading map image • " + (received * 100 / totalBytes) + "% (" + (received / 1024) + "/" + (totalBytes / 1024) + " KiB)";
            }
        }

        private IEnumerator Start()
        {
            session = DnDFusionSession.Current; Manager = FindFirstObjectByType<MapManager>();
            if (session == null || !session.Connected || Manager == null || !Manager.battleCopyMode) yield break;
            Manager.SetSharedMapRole(session.IsHost);
            while (!Manager.IsReady && session != null && session.Connected) yield return null;
            if (session == null || !session.Connected || !Manager.IsReady) yield break;
            cache = new BattleMapImageCache(BattleMapImageCache.DefaultFolder);
            session.MapDataReceived += Receive;
            Manager.SharedDrawingRequested += SubmitDrawing; Manager.SharedEraseRequested += SubmitErase;
            subscribed = true; budgetTime = lastReceive = Time.unscaledTime;
            Ready = session.IsHost;
            BuildProgressIndicator();
            if (!Ready) Manager.ImageFeedback("Waiting for the DM's shared map…");
            Debug.Log("[DnD Fusion] Shared map protocol 2: " + (session.IsHost ? "host" : "viewer") + ", acknowledged image chunks enabled.", this);
        }
        public bool PlayerHasCurrentMap(PlayerRef player)
        {
            if (session == null || !session.Connected || !session.IsHost || Manager == null || !Manager.IsReady) return false;
            if (player == session.Runner.LocalPlayer) return true;
            return peers.TryGetValue(player.PlayerId, out var peer) && peer.applied != null && peer.applied.document.epoch == Manager.WorkspaceEpoch;
        }
        private void Update()
        {
            if (!subscribed || session == null || !session.Connected || Manager == null || !Manager.IsReady) return;
            try
            {
                if (session.IsHost)
                {
                    if (!Manager.IsEditingGesture) ProcessDrawing();
                    if (Time.unscaledTime >= nextPublish && !Manager.IsEditingGesture &&
                        (current == null || publishedVersion != Manager.ModelVersion || publishedName != Manager.currentMapName)) Publish();
                    if (Time.unscaledTime >= nextMaintenance) MaintainPeers();
                    Pump();
                }
                else
                {
                    if (wantsReset && Time.unscaledTime >= nextResetRequest)
                    {
                        nextResetRequest = Time.unscaledTime + 5; nextHello = Time.unscaledTime + 5;
                        SendHost(new Message { kind = "reset", revision = AppliedRevision });
                    }
                    else if (!wantsReset && Time.unscaledTime >= nextHello)
                    { nextHello = Time.unscaledTime + 5; SendHost(new Message { kind = "hello", revision = AppliedRevision,
                        missing = Ready ? Manager.GetMapData().imageAssets.Where(a => string.IsNullOrEmpty(a.encodedData)).Select(a => a.id).ToArray() : Array.Empty<string>() }); }
                    if (Time.unscaledTime >= nextApply && pending != null && !Manager.IsEditingGesture) TryApply();
                    if (Ready && Time.unscaledTime >= nextImages) RequestImages();
                    PumpDrawing();
                    if ((mapAssembly != null || imageAssemblies.Count > 0) && Time.unscaledTime - lastReceive > 120) ResetClient();
                }
            }
            catch (Exception error) { Warn(error.Message); }
            UpdateProgress();
        }
        private void BuildProgressIndicator()
        {
            var rect = DetailUI.Rect("MapImageTransferStatus", Manager.scrollRect.viewport);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(10, -10); rect.sizeDelta = new Vector2(380, 36);
            var background = DetailUI.Background(rect, new Color(.08f, .08f, .08f, .88f)); background.raycastTarget = false;
            transferText = DetailUI.Label("Status", rect, "", 15); transferText.color = Color.white;
            var label = (RectTransform)transferText.transform; DetailUI.Stretch(label); label.offsetMin = new Vector2(8, 2); label.offsetMax = new Vector2(-8, -2);
            transferText.alignment = TextAlignmentOptions.MidlineLeft; transferText.textWrappingMode = TextWrappingModes.NoWrap; transferText.overflowMode = TextOverflowModes.Ellipsis;
            transferBox = rect.gameObject; transferBox.SetActive(false);
        }
        private void UpdateProgress()
        {
            if (Time.unscaledTime < nextProgress || transferBox == null) return;
            nextProgress = Time.unscaledTime + .25f;
            bool show = session.IsHost ? peers.Values.Any(peer => peer.jobs.Any(job => job.kind == (byte)'I')) : Ready && MissingImages > 0;
            transferBox.SetActive(show);
            if (show) { transferText.text = ImageTransferStatus; Manager.NetworkImageStatus(transferText.text); }
        }
        private void Publish()
        {
            nextPublish = Time.unscaledTime + .5f;
            var snapshot = BattleMapWire.Capture(Manager, checked(nextRevision + 1));
            nextRevision = snapshot.document.revision; current = snapshot;
            publishedVersion = Manager.ModelVersion; publishedName = Manager.currentMapName;
            AppliedRevision = nextRevision; AppliedEpoch = Manager.WorkspaceEpoch;
            foreach (var peer in peers.Values) Schedule(peer);
        }
        private void Schedule(Peer peer)
        {
            if (current == null || peer.applied?.document.revision == current.document.revision || peer.sent != null) return;
            peer.sent = current; peer.idleSince = Time.unscaledTime;
            // Metadata is small and takes priority over bulk map images.
            peer.jobs.Insert(0, new Job { kind = (byte)'M', revision = current.document.revision, hash = current.hash, bytes = current.compressed });
        }
        private void MaintainPeers()
        {
            nextMaintenance = Time.unscaledTime + 1;
            var active = new HashSet<int>(session.Runner.ActivePlayers.Select(p => p.PlayerId));
            foreach (int id in peers.Keys.Where(id => !active.Contains(id)).ToArray()) peers.Remove(id);
            foreach (var peer in peers.Values)
            {
                if (peer.sent != null && peer.jobs.All(j => j.kind != (byte)'M') && Time.unscaledTime - peer.idleSince > 30)
                { peer.sent = null; }
                Schedule(peer);
            }
        }
        private void Pump()
        {
            float now = Time.unscaledTime;
            budget = Math.Min(BattleMapWire.ChunkBytes * 2, budget + Math.Max(0, now - budgetTime) * BytesPerSecond); budgetTime = now;
            var active = peers.Values.Where(p => p.jobs.Count > 0).OrderBy(p => p.player.PlayerId).ToArray();
            if (active.Length == 0) return;
            cursor = (cursor + 1) % active.Length;
            var peer = active[cursor];
            // At most ONE unacknowledged bulk chunk per peer, including when new
            // metadata is inserted ahead of a previously started image job.
            var job = NextJob(peer);
            if (job.awaiting && now - job.sentAt < 30) return;
            if (!job.awaiting && job.kind == (byte)'I' && DnDFusionBattleImages.Current != null &&
                DnDFusionBattleImages.Current.QueuedImages > 0 && now - peer.lastImageSend < .25f) return;
            if (job.bytes == null) job.bytes = Convert.FromBase64String(job.asset.encodedData);
            int length = Math.Min(BattleMapWire.ChunkBytes, job.bytes.Length - job.index * BattleMapWire.ChunkBytes) + BattleMapWire.HeaderBytes;
            if (budget < length) return;
            byte[] packet = BattleMapWire.WriteChunk(job.kind, job.revision, job.hash, job.bytes, job.index);
            session.SendMapDataToPlayer(peer.player, packet); SentBytes += packet.Length; budget -= packet.Length;
            if (job.kind == (byte)'I')
            {
                peer.lastImageSend = now;
                if (job.index == 0) Debug.Log("[DnD Fusion] Sending map image " + job.hash.Substring(0, 12) + " to player " + peer.player.PlayerId + " (" + job.bytes.Length + " bytes).", this);
            }
            job.awaiting = true; job.sentAt = now; peer.idleSince = now;
        }
        private static Job NextJob(Peer peer) => peer.jobs.FirstOrDefault(j => j.awaiting) ?? peer.jobs[0];
        private static bool CanReceiveRevision(int incoming, int applied, bool recovering)
            => incoming > applied || recovering && incoming == applied;
        private static bool Acknowledge(Peer peer, int revision, int kind, string hash, int index, float now)
        {
            var job = peer.jobs.FirstOrDefault(j => j.awaiting && j.revision == revision && j.kind == kind && j.hash == hash && j.index == index);
            if (job == null) return false;
            job.awaiting = false; job.index++; peer.idleSince = now;
            if (job.index * BattleMapWire.ChunkBytes >= job.bytes.Length)
            { peer.jobs.Remove(job); if (job.kind == (byte)'I') peer.requested[job.hash] = now + 30; }
            return true;
        }
        private static byte[] Control(Message message)
        {
            byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            var bytes = new byte[json.Length + 1]; bytes[0] = (byte)'J'; Buffer.BlockCopy(json, 0, bytes, 1, json.Length);
            if (bytes.Length > DnDFusionSession.MaximumMapDataBytes) throw new FormatException("The shared drawing request is too large.");
            return bytes;
        }
        private void SendHost(Message message)
        { var bytes = Control(message); session.SendMapDataToHost(bytes); SentBytes += bytes.Length; }
        private void SendPlayer(PlayerRef player, Message message)
        { var bytes = Control(message); session.SendMapDataToPlayer(player, bytes); SentBytes += bytes.Length; }
        private void Receive(PlayerRef sender, byte[] data)
        {
            if (!subscribed || session == null || !session.Connected || data == null || data.Length == 0) return;
            ReceivedBytes += data.Length;
            try
            {
                if (session.IsHost)
                {
                    if (data[0] != (byte)'J' || data.Length > DnDFusionSession.MaximumMapDataBytes || sender == session.Runner.LocalPlayer || !session.Runner.ActivePlayers.Contains(sender)) return;
                    var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(data, 1, data.Length - 1));
                    if (message == null || message.protocol != 2) return;
                    HostControl(sender, message);
                }
                else
                {
                    if (session.Runner.GameMode != GameMode.Client ||
                        (session.Runner.Config.Network.ReliableDataTransferModes & NetworkConfiguration.ReliableDataTransfers.ClientToClientWithServerProxy) != 0)
                        throw new InvalidOperationException("Shared maps require a host session without client forwarding. Update both peers and create a new room.");
                    if (data[0] == (byte)'J')
                    {
                        var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(data, 1, data.Length - 1));
                        if (message?.protocol == 2 && message.kind == "drawingResult" && message.requestId == awaitingDrawing?.requestId)
                        {
                            if (!message.ok) Manager.ImageFeedback(message.text);
                            awaitingDrawing = null;
                        }
                        return;
                    }
                    var chunk = BattleMapWire.ReadChunk(data); lastReceive = Time.unscaledTime;
                    ClientChunk(chunk);
                    // ACK duplicate/obsolete chunks as well so an interrupted transfer
                    // cannot leave the sender's only in-flight slot occupied forever.
                    SendHost(new Message { kind = "part", revision = chunk.revision, partKind = chunk.kind, hash = chunk.hash, index = chunk.index });
                }
            }
            catch (Exception error)
            {
                Warn("Shared map: " + error.Message);
                if (!session.IsHost) ResetClient();
            }
        }
        private void HostControl(PlayerRef player, Message message)
        {
            if (!peers.TryGetValue(player.PlayerId, out var peer))
            {
                if (message.kind != "hello" || peers.Count >= 32) return;
                peer = new Peer { player = player }; peers.Add(player.PlayerId, peer);
            }
            if (Time.unscaledTime >= peer.nextControl) { peer.nextControl = Time.unscaledTime + 1; peer.controls = 0; }
            if (++peer.controls > 128) return;
            if (message.kind == "part")
            {
                Acknowledge(peer, message.revision, message.partKind, message.hash, message.index, Time.unscaledTime);
            }
            else if (message.kind == "ack" || message.kind == "hello")
            {
                if (peer.sent != null && message.revision == peer.sent.document.revision)
                {
                    peer.applied = peer.sent; peer.sent = null;
                    peer.jobs.RemoveAll(j => j.kind == (byte)'M' || !peer.applied.assets.ContainsKey(j.hash));
                }
                if (peer.applied != null && message.revision == peer.applied.document.revision && message.missing != null)
                    foreach (var hash in message.missing.Take(MapImageRules.MaximumAssets)) QueueImage(peer, hash, message.revision, Time.unscaledTime);
                Schedule(peer);
            }
            else if (message.kind == "reset" && Time.unscaledTime >= peer.nextReset)
            {
                peer.nextReset = Time.unscaledTime + 5; peer.jobs.Clear(); peer.requested.Clear(); peer.sent = null; peer.applied = null; Schedule(peer);
            }
            else if (message.kind == "need") QueueImage(peer, message.hash, message.revision, Time.unscaledTime);
            else if (message.kind == "drawing") QueueDrawing(player, message);
        }
        private static bool QueueImage(Peer peer, string hash, int revision, float now)
        {
            if (!BattleMapWire.ValidHash(hash)) return false;
            MapImageAsset asset = null;
            if (peer.applied != null) peer.applied.assets.TryGetValue(hash, out asset);
            if (asset == null && peer.sent != null) peer.sent.assets.TryGetValue(hash, out asset);
            if (asset == null || string.IsNullOrEmpty(asset.encodedData) || peer.jobs.Any(j => j.hash == hash)) return false;
            if (peer.requested.TryGetValue(hash, out float next) && now < next) return false;
            if (peer.jobs.Count >= MapImageRules.MaximumAssets + 1) return false;
            peer.requested[hash] = now + 30;
            peer.jobs.Add(new Job { kind = (byte)'I', revision = revision, hash = hash, asset = asset }); peer.idleSince = now;
            return true;
        }
        private void ClientChunk(BattleMapWire.Chunk chunk)
        {
            if (chunk.kind == (byte)'M')
            {
                if (!CanReceiveRevision(chunk.revision, AppliedRevision, acceptCurrentRevision) ||
                    mapAssembly != null && chunk.revision < mapAssembly.Revision || pending != null && chunk.revision <= pending.revision) return;
                if (mapAssembly == null || chunk.revision > mapAssembly.Revision) mapAssembly = new BattleMapWire.Assembly(chunk);
                wantsReset = false;
                if (!mapAssembly.Add(chunk)) return;
                var document = BattleMapWire.ReadDocument(mapAssembly.Complete(), chunk.revision);
                if (document.catalog != BattleMapWire.Catalog(Manager))
                    throw new InvalidOperationException("Map catalogs differ. Use the same tile/object catalogs and application version on both computers.");
                pending = document; mapAssembly = null; nextApply = 0;
            }
            else if (Ready)
            {
                var descriptor = Manager.GetMapData().imageAssets.Find(a => a.id == chunk.hash);
                if (descriptor == null || !string.IsNullOrEmpty(descriptor.encodedData)) return;
                if (!imageAssemblies.TryGetValue(chunk.hash, out var assembly))
                {
                    if ((long)imageAssemblies.Values.Sum(a => a.Total) + chunk.total > MapImageRules.MaximumTotalBytes)
                        throw new FormatException("Too many map image bytes in flight.");
                    assembly = new BattleMapWire.Assembly(chunk); imageAssemblies.Add(chunk.hash, assembly);
                    Debug.Log("[DnD Fusion] Receiving map image " + chunk.hash.Substring(0, 12) + " (" + chunk.total + " bytes).", this);
                }
                // The same immutable hash can be reused by a newer map snapshot.
                // Keep partial bytes even when the image job's revision changes.
                var imageChunk = chunk.revision == assembly.Revision ? chunk : new BattleMapWire.Chunk {
                    kind = chunk.kind, revision = assembly.Revision, index = chunk.index, count = chunk.count,
                    total = chunk.total, hash = chunk.hash, payload = chunk.payload };
                if (!assembly.Add(imageChunk)) return;
                byte[] bytes = assembly.Complete(); BattleMapImageCache.Validate(descriptor, bytes);
                long knownBytes = Manager.GetMapData().imageAssets.Where(a => !string.IsNullOrEmpty(a.encodedData)).Sum(a => EncodedBytes(a.encodedData));
                if (knownBytes + bytes.Length > MapImageRules.MaximumTotalBytes) throw new FormatException("Shared map images exceed the 24 MiB budget.");
                descriptor.encodedData = Convert.ToBase64String(bytes); imageAssemblies.Remove(chunk.hash);
                try { cache.Put(descriptor, bytes); } catch (Exception error) { Warn("Map image cache is unavailable; the image will stay in memory: " + error.Message); }
                try { Manager.RefreshSharedImages(); }
                catch (Exception error)
                {
                    descriptor.encodedData = null;
                    try { cache.Remove(descriptor.id); } catch (Exception) { /* In-memory retry remains available. */ }
                    throw new FormatException("Map image arrived but could not be displayed: " + error.Message);
                }
                ShowProgress();
                Debug.Log("[DnD Fusion] Received map image " + chunk.hash.Substring(0, 12) + " (" + bytes.Length + " bytes).", this);
            }
        }
        private void TryApply()
        {
            nextApply = Time.unscaledTime + .25f;
            var save = pending.map;
            var bare = new MapSaveData { schemaVersion = save.schemaVersion, mapSize = save.mapSize, cellBaseSize = save.cellBaseSize,
                groundFlat = save.groundFlat, objectIds = save.objectIds, textureIds = save.textureIds, drawings = save.drawings,
                imageAssets = new List<MapImageAsset>(), images = new List<MapImagePlacement>() };
            var model = MapPersistence.Decode(bare, save.cellBaseSize, out float cellSize, out _);
            foreach (var descriptor in save.imageAssets)
            {
                var copy = descriptor.Copy();
                var live = Manager.GetMapData().imageAssets.Find(a => a.id == copy.id && a.pixelWidth == copy.pixelWidth && a.pixelHeight == copy.pixelHeight);
                if (live != null && !string.IsNullOrEmpty(live.encodedData)) copy.encodedData = live.encodedData;
                else
                {
                    try { if (cache.TryRead(copy, out var bytes)) copy.encodedData = Convert.ToBase64String(bytes); }
                    catch (Exception error) { Warn("Map image cache read failed; downloading instead: " + error.Message); }
                }
                model.imageAssets.Add(copy);
            }
            if (model.imageAssets.Where(a => !string.IsNullOrEmpty(a.encodedData)).Sum(a => EncodedBytes(a.encodedData)) > MapImageRules.MaximumTotalBytes)
                throw new FormatException("Cached map images exceed the 24 MiB budget.");
            model.images = save.images.Select(image => image.Copy()).ToList();
            // Apply cells/drawings/placements NOW. Missing image bytes load later and
            // never block character import, token authority or subsequent map updates.
            Manager.ApplySharedSnapshot(model, cellSize, pending.name); Manager.SetSharedWorkspaceEpoch(pending.epoch);
            AppliedRevision = pending.revision; AppliedEpoch = pending.epoch; Ready = true; Manager.SetRemoteDrawingReady(true);
            pending = null; acceptCurrentRevision = false;
            var keep = new HashSet<string>(model.imageAssets.Where(a => string.IsNullOrEmpty(a.encodedData)).Select(a => a.id));
            foreach (var hash in imageAssemblies.Keys.Where(h => !keep.Contains(h)).ToArray()) imageAssemblies.Remove(hash);
            nextImages = 0;
            SendHost(new Message { kind = "ack", revision = AppliedRevision,
                missing = model.imageAssets.Where(a => string.IsNullOrEmpty(a.encodedData)).Select(a => a.id).ToArray() }); ShowProgress();
        }
        private void RequestImages()
        {
            nextImages = Time.unscaledTime + 1;
            foreach (var asset in Manager.GetMapData().imageAssets.Where(a => string.IsNullOrEmpty(a.encodedData)))
            {
                if (nextNeed.TryGetValue(asset.id, out float next) && Time.unscaledTime < next) continue;
                SendHost(new Message { kind = "need", revision = AppliedRevision, hash = asset.id }); nextNeed[asset.id] = Time.unscaledTime + 5;
            }
        }
        private void ShowProgress()
        {
            int missing = MissingImages;
            Manager.ImageFeedback(missing == 0 ? "Shared map ready. Drawings and permitted token controls are available." :
                "Shared map ready • downloading " + missing + " image(s). Characters, drawings and token controls remain available.");
        }
        private static long EncodedBytes(string value) => (long)value.Length / 4 * 3 - (value.EndsWith("==", StringComparison.Ordinal) ? 2 : value.EndsWith("=", StringComparison.Ordinal) ? 1 : 0);
        private void SubmitDrawing(DrawingStroke stroke)
        {
            try { EnqueueDrawing(new Message { drawingKind = "add", stroke = BattleDrawingRules.Prepare(stroke, Manager.mapSize, Manager.cellBaseSize) }); }
            catch (Exception error) { Warn(error.Message); }
        }
        private void SubmitErase(string[] hashes)
        {
            if (hashes == null) return;
            for (int i = 0; i < hashes.Length; i += BattleDrawingRules.MaximumRemovals)
                EnqueueDrawing(new Message { drawingKind = "erase", remove = hashes.Skip(i).Take(BattleDrawingRules.MaximumRemovals).ToArray() });
        }
        private void EnqueueDrawing(Message message)
        {
            if (!Ready || session.IsHost || drawingRequests.Count >= 32) { Warn("Wait for pending drawing requests before drawing again."); return; }
            message.kind = "drawing"; message.epoch = AppliedEpoch; message.requestId = Guid.NewGuid().ToString("N");
            Control(message); drawingRequests.Enqueue(message);
        }
        private void PumpDrawing()
        {
            if (awaitingDrawing == null && drawingRequests.Count > 0) { awaitingDrawing = drawingRequests.Dequeue(); drawingSentAt = -100; }
            if (awaitingDrawing == null || Time.unscaledTime - drawingSentAt < 15) return;
            SendHost(awaitingDrawing); drawingSentAt = Time.unscaledTime;
        }
        private void QueueDrawing(PlayerRef player, Message message)
        {
            if (!Guid.TryParseExact(message.requestId, "N", out _)) return;
            string key = player.PlayerId + ":" + message.requestId;
            if (replies.TryGetValue(key, out var reply)) { SendPlayer(player, reply); return; }
            if (queuedCommands.Contains(key)) return;
            if (commands.Count >= 64) { SendPlayer(player, new Message { kind = "drawingResult", requestId = message.requestId, text = "The drawing queue is busy. Try again shortly." }); return; }
            commands.Enqueue(new DrawingCommand { player = player, message = message }); queuedCommands.Add(key);
        }
        private void ProcessDrawing()
        {
            if (commands.Count == 0) return;
            var command = commands.Dequeue(); var message = command.message; string key = command.player.PlayerId + ":" + message.requestId;
            queuedCommands.Remove(key);
            if (!session.Runner.ActivePlayers.Contains(command.player)) return;
            var result = new Message { kind = "drawingResult", requestId = message.requestId };
            try
            {
                if (!PlayerHasCurrentMap(command.player) || message.epoch != Manager.WorkspaceEpoch) throw new InvalidOperationException("The map changed. Wait for the current map, then draw again.");
                if (message.drawingKind != "add" && message.drawingKind != "erase") throw new FormatException("Unknown drawing operation.");
                var action = BattleDrawingRules.Apply(Manager.GetMapData(), Manager.cellBaseSize,
                    message.drawingKind == "add" ? message.stroke : null, message.drawingKind == "erase" ? message.remove : null);
                Manager.RecordSharedDrawingAction(action); result.ok = true;
            }
            catch (Exception error) { result.text = error.Message; }
            if (replies.Count >= 512) replies.Clear(); replies[key] = result; SendPlayer(command.player, result);
        }
        private void ResetClient()
        {
            mapAssembly = null; pending = null; imageAssemblies.Clear(); nextNeed.Clear();
            // Keep the displayed map while accepting its exact revision again.
            // Otherwise a reset with no DM edit re-sends the same revision forever.
            acceptCurrentRevision = true; wantsReset = true;
        }
        private void Warn(string value)
        {
            if (Time.unscaledTime < nextWarning) return; nextWarning = Time.unscaledTime + 5;
            Debug.LogWarning("[DnD Fusion] " + value, this); Manager?.ImageFeedback(value);
        }
        private void OnDestroy()
        {
            if (subscribed && session != null) session.MapDataReceived -= Receive;
            if (Manager != null) { Manager.SharedDrawingRequested -= SubmitDrawing; Manager.SharedEraseRequested -= SubmitErase; Manager.SetRemoteDrawingReady(false); }
            if (transferBox != null) Destroy(transferBox);
            peers.Clear(); imageAssemblies.Clear(); drawingRequests.Clear(); commands.Clear(); current = null; pending = null;
        }
    }
}
