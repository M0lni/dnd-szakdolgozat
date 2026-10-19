using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DnD.Multiplayer
{
    [Serializable]
    public sealed class SharedCharacterRecord
    {
        public int ownerPlayerId;
        public int revision;
        public bool removed;
        public CharacterData character;
    }

    // Host-side state. File IDs stay unchanged; duplicates are rejected rather than
    // silently assigning an existing character or save file to another player.
    public sealed class BattleCharacterAuthority
    {
        public const int MaximumCharacterBytes = 512 * 1024;
        public const int MaximumCharacters = 64;
        public const int MaximumCharacterRecords = 256;
        private readonly Dictionary<string, SharedCharacterRecord> records = new Dictionary<string, SharedCharacterRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> stableOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        public IEnumerable<SharedCharacterRecord> Records => records.Values;
        public SharedCharacterRecord Find(string id) => id != null && records.TryGetValue(id, out var record) ? record : null;

        public SharedCharacterRecord Import(int authenticatedPlayer, CharacterData character, string ownerIdentity = null)
        {
            var copy = ValidateAndCopy(character);
            var previous = Find(copy.id);
            if (previous != null && !previous.removed)
                throw new InvalidOperationException("This saved character is already in the session. Choose a different character.");
            if (records.Values.Count(r => !r.removed) >= MaximumCharacters)
                throw new InvalidOperationException("The session already contains the maximum number of player characters.");
            if (previous == null && records.Count >= MaximumCharacterRecords)
                throw new InvalidOperationException("The session has reached its player character history limit. Reuse a previously removed character or create a new room.");
            var record = new SharedCharacterRecord { ownerPlayerId = authenticatedPlayer,
                revision = checked((previous?.revision ?? 0) + 1), character = copy };
            records[copy.id] = record;
            stableOwners.Remove(copy.id);
            if (!string.IsNullOrEmpty(ownerIdentity)) stableOwners[copy.id] = ownerIdentity;
            return Copy(record);
        }

        // Keep a revisioned tombstone so delayed snapshots cannot restore a removed entry.
        // Removing a session entry does not write or delete the owner's saved character.
        public SharedCharacterRecord Remove(int authenticatedPlayer, bool isDM, string id, int expectedRevision)
        {
            ValidateId(id);
            var previous = Find(id) ?? throw new InvalidOperationException("The character is not part of this session.");
            if (!CanEdit(previous, authenticatedPlayer, isDM))
                throw new InvalidOperationException("Only the owner and DM can remove this player character from the roster.");
            if (previous.revision != expectedRevision)
                throw new InvalidOperationException("This character changed before removal. Check the roster and try again.");
            var removed = Copy(previous);
            removed.removed = true;
            removed.revision = checked(previous.revision + 1);
            records[id] = removed;
            stableOwners.Remove(id);
            return Copy(removed);
        }

        public IReadOnlyList<SharedCharacterRecord> ReconcileOwners(Func<string, int> activePlayerForIdentity)
        {
            if (activePlayerForIdentity == null) throw new ArgumentNullException(nameof(activePlayerForIdentity));
            var changed = new List<SharedCharacterRecord>();
            foreach (var binding in stableOwners)
            {
                var previous = records[binding.Key];
                int owner = activePlayerForIdentity(binding.Value);
                if (owner == previous.ownerPlayerId) continue;
                var record = Copy(previous);
                record.ownerPlayerId = owner; record.revision = checked(previous.revision + 1);
                records[binding.Key] = record; changed.Add(Copy(record));
            }
            return changed;
        }

        public SharedCharacterRecord Update(int authenticatedPlayer, bool isDM, string id, int expectedRevision, CharacterData character)
        {
            var previous = Find(id) ?? throw new InvalidOperationException("The character is not part of this session.");
            if (!CanEdit(previous, authenticatedPlayer, isDM))
                throw new InvalidOperationException("You can only edit your own characters. The DM can edit all player characters.");
            if (previous.revision != expectedRevision)
                throw new InvalidOperationException("This character was changed by another player. Reopen the editor before saving again.");
            if (character == null || !string.Equals(id, character.id, StringComparison.Ordinal))
                throw new InvalidOperationException("The character ID cannot be changed.");
            var copy = ValidateAndCopy(character);
            var record = new SharedCharacterRecord { ownerPlayerId = previous.ownerPlayerId, revision = checked(previous.revision + 1), character = copy };
            records[id] = record;
            return Copy(record);
        }

        public SharedCharacterRecord CombatValue(int authenticatedPlayer, bool isDM, string id,
            string field, int value, int expected, bool damage)
        {
            var previous = Find(id) ?? throw new InvalidOperationException("The character is not part of this session.");
            if (!CanEdit(previous, authenticatedPlayer, isDM))
                throw new InvalidOperationException("Only the owner and DM can change this character's combat values.");
            var copy = Clone(previous.character);
            if (damage) BattleCombatValues.Damage(copy, value);
            else BattleCombatValues.Set(copy, field, value, expected);
            var record = new SharedCharacterRecord { ownerPlayerId = previous.ownerPlayerId,
                revision = checked(previous.revision + 1), character = copy };
            records[id] = record;
            return Copy(record);
        }

        public static bool CanEdit(SharedCharacterRecord record, int player, bool isDM) =>
            record != null && !record.removed && (isDM || player >= 0 && record.ownerPlayerId == player);

        public static bool CanWriteOriginal(SharedCharacterRecord record, int localPlayer, ISet<string> locallyImportedIds) =>
            record?.character != null && !record.removed && localPlayer >= 0 && record.ownerPlayerId == localPlayer && locallyImportedIds.Contains(record.character.id);

        public static CharacterData Clone(CharacterData value) => value == null ? null : JsonUtility.FromJson<CharacterData>(JsonUtility.ToJson(value));
        public static SharedCharacterRecord Copy(SharedCharacterRecord value) => new SharedCharacterRecord
            { ownerPlayerId = value.ownerPlayerId, revision = value.revision, removed = value.removed, character = Clone(value.character) };

        public static void ValidateId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 128 || id != id.Trim() || id == "." || id == ".." ||
                id.Any(c => char.IsControl(c) || "/\\:*?\"<>|".IndexOf(c) >= 0))
                throw new FormatException("The character has an invalid saved ID.");
        }

        public static CharacterData ValidateAndCopy(CharacterData value)
        {
            if (value == null) throw new FormatException("No character data was received.");
            ValidateId(value.id);
            if (value.isMonster || !string.IsNullOrEmpty(value.bestiaryId))
                throw new FormatException("Import a saved player character, not a bestiary monster.");
            if (string.IsNullOrWhiteSpace(value.characterName) || value.characterName.Length > 256)
                throw new FormatException("Character name must contain 1–256 characters.");
            if (value.abilityScores == null || value.abilityScores.Length != 6 ||
                value.savingThrowProficiencies == null || value.savingThrowProficiencies.Length != 6 ||
                value.skillProficiencies == null || value.skillProficiencies.Length != 18)
                throw new FormatException("The character must contain six ability scores, six saving throws and eighteen skill proficiency flags.");
            var json = JsonUtility.ToJson(value);
            if (Encoding.UTF8.GetByteCount(json) > MaximumCharacterBytes)
                throw new FormatException("Character data is larger than the 512 KiB transfer limit.");
            var result = JsonUtility.FromJson<CharacterData>(json);
            // Local file names and paths are never interpreted on another player's machine.
            // Portraits and token icons use a separate image-transfer channel.
            result.portraitFileName = result.iconFileName = result.portraitHash = result.iconHash = "";
            result.portraitImagePath = result.tokenImagePath = "";
            return result;
        }
    }
}
