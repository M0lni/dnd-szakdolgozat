using System;
using System.Collections.Generic;

namespace DnD.Multiplayer
{
    // Bounded per-sender replay window. An evicted reply must never apply damage twice.
    public sealed class BattleCombatRequestWindow
    {
        private const int Size = 512;
        private readonly Dictionary<int, int> newest = new Dictionary<int, int>();
        private readonly Dictionary<int, HashSet<int>> seen = new Dictionary<int, HashSet<int>>();
        private readonly Dictionary<int, int> epochs = new Dictionary<int, int>();
        public bool Accept(int player, int sequence, int connectionEpoch = 0)
        {
            if (sequence <= 0) return false;
            // The epoch comes from host admission, never from a client command.
            if (!epochs.TryGetValue(player, out int previousEpoch) || previousEpoch != connectionEpoch)
            {
                epochs[player] = connectionEpoch; newest.Remove(player); seen.Remove(player);
            }
            newest.TryGetValue(player, out int high);
            if ((long)sequence <= (long)high - Size) return false;
            if (!seen.TryGetValue(player, out var values)) seen[player] = values = new HashSet<int>();
            if (!values.Add(sequence)) return false;
            if (sequence > high)
            {
                newest[player] = sequence;
                values.RemoveWhere(value => (long)value <= (long)sequence - Size);
            }
            return true;
        }
    }

    // Explicit whitelist: a combat command cannot replace inventory, identity or ownership.
    public static class BattleCombatValues
    {
        public static int Read(CharacterData character, string field)
        {
            if (character == null) throw new InvalidOperationException("Choose a roster character first.");
            switch (field)
            {
                case "currentHP": return character.currentHP;
                case "hp": return character.hp;
                case "ac": return character.ac;
                case "speed": return character.speed;
                case "proficiencyBonus": return character.proficiencyBonus;
                default: throw new FormatException("This combat field cannot be changed.");
            }
        }

        public static void Set(CharacterData character, string field, int value, int expected)
        {
            if (Read(character, field) != expected)
                throw new InvalidOperationException("This combat value changed while you were editing. Check the latest value and try again.");
            if (field == "speed" && value < 0) throw new FormatException("Speed cannot be negative.");
            switch (field)
            {
                case "currentHP": character.currentHP = value; break;
                case "hp": character.hp = value; break;
                case "ac": character.ac = value; break;
                case "speed": character.speed = value; character.speedText = ""; break;
                case "proficiencyBonus": character.proficiencyBonus = value; break;
            }
        }

        // Signed damage: negative numbers heal. Deliberately no maximum/zero clamp.
        public static void Damage(CharacterData character, int amount)
        {
            long result = (long)Read(character, "currentHP") - amount;
            if (result < int.MinValue || result > int.MaxValue)
                throw new FormatException("The resulting HP is outside the supported range.");
            character.currentHP = (int)result;
        }
    }
}
