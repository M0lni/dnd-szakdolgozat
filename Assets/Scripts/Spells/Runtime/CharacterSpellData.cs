using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DnD.Spells
{
    // Public fields are intentional: CharacterManager persists with Unity JsonUtility.
    [Serializable]
    public sealed class CharacterSpellData
    {
        public string spellId = "";
        public string name = "";
        public string source = "";
        public int level;
        public string school = "";
        public string castingTime = "";
        public string range = "";
        public string duration = "";
        public bool ritual;
        public bool concentration;
        public bool prepared;

        public CharacterSpellData Copy() => (CharacterSpellData)MemberwiseClone();
    }

    [Serializable]
    public sealed class SpellSlotData
    {
        public int level;
        public int total;
        public List<bool> used = new List<bool>();
        public SpellSlotData Copy() => new SpellSlotData { level = level, total = total, used = new List<bool>(used) };
    }

    public static class CharacterSpellRules
    {
        // A display/storage bound, not an automatically enforced D&D class limit.
        public const int MaximumSlotsPerLevel = 99;

        public static void EnsureInitialized(CharacterData character)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            if (character.characterSpells == null) character.characterSpells = new List<CharacterSpellData>();
            character.characterSpells.RemoveAll(value => value == null);
            var seen = new Dictionary<string, CharacterSpellData>(StringComparer.Ordinal);
            var unique = new List<CharacterSpellData>();
            foreach (var value in character.characterSpells)
            {
                // Do not guess the identity or level of an invalid saved row.
                if (!string.IsNullOrEmpty(value.spellId) && seen.TryGetValue(value.spellId, out var existing))
                { existing.prepared |= value.prepared; continue; }
                unique.Add(value);
                if (!string.IsNullOrEmpty(value.spellId)) seen.Add(value.spellId, value);
            }
            character.characterSpells = unique;
            if (character.spellSlots == null) character.spellSlots = new List<SpellSlotData>();
            var normalized = new List<SpellSlotData>();
            for (int level = 1; level <= 9; level++)
            {
                var original = character.spellSlots.FirstOrDefault(value => value != null && value.level == level);
                var slot = original == null ? new SpellSlotData { level = level } : original.CopySafe();
                SetTotal(slot, Math.Max(0, Math.Min(MaximumSlotsPerLevel, slot.total)));
                normalized.Add(slot);
            }
            character.spellSlots = normalized;
            character.spellSaveDC = Math.Max(0, character.spellSaveDC);
            character.spellsSchemaVersion = 1;
        }

        private static SpellSlotData CopySafe(this SpellSlotData value) => new SpellSlotData
            { level = value.level, total = value.total, used = value.used == null ? new List<bool>() : new List<bool>(value.used) };

        public static void SetTotal(SpellSlotData slot, int total)
        {
            if (slot == null || slot.level < 1 || slot.level > 9 || total < 0 || total > MaximumSlotsPerLevel)
                throw new ArgumentOutOfRangeException(nameof(total));
            if (slot.used == null) slot.used = new List<bool>();
            if (slot.used.Count > total) slot.used.RemoveRange(total, slot.used.Count - total);
            while (slot.used.Count < total) slot.used.Add(false);
            slot.total = total;
        }

        public static bool Contains(IReadOnlyList<CharacterSpellData> spells, string id) =>
            spells.Any(value => value != null && value.spellId == id);

        public static bool TryAdd(List<CharacterSpellData> spells, SpellIndexEntry entry, SpellRecord record, out string error)
        {
            error = null;
            if (!SpellCatalogData.MatchesIndex(record, entry))
            { error = "The spell index and book data do not match."; return false; }
            if (Contains(spells, entry.Id)) { error = "This spell is already in the character's list."; return false; }
            spells.Add(new CharacterSpellData {
                spellId = record.Id, name = record.Name, source = record.Source, level = record.Level,
                school = record.School, castingTime = record.CastingTime.Text, range = record.Range.Text,
                duration = record.Duration.Text, ritual = record.Ritual, concentration = record.Concentration,
                prepared = false,
            });
            return true;
        }

        public static bool MoveWithinLevel(List<CharacterSpellData> spells, string id, int direction)
        {
            if (direction != -1 && direction != 1) return false;
            int index = spells.FindIndex(value => value.spellId == id);
            if (index < 0) return false;
            int target = index + direction;
            while (target >= 0 && target < spells.Count && spells[target].level != spells[index].level) target += direction;
            if (target < 0 || target >= spells.Count) return false;
            var swap = spells[index]; spells[index] = spells[target]; spells[target] = swap;
            return true;
        }

        public static bool TryNumber(string text, bool signed, int maximum, out int value)
        {
            value = 0;
            text = (text ?? "").Trim();
            if (text.Length == 0 || !int.TryParse(text, signed ? NumberStyles.AllowLeadingSign : NumberStyles.None,
                CultureInfo.InvariantCulture, out value)) return false;
            return (signed || value >= 0) && value <= maximum;
        }
    }

    public sealed class SpellEditSession
    {
        public readonly CharacterData Target;
        public readonly List<CharacterSpellData> Spells;
        public readonly List<SpellSlotData> Slots;
        public readonly int InitialAttackBonus;
        public readonly int InitialSaveDC;

        public SpellEditSession(CharacterData target)
        {
            CharacterSpellRules.EnsureInitialized(target);
            Target = target;
            Spells = target.characterSpells.Select(value => value.Copy()).ToList();
            Slots = target.spellSlots.Select(value => value.Copy()).ToList();
            InitialAttackBonus = target.spellAttackBonus;
            InitialSaveDC = target.spellSaveDC;
        }

        public bool TryApply(CharacterData current, string attackText, string dcText, IReadOnlyList<string> counts, out string error)
        {
            error = null;
            if (!ReferenceEquals(current, Target)) { error = "The selected character changed. Reopen Spells."; return false; }
            if (!CharacterSpellRules.TryNumber(attackText, true, int.MaxValue, out int attack))
            { error = "Spell Attack Bonus must be a whole number."; return false; }
            if (!CharacterSpellRules.TryNumber(dcText, false, int.MaxValue, out int dc))
            { error = "Spell Save DC must be a whole number of 0 or greater."; return false; }
            if (!TrySlotCounts(counts, out var numbers, out error)) return false;
            var copiedSlots = Slots.Select(value => value.Copy()).ToList();
            for (int i = 0; i < 9; i++) CharacterSpellRules.SetTotal(copiedSlots[i], numbers[i]);
            if (Spells.Any(value => value == null || string.IsNullOrWhiteSpace(value.spellId) || value.level < 0 || value.level > 9) ||
                Spells.Select(value => value.spellId).Distinct(StringComparer.Ordinal).Count() != Spells.Count)
            { error = "Invalid or duplicate saved spell. Remove the affected row before applying."; return false; }
            // Commit only after every field has passed validation; never partially mutate the target.
            current.characterSpells = Spells.Select(value => value.Copy()).ToList();
            current.spellSlots = copiedSlots;
            current.spellAttackBonus = attack;
            current.spellSaveDC = dc;
            current.spellsSchemaVersion = 1;
            return true;
        }

        public static bool TrySlotCounts(IReadOnlyList<string> counts, out List<int> values, out string error)
        {
            values = new List<int>(); error = null;
            if (counts == null || counts.Count != 9) { error = "Missing spell slot fields."; return false; }
            for (int i = 0; i < 9; i++)
            {
                if (!CharacterSpellRules.TryNumber(counts[i], false, CharacterSpellRules.MaximumSlotsPerLevel, out int count))
                { error = "Level " + (i + 1) + " slots must be a whole number from 0 to " + CharacterSpellRules.MaximumSlotsPerLevel + "."; return false; }
                values.Add(count);
            }
            return true;
        }
    }
}
