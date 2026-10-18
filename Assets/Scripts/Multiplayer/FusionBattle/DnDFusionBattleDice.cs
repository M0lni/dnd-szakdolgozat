using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fusion;
using UnityEngine;

namespace DnD.Multiplayer
{
    [DisallowMultipleComponent, DefaultExecutionOrder(450)]
    public sealed class DnDFusionBattleDice : MonoBehaviour
    {
        [Serializable]
        private sealed class Message
        {
            public int protocol = 1, revision, sequence;
            public string kind, requestId, text;
            public bool reveal, ok;
            public int[] counts, ids;
            public SharedDiceRoll record;
            public SharedDiceRoll[] records;
        }
        public bool Ready { get; private set; }
        public bool CanRoll => Ready && session != null && session.Connected && pending == null && Time.unscaledTime >= nextLocalRoll;
        private DiceRollerPanel panel;
        private DiceLogPanel log;
        private DnDFusionSession session;
        private BattleDiceAuthority authority;
        private readonly SortedDictionary<int, SharedDiceRoll> history = new SortedDictionary<int, SharedDiceRoll>();
        private readonly Dictionary<string, Message> replies = new Dictionary<string, Message>();
        private readonly Queue<string> replyOrder = new Queue<string>();
        private readonly Dictionary<int, float> nextSync = new Dictionary<int, float>();
        private Message pending;
        private int sequence, revision, localCutoff, lastOwnResult;
        private float nextHello, nextRetry, deadline, nextLocalRoll;
        private bool listening, renderDirty;

