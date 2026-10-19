using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace DnD.Multiplayer
{
    // Scene-local character adapter initialized by the player UI.
    // Fusion's runner and shared scene loading remain owned by DnDFusionSession.
    [DefaultExecutionOrder(350)]
    public sealed class DnDFusionBattleCharacters : MonoBehaviour
    {
        [Serializable]
        private sealed class Message
        {
            public int protocol = 3;
            public string kind, requestId, id, text;
            public int revision, value, expectedValue, sequence;
            public string field;
            public bool ok;
            public CharacterData character;
            public SharedCharacterRecord record;
        }
        private sealed class Pending
        {
            public string characterId;
            public bool combatEdit;
            public readonly TaskCompletionSource<Message> completion = new TaskCompletionSource<Message>();
            public readonly TaskCompletionSource<bool> released = new TaskCompletionSource<bool>();
            public string portrait, icon;
        }
        private sealed class SaveJob
        {
            public PlayerRef requester;
            public string requestId, characterId;
            public int owner;
            public int ownerEpoch, requesterEpoch;
            public float deadline;
            public SharedCharacterRecord record;
        }

        public bool Ready { get; private set; }
        public BattlePlayerCharacters Players { get; private set; }
        private DnDFusionSession session;
        private BattleCharacterAuthority authority;
        private readonly Dictionary<string, SharedCharacterRecord> known = new Dictionary<string, SharedCharacterRecord>(StringComparer.Ordinal);
        private readonly HashSet<string> importedHere = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        private readonly Dictionary<string, SaveJob> jobs = new Dictionary<string, SaveJob>();
        private readonly Dictionary<string, Message> replies = new Dictionary<string, Message>();
        private readonly Dictionary<int, float> nextSync = new Dictionary<int, float>();
        private readonly HashSet<string> busy = new HashSet<string>(StringComparer.Ordinal);
        private const float TimeoutSeconds = 30;
        private bool disposed;
        private int combatSequence;
        private readonly BattleCombatRequestWindow combatRequests = new BattleCombatRequestWindow();

        private IEnumerator Start()
        {
            Players = GetComponent<BattlePlayerCharacters>();
            session = DnDFusionSession.Current;
            if (Players == null || Players.roster == null || session == null || !session.Connected)
            { Debug.LogError("[DnD Fusion] Shared character controls require a connected BattleScene and a roster.", this); yield break; }
            foreach (string id in session.LocalImportedCharacterIds) importedHere.Add(id);
            session.BattleDataReceived += Receive;
            if (GetComponent<DnDFusionBattleImages>() == null) gameObject.AddComponent<DnDFusionBattleImages>();
            if (GetComponent<DnDFusionBattleMap>() == null) gameObject.AddComponent<DnDFusionBattleMap>();
            session.Changed += ParticipantsChanged;
            if (session.IsHost) { authority = new BattleCharacterAuthority(); Ready = true; }
            Players.rightPanel?.ApplyNetworkRole(session.IsHost);
            if (Players.picker?.openButton != null) Players.picker.openButton.interactable = true;
            Players.rightPanel?.sidebarTabs?.ShowRoster();
            while (!Ready && session != null && session.Connected && !disposed)
            {
                try { SendHost(new Message { kind = "sync" }); }
                catch (Exception error) { Debug.LogWarning("[DnD Fusion] Character sync: " + error.Message); }
                yield return new WaitForSecondsRealtime(3);
            }
            if (Ready)
            {
                if (Players.picker != null && Players.picker.IsOpen) Players.picker.Refresh();
                Debug.Log("[DnD Fusion] Shared character controls ready. Choose a local saved character.", this);
            }
        }

        public bool TryGetOwner(string id, out int owner)
        {
            owner = -1;
            if (!Ready || !known.TryGetValue(id ?? "", out var record) || record.removed) return false;
            owner = record.ownerPlayerId; return true;
        }
        public bool Owns(string id) => session != null && session.Connected && session.LocalPlayerId >= 0 &&
            known.TryGetValue(id ?? "", out var r) && !r.removed && r.ownerPlayerId == session.LocalPlayerId && importedHere.Contains(id);
        public bool CanEdit(string id) => Ready && session != null && session.Connected &&
            known.TryGetValue(id ?? "", out var r) && BattleCharacterAuthority.CanEdit(r, session.LocalPlayerId, session.IsHost);
        public int Revision(string id) => known.TryGetValue(id ?? "", out var r) ? r.revision : 0;
        public bool IsBusy(string id) => busy.Contains(id ?? "");
        public string OwnerName(string id)
        {
            if (!known.TryGetValue(id ?? "", out var r) || r.removed) return "";
            if (r.ownerPlayerId == session.LocalPlayerId) return "You";
            var player = session.Players.FirstOrDefault(p => p.id == r.ownerPlayerId);
            return player == null ? "Disconnected player" : player.name;
        }

        public async Task<string> ImportAsync(string id)
        {
            RequireReady();
            if (Players.roster.IsInRoster(id)) throw new InvalidOperationException("This character is already in the roster.");
            // Validate the selected local file and strip local image paths before transmission.
            var character = BattleCharacterAuthority.ValidateAndCopy(Players.Store.Load(id));
            session.RememberLocalCharacter(id); // Commit the binding before the host can accept the import.
            bool newBinding = importedHere.Add(id);
            try
            {
                await Request(new Message { kind = "import", id = id, character = character });
                CharacterSelectionManager.Instance?.Select(id);
                return "Character shared with the group: " + character.characterName + ".";
            }
            catch
            {
                if (newBinding && !Owns(id)) importedHere.Remove(id);
                throw;
            }
        }

        public async Task<string> RemoveAsync(string id)
        {
            RequireReady();
            if (!CanEdit(id)) throw new InvalidOperationException("Only the owner and DM can remove this player character from the roster.");
            var result = await Request(new Message { kind = "remove", id = id, revision = Revision(id) });
            return result.text;
        }

        public async Task<string> SaveAsync(CharacterData character, int expectedRevision, string portrait = null, string icon = null)
        {
            RequireReady();
            if (character == null || !CanEdit(character.id)) throw new InvalidOperationException("You do not have permission to save this character.");
            if ((!string.IsNullOrEmpty(portrait) || !string.IsNullOrEmpty(icon)) && !Owns(character.id))
                throw new InvalidOperationException("Only the owner can replace this character's local images.");
            var result = await Request(new Message { kind = "save", id = character.id, revision = expectedRevision,
                character = BattleCharacterAuthority.ValidateAndCopy(character) }, portrait, icon);
            return result.text;
        }

        public async Task<string> CombatValueAsync(string id, string field, int value, int expected, bool damage = false)
        {
            RequireReady();
            if (!CanEdit(id)) throw new InvalidOperationException("Only the owner and DM can change this character's combat values.");
            var result = await Request(new Message { kind = damage ? "damage" : "combatValue", id = id,
                field = field, value = value, expectedValue = expected, sequence = checked(++combatSequence) });
            return result.text;
        }
        public async Task WaitForCombatEditsAsync(string id)
        {
            foreach (var wait in pending.Values.Where(p => p.characterId == id && p.combatEdit).ToArray())
            {
                await wait.released.Task; // Request.finally has removed the per-character busy lock.
                var result = await wait.completion.Task;
                if (!result.ok) throw new InvalidOperationException(result.text);
            }
        }

        private void RequireReady()
        {
            if (!Ready || disposed || session == null || !session.Connected)
                throw new InvalidOperationException("Waiting for the shared character list. Please try again shortly.");
        }
        private async Task<Message> Request(Message request, string portrait = null, string icon = null)
        {
            if (!busy.Add(request.id)) throw new InvalidOperationException("A request for this character is already in progress.");
            request.requestId = Guid.NewGuid().ToString("N");
            var wait = new Pending { characterId = request.id, portrait = portrait, icon = icon,
                combatEdit = request.kind == "combatValue" || request.kind == "damage" };
            pending.Add(request.requestId, wait);
            try
            {
                SendHost(request);
                var timeout = Task.Delay(TimeSpan.FromSeconds(TimeoutSeconds));
                if (wait.combatEdit)
                {
                    // Retry the SAME request ID: the host's reply cache prevents double damage.
                    while (!wait.completion.Task.IsCompleted && !timeout.IsCompleted)
                    {
                        var retry = Task.Delay(TimeSpan.FromSeconds(5));
                        var completed = await Task.WhenAny(wait.completion.Task, timeout, retry);
                        if (completed == retry && !wait.completion.Task.IsCompleted && !timeout.IsCompleted) SendHost(request);
                    }
                }
                else await Task.WhenAny(wait.completion.Task, timeout);
                if (!wait.completion.Task.IsCompleted)
                {
                    const string text = "The request timed out. It may still complete; check the latest character values before retrying.";
                    wait.completion.TrySetResult(new Message { ok = false, text = text });
                    throw new TimeoutException(text);
                }
                var result = await wait.completion.Task;
                if (!result.ok) throw new InvalidOperationException(result.text);
                return result;
            }
            finally
            {
                wait.completion.TrySetResult(new Message { ok = false, text = "The character request could not be completed." });
                pending.Remove(request.requestId); busy.Remove(request.id);
                wait.released.TrySetResult(true);
            }
        }

        private void SendHost(Message message)
        {
            if (session.IsHost) HandleHost(session.Runner.LocalPlayer, message);
            else session.SendBattleDataToHost(Encode(message));
        }
        private void SendPlayer(PlayerRef target, Message message)
        {
            if (target == session.Runner.LocalPlayer) HandleClient(message);
            else if (session.Runner.ActivePlayers.Contains(target)) session.SendBattleDataToPlayer(target, Encode(message));
        }
        private static byte[] Encode(Message message)
        {
            var data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (data.Length > DnDFusionSession.MaximumBattleDataBytes)
                throw new FormatException("Character message is too large to transfer.");
            return data;
        }
        private void Receive(PlayerRef sender, byte[] data)
        {
            if (disposed || session == null || !session.Connected) return;
            try
            {
                var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(data));
                if (message == null || message.protocol != 3) return;
                if (session.IsHost) HandleHost(sender, message);
                else
                {
                    // Fusion 2.1.3 Simulation.Client.Connection2Player returns LocalPlayer.
                    // A legitimate server delivery can therefore identify THIS client here.
                    // Authenticate by topology and the server's no-forwarding config instead
                    // of comparing the callback PlayerRef with the DM's lobby row.
                    if (session.Runner.GameMode != GameMode.Client ||
                        (session.Runner.Config.Network.ReliableDataTransferModes &
                         NetworkConfiguration.ReliableDataTransfers.ClientToClientWithServerProxy) != 0)
                        throw new InvalidOperationException("Shared character sync requires a host session without client-to-client forwarding. Update both peers and create a new room.");
                    HandleClient(message);
                }
            }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        private void HandleHost(PlayerRef sender, Message message)
        {
            if (!Ready || !session.IsHost || !session.Runner.ActivePlayers.Contains(sender)) return;
            if (session.ParticipantIdentity(sender.PlayerId) == null) return;
            SynchronizeOwnership();
            if (message.kind == "sync")
            {
                if (nextSync.TryGetValue(sender.PlayerId, out float next) && Time.unscaledTime < next) return;
                nextSync[sender.PlayerId] = Time.unscaledTime + 2;
                foreach (var record in authority.Records) SendPlayer(sender, new Message { kind = "record", record = BattleCharacterAuthority.Copy(record) });
                SendPlayer(sender, new Message { kind = "ready" });
                return;
            }
            if (message.kind == "persisted") { CompleteSave(sender, message); return; }
            if (message.kind != "import" && message.kind != "save" && message.kind != "remove" && message.kind != "combatValue" && message.kind != "damage") return;
            if (!Guid.TryParseExact(message.requestId, "N", out _)) return;
            string replyKey = ReplyKey(sender, message.requestId);
            if (replies.TryGetValue(replyKey, out var previous)) { SendPlayer(sender, previous); return; }
            if (jobs.ContainsKey(message.requestId)) return;
            try
            {
                BattleCharacterAuthority.ValidateId(message.id);
                if (message.kind == "remove")
                {
                    if (jobs.Values.Any(j => j.characterId == message.id))
                        throw new InvalidOperationException("Wait for this character's original-file save to finish before removing it.");
                    var removed = authority.Remove(sender.PlayerId, sender == session.Runner.LocalPlayer, message.id, message.revision);
                    Players.tokenManager?.Network?.RemoveRosterToken(message.id);
                    Broadcast(removed);
                    Reply(sender, message.requestId, true, "Player character removed from the roster. The original saved character was kept.", removed);
                    return;
                }
                if (message.kind == "combatValue" || message.kind == "damage")
                {
                    if (jobs.Values.Any(j => j.characterId == message.id))
                        throw new InvalidOperationException("Wait for this character's original-file save to finish.");
                    if (!combatRequests.Accept(sender.PlayerId, message.sequence, session.ConnectionEpoch(sender.PlayerId)))
                        throw new InvalidOperationException("This combat command has already been processed. Check the latest values.");
                    var record = authority.CombatValue(sender.PlayerId, sender == session.Runner.LocalPlayer,
                        message.id, message.field, message.value, message.expectedValue, message.kind == "damage");
                    Broadcast(record);
                    Reply(sender, message.requestId, true, "Combat values shared. Use Save character to update the owner's original file.", record);
                    return;
                }
                if (message.character == null || message.id != message.character.id)
                    throw new InvalidOperationException("The character ID does not match the request.");
                if (message.kind == "import")
                {
                    if (Players.roster.IsInRoster(message.id))
                        throw new InvalidOperationException("This character ID is already in the roster. Choose a different character.");
                    var record = authority.Import(sender.PlayerId, message.character, session.ParticipantIdentity(sender.PlayerId));
                    Broadcast(record);
                    Reply(sender, message.requestId, true, "Character shared with the group.", record);
                    return;
                }
                var existing = authority.Find(message.id) ?? throw new InvalidOperationException("The character is not part of this session.");
                if (jobs.Values.Any(j => j.characterId == message.id))
                    throw new InvalidOperationException("Another save for this character is still in progress.");
                var updated = authority.Update(sender.PlayerId, sender == session.Runner.LocalPlayer, message.id, message.revision, message.character);
                Broadcast(updated);
                if (!session.Runner.ActivePlayers.Any(p => p.PlayerId == existing.ownerPlayerId))
                {
                    Reply(sender, message.requestId, true,
                        "Character updated in the session. The owner is offline; use Save character after they return to update the original file.", updated);
                    return;
                }
                var job = new SaveJob { requester = sender, requestId = message.requestId, characterId = message.id,
                    owner = updated.ownerPlayerId, ownerEpoch = session.ConnectionEpoch(updated.ownerPlayerId),
                    requesterEpoch = session.ConnectionEpoch(sender.PlayerId), deadline = Time.unscaledTime + 20, record = updated };
                jobs.Add(message.requestId, job);
                var owner = session.Runner.ActivePlayers.First(p => p.PlayerId == job.owner);
                SendPlayer(owner, new Message { kind = "persist", requestId = message.requestId, id = message.id, record = updated });
            }
            catch (Exception error)
            {
                jobs.Remove(message.requestId);
                var current = authority.Find(message.id);
                if (current != null) SendPlayer(sender, new Message { kind = "record", record = BattleCharacterAuthority.Copy(current) });
                Reply(sender, message.requestId, false, error.Message, current);
            }
        }

        private void Broadcast(SharedCharacterRecord record)
        {
            // Update this host's views as well; the authoritative copy is never a UI live object.
            try { Apply(record); }
            catch (Exception error) { Debug.LogException(error, this); }
            foreach (var player in session.Runner.ActivePlayers)
            {
                if (player == session.Runner.LocalPlayer) continue;
                try { SendPlayer(player, new Message { kind = "record", record = record }); }
                catch (Exception error) { Debug.LogWarning("[DnD Fusion] Could not send character snapshot: " + error.Message); }
            }
        }
        private void Reply(PlayerRef target, string requestId, bool ok, string text, SharedCharacterRecord record = null)
        {
            var message = new Message { kind = "result", requestId = requestId, ok = ok, text = text,
                record = record == null ? null : BattleCharacterAuthority.Copy(record) };
            if (replies.Count >= 256) replies.Clear();
            replies[ReplyKey(target, requestId)] = message;
            SendPlayer(target, message);
        }
        private string ReplyKey(PlayerRef player, string requestId) => session.ConnectionEpoch(player.PlayerId) + ":" + player.PlayerId + ":" + requestId;
        private void HandleClient(Message message)
        {
            switch (message.kind)
            {
                case "ready":
                    Ready = true;
                    if (Players.picker != null && Players.picker.IsOpen) Players.picker.Refresh();
                    return;
                case "record": Apply(message.record); return;
                case "persist": PersistOriginal(message); return;
                case "result":
                    if (message.record != null) Apply(message.record, !message.ok);
                    if (message.requestId != null && pending.TryGetValue(message.requestId, out var wait)) wait.completion.TrySetResult(message);
                    return;
            }
        }
        private void Apply(SharedCharacterRecord incoming, bool force = false)
        {
            if (incoming?.character == null || incoming.revision < 1) return;
            var clean = BattleCharacterAuthority.ValidateAndCopy(incoming.character);
            if (known.TryGetValue(clean.id, out var previous) &&
                (previous.revision > incoming.revision || (previous.revision == incoming.revision &&
                 (previous.ownerPlayerId != incoming.ownerPlayerId || previous.removed != incoming.removed || !force)))) return;
            var record = new SharedCharacterRecord { ownerPlayerId = incoming.ownerPlayerId, revision = incoming.revision,
                removed = incoming.removed, character = clean };
            known[clean.id] = record;
            if (record.removed)
            {
                Players.roster.ApplySharedPlayerRemoval(clean.id);
                if (Players.picker != null && Players.picker.IsOpen) Players.picker.Refresh();
                return;
            }
            var display = BattleCharacterAuthority.Clone(clean);
            if (BattleCharacterAuthority.CanWriteOriginal(record, session.LocalPlayerId, importedHere))
            {
                try { BattleCharacterPersistence.RestoreLocalImages(display, Players.Store.Load(display.id)); }
                catch (Exception error) { Debug.LogWarning("[DnD Fusion] Local character image metadata unavailable: " + error.Message); }
            }
            var entry = Players.roster.GetRoster().Find(e => e.characterData != null && e.characterData.id == display.id);
            if (entry == null)
            {
                Players.roster.AddPlayerCharacter(display, 0);
                entry = Players.roster.GetRoster().Find(e => e.characterData.id == display.id);
            }
            else if (!entry.isPlayerCharacter) throw new InvalidOperationException("A local NPC is using the imported character ID.");
            else JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(display), entry.characterData);
            entry.fusionOwnerPlayerId = record.ownerPlayerId;
            entry.fusionRevision = record.revision;
            Players.RefreshViews(entry.characterData);
            foreach (var panel in FindObjectsByType<DetailsPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                panel.RefreshSharedCharacter(entry.characterData);
        }
        private void PersistOriginal(Message request)
        {
            bool ok = false; string text; CharacterData saved = null;
            try
            {
                if (request.record?.character == null || request.id != request.record.character.id)
                    throw new InvalidOperationException("The character ID does not match the save request.");
                if (known.TryGetValue(request.id, out var latest) &&
                    (latest.removed || latest.revision > request.record.revision))
                    throw new InvalidOperationException("This save request was superseded by a newer session change.");
                pending.TryGetValue(request.requestId, out var localRequest);
                var edited = saved = BattleCharacterPersistence.SaveOwned(request.record, session.LocalPlayerId, importedHere,
                    Players.Store, localRequest?.portrait, localRequest?.icon);
                ok = true; text = "Saved to the owner's original character: " + edited.characterName + ".";
            }
            catch (Exception error) { text = "Character shared, but the original could not be saved: " + error.Message; Debug.LogException(error, this); }
            if (ok)
            {
                // Rendering failures cannot turn a successful disk commit into a reported save failure.
                try
                {
                    Apply(request.record);
                    var live = Players.roster.GetCharacterData(request.id);
                    if (live != null)
                    {
                        BattleCharacterPersistence.RestoreLocalImages(live, saved);
                        Players.RefreshViews(live);
                    }
                }
                catch (Exception error) { Debug.LogException(error, this); }
            }
            var response = new Message { kind = "persisted", requestId = request.requestId, id = request.id, ok = ok, text = text };
            if (session.IsHost) CompleteSave(session.Runner.LocalPlayer, response); else SendHost(response);
        }
        private void CompleteSave(PlayerRef sender, Message message)
        {
            if (message.requestId == null || !jobs.TryGetValue(message.requestId, out var job) ||
                sender.PlayerId != job.owner || session.ConnectionEpoch(sender.PlayerId) != job.ownerEpoch || message.id != job.characterId) return;
            jobs.Remove(message.requestId);
            ReplyToSaveJob(job, message.ok, message.text, job.record);
        }
        private void Update()
        {
            if (session == null || !session.IsHost || jobs.Count == 0) return;
            foreach (var job in jobs.Values.Where(j => Time.unscaledTime >= j.deadline ||
                !session.Runner.ActivePlayers.Any(p => p.PlayerId == j.owner)).ToArray())
            {
                jobs.Remove(job.requestId);
                ReplyToSaveJob(job, false,
                    "Character shared, but the owner did not confirm the original-file save. Check the original before retrying.", job.record);
            }
        }
        private void ReplyToSaveJob(SaveJob job, bool ok, string text, SharedCharacterRecord record)
        {
            if (session.ConnectionEpoch(job.requester.PlayerId) != job.requesterEpoch) return;
            Reply(job.requester, job.requestId, ok, text, record);
        }
        private void SynchronizeOwnership()
        {
            if (!Ready || authority == null || session == null || !session.IsHost) return;
            foreach (var record in authority.ReconcileOwners(session.ActivePlayerForIdentity))
            {
                // A pending disk-save confirmation never resumes on a new connection.
                foreach (var job in jobs.Values.Where(j => j.characterId == record.character.id).ToArray())
                {
                    jobs.Remove(job.requestId);
                    ReplyToSaveJob(job, false,
                        "Character ownership reconnected or went offline before the original-file save was confirmed. Check the original before retrying.", record);
                }
                Broadcast(record);
            }
            foreach (var job in jobs.Values.Where(j => session.ConnectionEpoch(j.requester.PlayerId) != j.requesterEpoch).ToArray())
                jobs.Remove(job.requestId);
        }
        private void ParticipantsChanged()
        {
            if (session == null || !session.Connected) return;
            SynchronizeOwnership();
            var first = known.Values.FirstOrDefault();
            if (first?.character != null) Players?.roster?.NotifyCharacterChanged(first.character.id);
            Players?.rightPanel?.RefreshCharacterViews();
        }
        private void OnDestroy()
        {
            disposed = true; Ready = false;
            if (session != null) { session.BattleDataReceived -= Receive; session.Changed -= ParticipantsChanged; }
            foreach (var request in pending.Values.ToArray()) request.completion.TrySetException(new InvalidOperationException("The session ended before the request completed."));
            pending.Clear(); jobs.Clear(); known.Clear(); importedHere.Clear();
        }
    }
}
