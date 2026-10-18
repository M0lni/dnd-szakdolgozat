using System;
using System.Collections.Generic;
using System.Linq;

namespace DnD.Multiplayer
{
    [Serializable]
    public sealed class SharedTokenState
    {
        public string characterId;
        public int x, y, revision;
        public bool onMap;
    }

    // Only the host constructs permissions and supplies the current map bounds.
    // Removed tokens remain as revisioned tombstones, so delayed packets cannot resurrect them.
    public sealed class BattleTokenAuthority
    {
        public const int MaximumTokens = 256;
        private readonly Dictionary<string, SharedTokenState> states = new Dictionary<string, SharedTokenState>(StringComparer.Ordinal);
        public SharedTokenState[] Snapshot() => states.Values.Select(Copy).ToArray();
        public SharedTokenState Find(string id) => id != null && states.TryGetValue(id, out var state) ? Copy(state) : null;
        public static SharedTokenState Copy(SharedTokenState state) => state == null ? null : new SharedTokenState
            { characterId = state.characterId, x = state.x, y = state.y, revision = state.revision, onMap = state.onMap };

        public static bool CanControl(RosterManager.RosterEntry entry, int authenticatedPlayer, bool isDM) =>
            entry?.characterData != null && (isDM || (entry.isPlayerCharacter ? entry.fusionRevision > 0 &&
                entry.fusionOwnerPlayerId == authenticatedPlayer : entry.fusionControllerPlayerIds != null &&
                entry.fusionControllerPlayerIds.Contains(authenticatedPlayer)));

        public SharedTokenState Change(string action, string id, int x, int y, int expectedRevision,
            int authenticatedPlayer, bool isDM, RosterManager.RosterEntry entry, int mapSize)
        {
            BattleCharacterAuthority.ValidateId(id);
            if (entry?.characterData == null || entry.characterData.id != id)
                throw new InvalidOperationException("The character is not in the shared roster.");
            if (!CanControl(entry, authenticatedPlayer, isDM))
                throw new InvalidOperationException("You can control your own characters and NPCs assigned to you. The DM can control every token.");
            var previous = Find(id);
            if (expectedRevision != (previous?.revision ?? 0))
                throw new InvalidOperationException("This token changed before your action arrived. Select it and try again.");
            if (action != "place" && action != "move" && action != "remove")
                throw new InvalidOperationException("Unknown token action.");
            if (action != "remove" && (mapSize < 1 || x < 0 || y < 0 || x >= mapSize || y >= mapSize))
                throw new InvalidOperationException("The selected cell is outside the DM's map.");
            if (action == "place" && previous?.onMap == true)
                throw new InvalidOperationException("This character already has a token. Select it to move it.");
            if (action != "place" && previous?.onMap != true)
                throw new InvalidOperationException("This character has no token on the map.");
            if (previous == null && states.Count >= MaximumTokens)
                throw new InvalidOperationException("This battle has reached its token limit.");
            var updated = new SharedTokenState { characterId = id,
                x = action == "remove" ? previous.x : x, y = action == "remove" ? previous.y : y,
                onMap = action != "remove", revision = checked((previous?.revision ?? 0) + 1) };
            states[id] = updated;
            return Copy(updated);
        }

        // Host maintenance, e.g. after an NPC is deleted or the map is made smaller.
        public SharedTokenState ReturnToRoster(string id)
        {
            var state = Find(id);
            if (state?.onMap != true) return null;
            state.onMap = false; state.revision = checked(state.revision + 1);
            states[id] = state;
            return Copy(state);
        }
    }
}