        private void Start()
        {
            panel = GetComponent<DiceRollerPanel>(); session = DnDFusionSession.Current;
            log = panel == null ? null : panel.diceLogPanel;
            if (panel == null || log == null || session == null || !session.Connected)
            { Report("Shared dice require the existing dice controls, dice log and connected session."); return; }
            session.DiceDataReceived += Receive; session.Changed += ApplyRole; log.Cleared += Cleared; listening = true;
            log.ReplaceSharedEntries(Array.Empty<string>());
            ApplyRole();
            if (session.IsHost) { authority = new BattleDiceAuthority(); Ready = true; }
            Debug.Log("[DnD Fusion] Shared dice protocol 1 initialized.", this);
        }
        private void ApplyRole()
        {
            if (panel == null || session == null) return;
            panel.ApplySharedRole(session.IsHost, session.Players.FirstOrDefault(p => p.id == session.LocalPlayerId)?.name ?? "Player");
        }
        public bool RequestRoll(int[] counts, bool reveal)
        {
            // Also safe for callers other than the existing panel. Expected validation
            // failures do not throw or touch an outstanding request.
            if (!BattleDiceAuthority.TryValidateCounts(counts, out _, out string validationError))
            { Report(validationError); return false; }
            if (!CanRoll) { Report(Ready ? "Wait for the previous roll or check the connection." : "Waiting for shared dice controls."); return false; }
            try
            {
                pending = new Message { kind = "roll", requestId = Guid.NewGuid().ToString("N"),
                    sequence = checked(++sequence), counts = (int[])counts.Clone(), reveal = reveal };
                deadline = Time.unscaledTime + 20; nextRetry = Time.unscaledTime + 3;
                nextLocalRoll = Time.unscaledTime + (float)BattleDiceAuthority.MinimumInterval;
                SendHost(pending);
                return true;
            }
            catch (Exception error) { pending = null; Report(error.Message); return false; }
        }
        private void SendHost(Message message)
        {
            if (session.IsHost) HandleHost(session.Runner.LocalPlayer, message);
            else session.SendDiceDataToHost(Encode(message));
        }
        private void SendPlayer(PlayerRef player, Message message)
        {
            if (player == session.Runner.LocalPlayer) HandleClient(message);
            else if (session.Runner.ActivePlayers.Contains(player)) session.SendDiceDataToPlayer(player, Encode(message));
        }
        private static byte[] Encode(Message message)
        {
            var data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (data.Length > DnDFusionSession.MaximumDiceDataBytes) throw new FormatException("The dice message is too large.");
            return data;
        }
        private void Receive(PlayerRef sender, byte[] data)
        {
            if (!listening || session == null || !session.Connected) return;
            try
            {
                if (session.IsHost && data.Length > 4096) return;
                var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(data));
                if (message == null || message.protocol != 1) return;
                if (session.IsHost) HandleHost(sender, message);
                else
                {
                    // Fusion 2.1.3 can label server deliveries with this client's PlayerRef.
                    if (session.Runner.GameMode != GameMode.Client ||
                        (session.Runner.Config.Network.ReliableDataTransferModes &
                         NetworkConfiguration.ReliableDataTransfers.ClientToClientWithServerProxy) != 0)
                        throw new InvalidOperationException("Shared dice require a host session without client-to-client forwarding.");
                    HandleClient(message);
                }
            }
            catch (Exception error) { Report(error.Message); }
        }
        private void HandleHost(PlayerRef sender, Message message)
        {
            if (!Ready || !session.IsHost || !session.Runner.ActivePlayers.Contains(sender)) return;
            if (message.kind == "sync")
            {
                if (nextSync.TryGetValue(sender.PlayerId, out float next) && Time.unscaledTime < next) return;
                nextSync[sender.PlayerId] = Time.unscaledTime + 2;
                bool dm = sender == session.Runner.LocalPlayer;
                int latest = authority.Revision(dm);
                // Comparing IDs repairs a missing earlier record even if a newer one
                // arrived first. Highest revision alone cannot detect that gap.
                bool complete = authority.HasHistory(dm, message.revision, message.ids);
                SendPlayer(sender, new Message { kind = complete ? "ready" : "history",
                    revision = latest, records = complete ? null : authority.History(dm) });
                return;
            }
            if (message.kind != "roll" || !Guid.TryParseExact(message.requestId, "N", out _)) return;
            string key = session.ConnectionEpoch(sender.PlayerId) + ":" + sender.PlayerId + ":" + message.requestId;
            if (replies.TryGetValue(key, out var previous)) { SendPlayer(sender, previous); return; }
            Message reply;
            try
            {
                var player = session.Players.FirstOrDefault(p => p.id == sender.PlayerId);
                if (player == null) throw new InvalidOperationException("Waiting for the connected player's lobby identity.");
                var record = authority.Roll(sender.PlayerId, player.name, sender == session.Runner.LocalPlayer,
                    message.reveal, message.requestId, message.sequence, message.counts, Time.unscaledTime, session.ConnectionEpoch(sender.PlayerId));
                Publish(record);
                reply = new Message { kind = "result", requestId = message.requestId, ok = true, record = record };
            }
            catch (Exception error)
            { reply = new Message { kind = "result", requestId = message.requestId, ok = false, text = error.Message }; }
            replies.Add(key, reply); replyOrder.Enqueue(key);
            while (replyOrder.Count > 512) replies.Remove(replyOrder.Dequeue());
            SendPlayer(sender, reply);
        }
        private void Publish(SharedDiceRoll record)
        {
            Accept(record);
            // A private DM result never enters a client packet or client history.
            if (!record.result.visibleToPlayers) return;
            foreach (var player in session.Runner.ActivePlayers)
                if (player != session.Runner.LocalPlayer)
                    try { SendPlayer(player, new Message { kind = "record", record = record }); }
                    catch (Exception error) { Debug.LogWarning("[DnD Fusion] Dice delivery: " + error.Message, this); }
        }
        private void HandleClient(Message message)
        {
            switch (message.kind)
            {
                case "ready": Ready = true; return;
                case "history":
                    if (message.revision < revision) return;
                    var records = message.records;
                    if (records == null || records.Length > BattleDiceAuthority.HistoryLimit || message.revision < 0) return;
                    var ids = new HashSet<int>();
                    foreach (var record in records)
                    {
                        BattleDiceAuthority.ValidateRoll(record);
                        if (!ids.Add(record.id) || record.id > message.revision ||
                            (!session.IsHost && !record.result.visibleToPlayers)) throw new FormatException("Invalid shared dice history.");
                    }
                    if ((records.Length == 0 && message.revision != 0) ||
                        (records.Length > 0 && records.Max(r => r.id) != message.revision)) return;
                    history.Clear();
                    foreach (var record in records) Accept(record);
                    revision = message.revision; Ready = true; renderDirty = true; return;
                case "record": Accept(message.record); return;
                case "result":
                    if (message.record != null) Accept(message.record);
                    if (pending == null || pending.requestId != message.requestId) return;
                    pending = null;
                    if (message.ok && message.record != null) panel.CompleteSharedRoll(message.record.result);
                    else Report(message.text ?? "The roll could not be completed.");
                    return;
            }
        }
        private void Accept(SharedDiceRoll record)
        {
            BattleDiceAuthority.ValidateRoll(record);
            if (!session.IsHost && !record.result.visibleToPlayers) throw new FormatException("A private roll cannot appear in the player log.");
            if (history.ContainsKey(record.id)) return;
            history.Add(record.id, BattleDiceAuthority.Copy(record));
            while (history.Count > BattleDiceAuthority.HistoryLimit) history.Remove(history.Keys.First());
            revision = Math.Max(revision, record.id); renderDirty = true;
            if (record.playerId == session.LocalPlayerId && record.id > lastOwnResult)
            { lastOwnResult = record.id; panel.ShowSharedTotal(record.result); }
        }
        private void Cleared() { localCutoff = revision; }
        private void Update()
        {
            if (!listening || session == null) return;
            panel.SetSharedAvailability(CanRoll);
            if (!session.Connected) return;
            if (!session.IsHost && Time.unscaledTime >= nextHello)
            {
                nextHello = Time.unscaledTime + 5;
                try { SendHost(new Message { kind = "sync", revision = revision, ids = history.Keys.ToArray() }); }
                catch (Exception error) { Report(error.Message); }
            }
            if (pending != null && Time.unscaledTime >= deadline)
            {
                pending = null; nextHello = 0;
                Report("No roll confirmation received. The result may still arrive; check the log before rolling again.");
            }
            else if (pending != null && Time.unscaledTime >= nextRetry)
            {
                nextRetry = Time.unscaledTime + 3;
                try { SendHost(pending); }
                catch (Exception error) { Report(error.Message); }
            }
            if (renderDirty)
            {
                renderDirty = false;
                log.ReplaceSharedEntries(history.Values.Where(r => r.id > localCutoff).Select(r => DiceLogFormatter.Format(r.result)));
            }
        }
        private void Report(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            FindFirstObjectByType<MapManager>()?.ImageFeedback(text, false);
            Debug.LogWarning("[DnD Fusion] " + text, this);
        }
        private void OnDestroy()
        {
            Ready = false;
            if (listening && session != null) { session.DiceDataReceived -= Receive; session.Changed -= ApplyRole; }
            if (log != null) log.Cleared -= Cleared;
            pending = null; listening = false;
        }
    }
}
