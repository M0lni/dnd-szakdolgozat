using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fusion;
using UnityEngine;

namespace DnD.Multiplayer
{
    [DisallowMultipleComponent, DefaultExecutionOrder(400)]
    public sealed class DnDFusionBattleTokens : MonoBehaviour
    {
        [Serializable]
        public sealed class NpcRecord
        {
            public string id, baseName;
            public int revision;
            public bool removed;
            public CharacterData character;
            public int[] controllerPlayerIds = Array.Empty<int>();
        }
        [Serializable]
        private sealed class Message
        {
            public int protocol = 1;
            public string kind, requestId, id, text;
            public int x, y, revision, mapEpoch;
            public bool ok;
            public SharedTokenState token;
            public SharedTokenState[] tokens;
            public NpcRecord npc;
        }
        private sealed class Pending { public string id; public float deadline; }
        public const int MaximumActiveNpcs = 128;
        public const int MaximumNpcRecords = 256;
        public const int MaximumNpcBytes = 512 * 1024;
        public bool Ready { get; private set; }
        public TokenManager Manager { get; private set; }
        private DnDFusionSession session;
        private RosterManager roster;
        private BattleTokenAuthority authority;
        private readonly Dictionary<string, SharedTokenState> known = new Dictionary<string, SharedTokenState>(StringComparer.Ordinal);
        private readonly Dictionary<string, NpcRecord> npcs = new Dictionary<string, NpcRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> npcJson = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        private readonly Dictionary<string, Message> replies = new Dictionary<string, Message>();
        private readonly Dictionary<int, float> nextRequest = new Dictionary<int, float>();
        private readonly Dictionary<int, float> nextSync = new Dictionary<int, float>();
        private bool rosterDirty = true, disposed;
        private float nextRender, nextMaintenance;

        private IEnumerator Start()
        {
            Manager = GetComponent<TokenManager>();
            session = DnDFusionSession.Current;
            if (Manager == null || session == null || !session.Connected) yield break;
            roster = FindFirstObjectByType<RosterManager>();
            if (roster == null) { Report("Shared tokens require a RosterManager."); yield break; }
            session.TokenDataReceived += Receive;
            session.Changed += ParticipantsChanged;
            roster.OnRosterChanged += RosterChanged;
            if (session.IsHost) { authority = new BattleTokenAuthority(); Ready = true; }
            while (!disposed && session != null && session.Connected && !Ready)
            {
                try { SendHost(new Message { kind = "sync" }); }
                catch (Exception error) { Report("Waiting for shared tokens: " + error.Message); }
                yield return new WaitForSecondsRealtime(3);
            }
            if (Ready) Debug.Log("[DnD Fusion] Shared token controls ready.", this);
        }

        public bool CanControl(string id)
        {
            if (!Ready || session == null || !session.Connected) return false;
            return BattleTokenAuthority.CanControl(Entry(id), session.LocalPlayerId, session.IsHost);
        }
        public bool CanAddNpc(string id) => session != null && session.Connected && session.IsHost &&
            (npcs.ContainsKey(id) || npcs.Count < MaximumNpcRecords) && roster.GetAllMonsters().Count < MaximumActiveNpcs;
        private RosterManager.RosterEntry Entry(string id) => roster?.GetRoster().Find(e => e?.characterData?.id == id);

        public int[] NpcControllers(string id) => BattleNpcControlRules.CopyReceived(Entry(id)?.fusionControllerPlayerIds);
        public string ControlSummary(string id)
        {
            if (session == null) return "DM only";
            var names = NpcControllers(id).OrderBy(playerId => playerId == session.LocalPlayerId ? 0 : 1).Select(playerId => playerId == session.LocalPlayerId ? "You" :
                session.Players.FirstOrDefault(p => p.id == playerId)?.name ?? "Disconnected player").ToArray();
            return names.Length == 0 ? "DM only" : "DM + " + string.Join(", ", names);
        }
        public bool TrySetNpcControllers(string id, IEnumerable<int> requested, out string text)
        {
            try
            {
                // There is intentionally no client-to-host grant command. Only the local
                // DM UI may change this host-owned list; token requests cannot carry it.
                if (!Ready || session == null || !session.Connected || !session.IsHost)
                    throw new InvalidOperationException("Only the DM can change NPC control permissions.");
                var entry = Entry(id);
                if (entry?.characterData == null || entry.isPlayerCharacter)
                    throw new InvalidOperationException("Choose an NPC from the shared roster.");
                int[] controllers = BattleNpcControlRules.Validate(requested, session.Players.Where(p => !p.host).Select(p => p.id));
                if ((entry.fusionControllerPlayerIds ?? Array.Empty<int>()).SequenceEqual(controllers))
                { text = "NPC control permissions are unchanged."; return true; }
                entry.fusionControllerPlayerIds = controllers;
                roster.NotifyCharacterChanged(id);
                ReconcileNpcs();
                text = controllers.Length == 0 ? "Control returned to the DM only." : "NPC control permissions updated.";
                return true;
            }
            catch (Exception error) { text = error.Message; return false; }
        }
        public bool TrySetNpcControl(string id, int playerId, bool allow, out string text)
        {
            try
            {
                var ids = new HashSet<int>(NpcControllers(id));
                if (allow) ids.Add(playerId); else ids.Remove(playerId);
                return TrySetNpcControllers(id, ids, out text);
            }
            catch (Exception error) { text = error.Message; return false; }
        }

