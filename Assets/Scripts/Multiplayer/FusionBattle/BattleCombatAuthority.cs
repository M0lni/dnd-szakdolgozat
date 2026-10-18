using System;
using System.Collections.Generic;
using System.Linq;

namespace DnD.Multiplayer
{
    [Serializable]
    public sealed class SharedCombatEntry
    {
        public string id;
        public int initiative;
    }
    [Serializable]
    public sealed class SharedCombatState
    {
        public int protocol = 2, revision = 1, phase, round;
        public string currentId;
        public SharedCombatEntry[] entries = Array.Empty<SharedCombatEntry>();
    }

    // Only the host owns this state machine. Snapshots carry IDs and initiative,
    // never character sheets, local paths, portraits or editable client state.
    public sealed class BattleCombatAuthority
    {
        public const int MaximumEntries = 192;
        public const int Inactive = 0, Active = 1;
        private SharedCombatState state = new SharedCombatState();
        public SharedCombatState Snapshot() => Copy(state);
        public static SharedCombatState Copy(SharedCombatState value) => new SharedCombatState
        {
            protocol = value.protocol, revision = value.revision, phase = value.phase,
            round = value.round, currentId = value.currentId,
            entries = value.entries.Select(e => new SharedCombatEntry { id = e.id, initiative = e.initiative }).ToArray()
        };
        public static void Validate(SharedCombatState value)
        {
            if (value == null || value.protocol != 2 || value.revision < 1 || value.phase < 0 || value.phase > 1 ||
                value.entries == null || value.entries.Length > MaximumEntries) throw new FormatException("Invalid combat snapshot.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int? previous = null;
            foreach (var entry in value.entries)
            {
                if (entry == null) throw new FormatException("Missing combat entry.");
                BattleCharacterAuthority.ValidateId(entry.id);
                if (!ids.Add(entry.id) || previous.HasValue && previous.Value < entry.initiative)
                    throw new FormatException("Invalid or unsorted combat entries.");
                previous = entry.initiative;
            }
            if (value.phase == Active ? value.round < 1 || !ids.Contains(value.currentId ?? "") :
                value.round != 0 || !string.IsNullOrEmpty(value.currentId)) throw new FormatException("Invalid current combat turn.");
        }
        private SharedCombatState Commit(SharedCombatState next)
        {
            next.revision = checked(state.revision + 1); Validate(next); state = next; return Snapshot();
        }
        public SharedCombatState SetInitiative(string id, int? value)
        {
            BattleCharacterAuthority.ValidateId(id);
            var before = state.entries.FirstOrDefault(e => e.id == id);
            if (value.HasValue && before?.initiative == value.Value || !value.HasValue && before == null) return Snapshot();
            var next = Snapshot();
            var rows = next.entries.Where(e => e.id != id).ToList();
            if (value.HasValue)
            {
                if (before != null)
                {
                    // Keep the original relative position when updating a tied value.
                    rows = next.entries.ToList(); rows.First(e => e.id == id).initiative = value.Value;
                }
                else rows.Add(new SharedCombatEntry { id = id, initiative = value.Value });
            }
            if (rows.Count > MaximumEntries) throw new InvalidOperationException("The initiative list is full.");
            next.entries = rows.OrderByDescending(e => e.initiative).ToArray();
            PreserveTurn(next); return Commit(next);
        }
        public static bool MaySetInitiative(RosterManager.RosterEntry entry, int player, bool dm) =>
            BattleTokenAuthority.CanControl(entry, player, dm);
        public SharedCombatState SetInitiativeForController(string id, int? value, int? expected,
            RosterManager.RosterEntry entry, int player, bool dm)
        {
            if (entry?.characterData?.id != id || !MaySetInitiative(entry, player, dm))
                throw new InvalidOperationException("You can enter initiative only for characters you control.");
            int? previous = state.entries.FirstOrDefault(e => e.id == id)?.initiative;
            if (previous != expected)
                throw new InvalidOperationException("This initiative changed while you were editing it. Check the updated value and try again.");
            return SetInitiative(id, value);
        }
        public SharedCombatState Prune(IEnumerable<string> present)
        {
            var ids = new HashSet<string>(present, StringComparer.Ordinal);
            var next = Snapshot(); next.entries = next.entries.Where(e => ids.Contains(e.id)).ToArray();
            if (next.entries.Length == state.entries.Length) return Snapshot();
            PreserveTurn(next); return Commit(next);
        }
        private void PreserveTurn(SharedCombatState next)
        {
            if (state.phase != Active) return;
            if (next.entries.Length == 0)
            { next.phase = Inactive; next.round = 0; next.currentId = null; return; }
            if (next.entries.Any(e => e.id == state.currentId)) return;
            int index = Array.FindIndex(state.entries, e => e.id == state.currentId);
            var available = new HashSet<string>(next.entries.Select(e => e.id), StringComparer.Ordinal);
            var successor = state.entries.Skip(index + 1).FirstOrDefault(e => available.Contains(e.id));
            next.currentId = successor?.id ?? next.entries[0].id;
            if (successor == null) next.round = checked(state.round + 1);
        }
        public SharedCombatState Start()
        {
            if (state.phase == Active) throw new InvalidOperationException("Combat is already active.");
            if (state.entries.Length == 0) throw new InvalidOperationException("Enter an initiative value for at least one roster character first.");
            var next = Snapshot(); next.phase = Active; next.round = 1; next.currentId = next.entries[0].id;
            return Commit(next);
        }
        public static bool MayEndTurn(SharedCombatState snapshot, RosterManager.RosterEntry current, int player, bool dm) =>
            snapshot != null && snapshot.phase == Active && current?.characterData?.id == snapshot.currentId &&
            BattleTokenAuthority.CanControl(current, player, dm);
        public SharedCombatState Advance(int expectedRevision, RosterManager.RosterEntry current, int player, bool dm)
        {
            if (state.revision != expectedRevision) throw new InvalidOperationException("The combat turn changed. Check the current turn before trying again.");
            if (!MayEndTurn(state, current, player, dm)) throw new InvalidOperationException("Only the DM or a controller of the active character can end this turn.");
            int index = Array.FindIndex(state.entries, e => e.id == state.currentId);
            var next = Snapshot(); index++;
            if (index == next.entries.Length) { index = 0; next.round = checked(next.round + 1); }
            next.currentId = next.entries[index].id; return Commit(next);
        }
        public SharedCombatState End()
        {
            if (state.phase != Active) return Snapshot();
            var next = Snapshot(); next.phase = Inactive; next.round = 0; next.currentId = null; return Commit(next);
        }
        public SharedCombatState Clear()
        {
            var next = new SharedCombatState(); return Commit(next);
        }
    }
}
