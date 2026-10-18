using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fusion;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Multiplayer
{
    [DisallowMultipleComponent, DefaultExecutionOrder(500)]
    public sealed class DnDFusionBattleCombat : MonoBehaviour
    {
        [Serializable]
        private sealed class Message
        {
            public int protocol = 2, revision, value, expectedValue;
            public string kind, requestId, text, id;
            public bool ok, hasValue, hadValue;
            public SharedCombatState state;
        }
        public bool Ready { get; private set; }
        public SharedCombatState State { get; private set; }
        public CombatManager Manager { get; private set; }
        private DnDFusionSession session;
        private RosterManager roster;
        private RightPanelManager right;
        private BattleCombatAuthority authority;
        private readonly Dictionary<string, Message> replies = new Dictionary<string, Message>();
        private readonly Dictionary<int, float> nextSync = new Dictionary<int, float>();
        private readonly Dictionary<int, float> nextAction = new Dictionary<int, float>();
        private readonly Queue<Message> queuedInitiatives = new Queue<Message>();
        private Message pending;
        private float nextHello, nextRetry, deadline, nextLocalTurn;
        private bool listening, rosterDirty;
        private RosterManager.RosterEntry Entry(string id) => roster?.GetRoster().Find(e => e?.characterData?.id == id);
        public bool CanStart => Ready && session != null && session.Connected && session.IsHost &&
            State.phase != BattleCombatAuthority.Active && State.entries.Length > 0;
        public bool CanEnd => Ready && session != null && session.Connected && session.IsHost && State.phase == BattleCombatAuthority.Active;
        public bool CanSetInitiative(string id) => Ready && session != null && session.Connected &&
            BattleCombatAuthority.MaySetInitiative(Entry(id), session.LocalPlayerId, session.IsHost);
        public bool CanEndTurn => Ready && pending == null && queuedInitiatives.Count == 0 && session != null && session.Connected &&
            (!session.IsHost || Time.unscaledTime >= nextLocalTurn) &&
            BattleCombatAuthority.MayEndTurn(State, Entry(State.currentId), session.LocalPlayerId, session.IsHost);

        private void Start()
        {
            Manager = GetComponent<CombatManager>(); session = DnDFusionSession.Current;
            roster = FindFirstObjectByType<RosterManager>(); right = FindFirstObjectByType<RightPanelManager>();
            if (session == null || !session.Connected || Manager == null || Manager.initiativeManager == null || roster == null)
            { Report("Shared combat requires a connected BattleScene, CombatManager, InitiativeManager and roster."); return; }
            session.CombatDataReceived += Receive; roster.OnRosterChanged += RosterChanged; listening = true;
            BuildControls();
            if (session.IsHost) { authority = new BattleCombatAuthority(); Publish(authority.Snapshot()); }
            else { Manager.ApplySharedPhase(CombatManager.EncounterState.Inactive); UpdateControls(); }
            Debug.Log("[DnD Fusion] Shared combat protocol 2: " + (session.IsHost ? "host" : "client") + ".", this);
        }
        private void BuildControls()
        {
            var bar = Manager.turnOrderBar == null ? null : Manager.turnOrderBar.GetComponent<TurnOrderBarUI>();
            if (bar == null) { Report("Shared combat requires the existing TurnOrderBarUI."); return; }
            bar.RefreshRoundCounter();
        }
        private void UpdateControls()
        {
            if (Manager == null) return;
            if (right?.startCombatButton != null) right.startCombatButton.interactable = CanStart;
            bool active = Ready && State.phase == BattleCombatAuthority.Active;
            if (Manager.turnOrderBar != null) Manager.turnOrderBar.GetComponent<TurnOrderBarUI>()?.RefreshRoundCounter();
            Manager.RefreshEndCombatControls();
            if (Manager.endTurnButton != null)
            {
                Manager.endTurnButton.SetActive(active);
                var button = Manager.endTurnButton.GetComponent<Button>(); if (button != null) button.interactable = CanEndTurn;
            }
        }
        private void Update()
        {
            if (!listening || session == null || !session.Connected) { UpdateControls(); return; }
            try
            {
                if (session.IsHost)
                {
                    if (rosterDirty)
                    {
                        rosterDirty = false;
                        var updated = authority.Prune(roster.GetRoster().Where(e => e?.characterData != null).Select(e => e.characterData.id));
                        if (State == null || updated.revision != State.revision) Publish(updated); else RefreshLocalView();
                    }
                }
                else
                {
                    if (rosterDirty) { rosterDirty = false; if (Ready) RefreshLocalView(); }
                    if (Time.unscaledTime >= nextHello)
                    { nextHello = Time.unscaledTime + 5; SendHost(new Message { kind = "sync", revision = State?.revision ?? 0 }); }
                    if (pending != null && Time.unscaledTime >= deadline)
                    { pending = null; queuedInitiatives.Clear(); nextHello = 0; right?.ApplySharedInitiatives(State); Report("No combat confirmation received. Check the current values before trying again."); }
                    else if (pending != null && Time.unscaledTime >= nextRetry)
                    { nextRetry = Time.unscaledTime + 5; SendHost(pending); }
                    if (pending == null && queuedInitiatives.Count > 0) BeginRequest(queuedInitiatives.Dequeue());
                }
            }
            catch (Exception error) { Report(error.Message); }
            UpdateControls();
        }
        private void RosterChanged() { rosterDirty = true; }
        private static byte[] Encode(Message message)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (bytes.Length > DnDFusionSession.MaximumCombatDataBytes) throw new FormatException("The combat snapshot exceeds its transfer limit.");
            return bytes;
        }
        private void SendHost(Message message) => session.SendCombatDataToHost(Encode(message));
        private void SendPlayer(PlayerRef player, Message message) => session.SendCombatDataToPlayer(player, Encode(message));
        private void Receive(PlayerRef sender, byte[] data)
        {
            if (!listening || session == null || !session.Connected || data == null || data.Length == 0) return;
            try
            {
                if (session.IsHost && (data.Length > 4096 || !session.Runner.ActivePlayers.Contains(sender) || sender == session.Runner.LocalPlayer)) return;
                var message = JsonUtility.FromJson<Message>(Encoding.UTF8.GetString(data));
                if (message == null || message.protocol != 2) return;
                if (session.IsHost) HandleHost(sender, message);
                else
                {
                    // Fusion 2.1.3 can report the local client PlayerRef for server
                    // delivery. Host-only sending plus disabled forwarding authenticates it.
                    if (session.Runner.GameMode != GameMode.Client ||
                        (session.Runner.Config.Network.ReliableDataTransferModes & NetworkConfiguration.ReliableDataTransfers.ClientToClientWithServerProxy) != 0)
                        throw new InvalidOperationException("Shared combat requires a host session without client forwarding.");
                    if (message.kind == "snapshot" && message.state != null) Accept(message.state);
                    else if (message.kind == "result" && pending != null && pending.requestId == message.requestId)
                    {
                        pending = null; if (message.state != null) Accept(message.state);
                        if (State != null) right?.ApplySharedInitiatives(State);
                        if (!message.ok) Report(message.text);
                        nextHello = 0;
                    }
                }
            }
            catch (Exception error) { Report("Shared combat: " + error.Message); }
        }
        private void HandleHost(PlayerRef player, Message message)
        {
            if (message.kind == "sync")
            {
                if (nextSync.TryGetValue(player.PlayerId, out float next) && Time.unscaledTime < next) return;
                nextSync[player.PlayerId] = Time.unscaledTime + 1;
                if (message.revision != State.revision) SendPlayer(player, new Message { kind = "snapshot", state = State });
                return;
            }
            if ((message.kind != "endTurn" && message.kind != "initiative") || !Guid.TryParseExact(message.requestId, "N", out _)) return;
            string key = player.PlayerId + ":" + message.requestId;
            if (replies.TryGetValue(key, out var reply)) { SendPlayer(player, reply); return; }
            reply = new Message { kind = "result", requestId = message.requestId };
            try
            {
                SharedCombatState updated;
                if (message.kind == "initiative")
                    updated = authority.SetInitiativeForController(message.id, message.hasValue ? (int?)message.value : null,
                        message.hadValue ? (int?)message.expectedValue : null, Entry(message.id), player.PlayerId, false);
                else
                {
                    if (nextAction.TryGetValue(player.PlayerId, out float next) && Time.unscaledTime < next)
                        throw new InvalidOperationException("Please wait before another turn action.");
                    nextAction[player.PlayerId] = Time.unscaledTime + .2f;
                    updated = authority.Advance(message.revision, Entry(State.currentId), player.PlayerId, false);
                }
                Publish(updated); reply.ok = true;
            }
            catch (Exception error) { reply.text = error.Message; }
            reply.state = State;
            if (replies.Count >= 256) replies.Clear(); replies[key] = reply; SendPlayer(player, reply);
        }
        private void Accept(SharedCombatState snapshot)
        {
            BattleCombatAuthority.Validate(snapshot);
            if (State != null && snapshot.revision <= State.revision) return;
            State = BattleCombatAuthority.Copy(snapshot); Ready = true; RefreshLocalView();
        }
        private void Publish(SharedCombatState snapshot)
        {
            if (State != null && snapshot.revision == State.revision) return;
            Accept(snapshot);
            var message = new Message { kind = "snapshot", state = State };
            foreach (var player in session.Runner.ActivePlayers)
                if (player != session.Runner.LocalPlayer)
                    try { SendPlayer(player, message); } catch (Exception error) { Report("Combat delivery will retry on synchronization: " + error.Message); }
        }
        private void RefreshLocalView()
        {
            Manager.initiativeManager.ApplySharedCombat(State, roster);
            Manager.ApplySharedPhase((CombatManager.EncounterState)State.phase);
            right?.ApplySharedInitiatives(State); UpdateControls();
        }
        private void HostAction(Func<SharedCombatState> action)
        {
            if (!Ready || session == null || !session.Connected || !session.IsHost) { Report("Only the DM can change combat setup."); return; }
            try { Publish(action()); } catch (Exception error) { Report(error.Message); }
        }
        public void SetInitiative(string id, int? value)
        {
            RequestInitiative(id, value, State?.entries.FirstOrDefault(e => e.id == id)?.initiative);
        }
        public void RequestInitiative(string id, int? value, int? expected)
        {
            if (!CanSetInitiative(id)) { Report("You can enter initiative only for characters you control."); if (State != null) right?.ApplySharedInitiatives(State); return; }
            if (session.IsHost)
            {
                HostAction(() => authority.SetInitiativeForController(id, value, expected, Entry(id), session.LocalPlayerId, true));
                right?.ApplySharedInitiatives(State); return;
            }
            if (queuedInitiatives.Count >= 16) { Report("Wait for the pending initiative changes before entering more values."); right?.ApplySharedInitiatives(State); return; }
            // Successive edits of the same actor follow the previous pending value;
            // unrelated actor/turn changes do not make this field stale.
            var previous = queuedInitiatives.LastOrDefault(m => m.id == id) ?? (pending?.kind == "initiative" && pending.id == id ? pending : null);
            if (previous != null) expected = previous.hasValue ? (int?)previous.value : null;
            var message = new Message { kind = "initiative", id = id, hasValue = value.HasValue, value = value ?? 0,
                hadValue = expected.HasValue, expectedValue = expected ?? 0, requestId = Guid.NewGuid().ToString("N") };
            queuedInitiatives.Enqueue(message);
            if (pending == null) BeginRequest(queuedInitiatives.Dequeue());
        }
        private void BeginRequest(Message message)
        {
            pending = message; deadline = Time.unscaledTime + 20; nextRetry = Time.unscaledTime + 5;
            try { SendHost(pending); }
            catch (Exception error) { pending = null; queuedInitiatives.Clear(); right?.ApplySharedInitiatives(State); Report(error.Message); }
            UpdateControls();
        }
        public void RemoveEntry(string id) => HostAction(() => authority.SetInitiative(id, null));
        public void ClearInitiatives() => HostAction(() => authority.Clear());
        public void StartCombat() => HostAction(() =>
        {
            Publish(authority.Prune(roster.GetRoster().Where(e => e?.characterData != null).Select(e => e.characterData.id)));
            return authority.Start();
        });
        public void EndCombat() => HostAction(() => authority.End());
        public void EndTurn()
        {
            if (!Ready) { Report("Waiting for shared combat synchronization."); return; }
            if (pending != null || queuedInitiatives.Count > 0) { Report("Waiting for combat confirmation."); return; }
            if (!CanEndTurn) { Report("Only the DM or a controller of the active character can end this turn."); return; }
            if (session.IsHost)
            {
                nextLocalTurn = Time.unscaledTime + .2f;
                HostAction(() => authority.Advance(State.revision, Entry(State.currentId), session.LocalPlayerId, true)); return;
            }
            BeginRequest(new Message { kind = "endTurn", revision = State.revision, requestId = Guid.NewGuid().ToString("N") });
        }
        private void Report(string text)
        {
            Debug.LogWarning("[DnD Fusion] " + text, this);
            Manager?.tokenManager?.mapManager?.ImageFeedback(text);
        }
        private void OnDestroy()
        {
            Ready = false;
            if (listening && session != null) session.CombatDataReceived -= Receive;
            if (listening && roster != null) roster.OnRosterChanged -= RosterChanged;
            replies.Clear(); nextSync.Clear(); nextAction.Clear(); queuedInitiatives.Clear(); pending = null;
        }
    }
}