        public bool Request(string action, string id, int x = 0, int y = 0)
        {
            if (!CanControl(id)) { Report(Ready ? "You can control your own characters and NPCs assigned to you. The DM can control every token." : "Waiting for shared token controls."); return false; }
            if (pending.Values.Any(p => p.id == id)) { Report("Waiting for the previous token action."); return false; }
            var message = new Message { kind = action, id = id, x = x, y = y,
                revision = known.TryGetValue(id, out var previous) ? previous.revision : 0, requestId = Guid.NewGuid().ToString("N"),
                mapEpoch = FindFirstObjectByType<DnDFusionBattleMap>()?.AppliedEpoch ?? 0 };
            pending.Add(message.requestId, new Pending { id = id, deadline = Time.unscaledTime + 12 });
            try { SendHost(message); return true; }
            catch (Exception error) { pending.Remove(message.requestId); Report(error.Message); return false; }
        }
        private void RosterChanged() { rosterDirty = true; nextRender = 0; }
        private void SendHost(Message message)
        {
            if (session.IsHost) HandleHost(session.Runner.LocalPlayer, message);
            else session.SendTokenDataToHost(Encode(message));
        }
        private void SendPlayer(PlayerRef player, Message message)
        {
            if (player == session.Runner.LocalPlayer) HandleClient(message);
            else if (session.Runner.ActivePlayers.Contains(player)) session.SendTokenDataToPlayer(player, Encode(message));
        }
        private static byte[] Encode(Message message)
        {
            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (data.Length > DnDFusionSession.MaximumTokenDataBytes) throw new FormatException("Token message exceeds the transfer limit.");
            return data;
        }
        private void Receive(PlayerRef sender, byte[] data)
        {
            if (disposed || session == null || !session.Connected) return;
            try
            {
                // Requests are tiny. Large NPC state is only accepted on clients.
                if (session.IsHost && data.Length > 4096) return;
                var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(data));
                if (message == null || message.protocol != 1) return;
                if (session.IsHost) HandleHost(sender, message);
                else
                {
                    // Fusion 2.1.3 may label server delivery with this client's PlayerRef.
                    // The host-only send API and disabled client forwarding authenticate it.
                    if (session.Runner.GameMode != GameMode.Client ||
                        (session.Runner.Config.Network.ReliableDataTransferModes &
                         NetworkConfiguration.ReliableDataTransfers.ClientToClientWithServerProxy) != 0)
                        throw new InvalidOperationException("Shared tokens require a host session without client-to-client forwarding. Update both peers and create a new room.");
                    HandleClient(message);
                }
            }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        private void HandleHost(PlayerRef sender, Message message)
        {
            if (!Ready || !session.IsHost || !session.Runner.ActivePlayers.Contains(sender)) return;
            if (message.kind == "sync")
            {
                if (nextSync.TryGetValue(sender.PlayerId, out float next) && Time.unscaledTime < next) return;
                nextSync[sender.PlayerId] = Time.unscaledTime + 2;
                ReconcileNpcs();
                foreach (var npc in npcs.Values) SendPlayer(sender, new Message { kind = "npc", npc = npc });
                SendPlayer(sender, new Message { kind = "snapshot", tokens = authority.Snapshot() });
                return;
            }
            if (message.kind != "place" && message.kind != "move" && message.kind != "remove") return;
            if (!Guid.TryParseExact(message.requestId, "N", out _)) return;
            string key = sender.PlayerId + ":" + message.requestId;
            if (replies.TryGetValue(key, out var previous)) { SendPlayer(sender, previous); return; }
            try
            {
                if (sender != session.Runner.LocalPlayer && nextRequest.TryGetValue(sender.PlayerId, out float next) && Time.unscaledTime < next)
                    throw new InvalidOperationException("Please wait a moment before the next token action.");
                nextRequest[sender.PlayerId] = Time.unscaledTime + .1f;
                var entry = Entry(message.id);
                bool dm = sender == session.Runner.LocalPlayer;
                if (Manager.mapManager == null || !Manager.mapManager.IsReady) throw new InvalidOperationException("The DM's map is not ready.");
                var sharedMap = FindFirstObjectByType<DnDFusionBattleMap>();
                if (!dm && (sharedMap == null || !sharedMap.PlayerHasCurrentMap(sender) || message.mapEpoch != Manager.mapManager.WorkspaceEpoch))
                    throw new InvalidOperationException("Wait for the shared map to finish loading before controlling tokens.");
                // Movement is manual: no speed, distance or active-turn restriction.
                // The authority still checks ownership/NPC grants and map bounds.
                var updated = authority.Change(message.kind, message.id, message.x, message.y, message.revision,
                    sender.PlayerId, dm, entry, Manager.mapManager.GetMapData().mapSize);
                PublishToken(updated);
                Reply(sender, message, true, "Token " + (message.kind == "remove" ? "returned to the roster." : message.kind == "place" ? "placed." : "moved."), updated);
            }
            catch (Exception error) { Reply(sender, message, false, error.Message, authority.Find(message.id)); }
        }
        private void Reply(PlayerRef player, Message request, bool ok, string text, SharedTokenState state)
        {
            var result = new Message { kind = "result", requestId = request.requestId, id = request.id, ok = ok, text = text, token = state };
            if (replies.Count >= 256) replies.Clear();
            replies[player.PlayerId + ":" + request.requestId] = result;
            SendPlayer(player, result);
        }
        private void Broadcast(Message message)
        {
            // One small state update per action. No per-frame position streaming.
            foreach (var player in session.Runner.ActivePlayers)
                if (player != session.Runner.LocalPlayer)
                    try { SendPlayer(player, message); }
                    catch (Exception error) { Debug.LogWarning("[DnD Fusion] Token delivery: " + error.Message); }
        }
        private void PublishToken(SharedTokenState token)
        { AcceptToken(token); Broadcast(new Message { kind = "token", token = token }); }
        public void RemoveRosterToken(string id)
        {
            if (!Ready || session == null || !session.Connected || !session.IsHost) return;
            var removed = authority.ReturnToRoster(id);
            if (removed != null) PublishToken(removed);
        }
        private void HandleClient(Message message)
        {
            switch (message.kind)
            {
                case "snapshot":
                    if (message.tokens == null || message.tokens.Length > BattleTokenAuthority.MaximumTokens) return;
                    foreach (var token in message.tokens) AcceptToken(token);
                    Ready = true; return;
                case "token": AcceptToken(message.token); return;
                case "npc": if (!session.IsHost) AcceptNpc(message.npc); return;
                case "result":
                    if (message.token != null) AcceptToken(message.token);
                    if (message.requestId != null && pending.Remove(message.requestId)) Report(message.text, !message.ok);
                    return;
            }
        }
        private void AcceptToken(SharedTokenState token)
        {
            if (token == null || token.revision < 1) return;
            BattleCharacterAuthority.ValidateId(token.characterId);
            if (known.TryGetValue(token.characterId, out var previous) && previous.revision >= token.revision) return;
            if (previous == null && known.Count >= BattleTokenAuthority.MaximumTokens) return;
            known[token.characterId] = BattleTokenAuthority.Copy(token);
            Render(token);
        }
        private void Render(SharedTokenState token)
        {
            if (Manager == null) return;
            if (!token.onMap) { Manager.ApplySharedRemoval(token.characterId); return; }
            // Character and token channels can arrive in either order. LateUpdate retries
            // against the newest state after the roster/map has become available.
            Manager.ApplySharedToken(token);
        }

        public static CharacterData CopyNpc(CharacterData character)
        {
            if (character == null) throw new FormatException("NPC data is missing.");
            BattleCharacterAuthority.ValidateId(character.id);
            if (string.IsNullOrWhiteSpace(character.characterName) || character.characterName.Length > 256)
                throw new FormatException("NPC name must contain 1–256 characters.");
            string json = JsonUtility.ToJson(character);
            if (Encoding.UTF8.GetByteCount(json) > MaximumNpcBytes) throw new FormatException("NPC data exceeds the 512 KiB transfer limit.");
            var copy = JsonUtility.FromJson<CharacterData>(json);
            copy.portraitFileName = copy.iconFileName = copy.portraitHash = copy.iconHash = "";
            copy.portraitImagePath = copy.tokenImagePath = "";
            return copy;
        }
        private void ReconcileNpcs()
        {
            rosterDirty = false;
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in roster.GetAllMonsters())
            {
                if (entry?.characterData == null) continue;
                string id = entry.characterData.id;
                present.Add(id);
                try
                {
                    var copy = CopyNpc(entry.characterData);
                    int[] controllers = BattleNpcControlRules.CopyReceived(entry.fusionControllerPlayerIds);
                    string json = JsonUtility.ToJson(copy) + "\n" + entry.baseName + "\n" + string.Join(",", controllers);
                    if (npcJson.TryGetValue(id, out var old) && old == json) continue;
                    if (!npcs.ContainsKey(id) && npcs.Count >= MaximumNpcRecords) throw new InvalidOperationException("The battle has reached its NPC record limit.");
                    var record = new NpcRecord { id = id, baseName = entry.baseName, character = copy, controllerPlayerIds = controllers,
                        revision = npcs.TryGetValue(id, out var existing) ? checked(existing.revision + 1) : 1 };
                    npcs[id] = record; npcJson[id] = json;
                    Broadcast(new Message { kind = "npc", npc = record });
                }
                catch (Exception error) { Report("Unable to share NPC: " + error.Message); }
            }
            foreach (var old in npcs.Values.Where(n => !n.removed && !present.Contains(n.id)).ToArray())
            {
                var removed = new NpcRecord { id = old.id, removed = true, revision = checked(old.revision + 1) };
                npcs[old.id] = removed; npcJson.Remove(old.id);
                Broadcast(new Message { kind = "npc", npc = removed });
            }
        }
        private void AcceptNpc(NpcRecord record)
        {
            if (record == null || record.revision < 1) return;
            BattleCharacterAuthority.ValidateId(record.id);
            if (npcs.TryGetValue(record.id, out var previous) && previous.revision >= record.revision) return;
            if (previous == null && npcs.Count >= MaximumNpcRecords) return;
            if (!record.removed)
            {
                if (record.character?.id != record.id) throw new FormatException("The NPC ID does not match its record.");
                record.character = CopyNpc(record.character);
                record.controllerPlayerIds = BattleNpcControlRules.CopyReceived(record.controllerPlayerIds);
            }
            npcs[record.id] = record;
            roster.ApplySharedNpc(record);
            nextRender = 0;
        }
        private void LateUpdate()
        {
            if (!Ready || disposed || session == null || !session.Connected || roster == null) return;
            if (session.IsHost)
            {
                if (rosterDirty) ReconcileNpcs();
                if (Time.unscaledTime >= nextMaintenance && Manager.mapManager != null && Manager.mapManager.IsReady)
                {
                    nextMaintenance = Time.unscaledTime + .25f;
                    foreach (var token in authority.Snapshot())
                        if (token.onMap && (Entry(token.characterId) == null || !Manager.mapManager.GetMapData().ContainsCell(token.x, token.y)))
                            PublishToken(authority.ReturnToRoster(token.characterId));
                }
            }
            foreach (var request in pending.Where(p => Time.unscaledTime >= p.Value.deadline).ToArray())
            {
                pending.Remove(request.Key);
                Report("No token confirmation received. Check the connection and the map before trying again.");
            }
            if (Time.unscaledTime < nextRender) return;
            nextRender = Time.unscaledTime + .25f;
            foreach (var token in known.Values)
                if (token.onMap) Render(token);
        }
        private void Report(string text, bool error = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            // Token feedback is displayed through the shared map status area.
            if (Manager?.mapManager != null) Manager.mapManager.ImageFeedback(text, false);
            if (error) Debug.LogWarning("[DnD Fusion] " + text, this);
        }
        private void ParticipantsChanged()
        {
            if (!Ready || session == null || !session.Connected || !session.IsHost || roster == null) return;
            var connected = new HashSet<int>(session.Players.Where(p => !p.host).Select(p => p.id));
            foreach (var entry in roster.GetAllMonsters())
            {
                var old = entry.fusionControllerPlayerIds ?? Array.Empty<int>();
                var current = BattleNpcControlRules.RetainConnected(old, connected);
                if (old.SequenceEqual(current)) continue;
                entry.fusionControllerPlayerIds = current;
                roster.NotifyCharacterChanged(entry.characterData.id);
            }
        }
        private void OnDestroy()
        {
            disposed = true; Ready = false;
            if (session != null) { session.TokenDataReceived -= Receive; session.Changed -= ParticipantsChanged; }
            if (roster != null) roster.OnRosterChanged -= RosterChanged;
            pending.Clear(); known.Clear(); npcs.Clear(); npcJson.Clear();
        }
    }
}
