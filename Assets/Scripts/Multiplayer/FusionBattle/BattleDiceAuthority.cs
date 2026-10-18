using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DnD.Multiplayer
{
    [Serializable]
    public sealed class SharedDiceRoll
    {
        public int id, playerId;
        public DiceRollResult result;
    }

    // Only the host creates results. The wire request contains counts, never outcomes or a name.
    public sealed class BattleDiceAuthority
    {
        public static readonly int[] Sides = { 4, 6, 8, 10, 12, 20 };
        public const int MaximumDice = 100;
        public const int HistoryLimit = 40;
        public const double MinimumInterval = .35;
        private readonly BattleCombatRequestWindow requests = new BattleCombatRequestWindow();
        private readonly Dictionary<string, SharedDiceRoll> replies = new Dictionary<string, SharedDiceRoll>();
        private readonly Queue<string> replyOrder = new Queue<string>();
        private readonly Dictionary<int, double> nextRoll = new Dictionary<int, double>();
        private readonly List<SharedDiceRoll> allHistory = new List<SharedDiceRoll>();
        private readonly List<SharedDiceRoll> publicHistory = new List<SharedDiceRoll>();
        private int revision, publicRevision;
        public int Revision(bool dm) => dm ? revision : publicRevision;
        public SharedDiceRoll[] History(bool dm) => (dm ? allHistory : publicHistory).Select(Copy).ToArray();
        public bool HasHistory(bool dm, int version, int[] ids) => version == Revision(dm) && ids != null &&
            ids.SequenceEqual((dm ? allHistory : publicHistory).Select(record => record.id));

        public SharedDiceRoll Roll(int player, string name, bool dm, bool reveal, string requestId, int sequence, int[] counts, double now, int connectionEpoch = 0)
        {
            if (!Guid.TryParseExact(requestId, "N", out _)) throw new FormatException("Invalid dice request ID.");
            string key = connectionEpoch + ":" + player + ":" + requestId;
            if (replies.TryGetValue(key, out var prior)) return Copy(prior);
            // Consume rejected commands too: a delayed retry cannot later turn into a roll.
            if (!requests.Accept(player, sequence, connectionEpoch)) throw new InvalidOperationException("This dice command was already processed. Check the log.");
            var quantities = ValidateCounts(counts);
            if (double.IsNaN(now) || double.IsInfinity(now)) throw new FormatException("Invalid dice clock.");
            if (nextRoll.TryGetValue(player, out double next) && now < next)
                throw new InvalidOperationException("Wait a moment before the next roll.");
            var result = DiceRoller.Roll(CleanName(name), dm, !dm || reveal, quantities);
            var record = new SharedDiceRoll { id = checked(revision + 1), playerId = player, result = result };
            revision = record.id; nextRoll[player] = now + MinimumInterval;
            AddHistory(allHistory, record);
            if (result.visibleToPlayers) { publicRevision = record.id; AddHistory(publicHistory, record); }
            replies.Add(key, record); replyOrder.Enqueue(key);
            while (replyOrder.Count > 512) replies.Remove(replyOrder.Dequeue());
            return Copy(record);
        }
        // UI validation returns feedback; choosing no dice is an ordinary input state.
        public static bool TryValidateCounts(int[] counts, out Dictionary<int, int> quantities, out string error)
        {
            quantities = null; error = null;
            if (counts == null || counts.Length != Sides.Length)
            { error = "Choose quantities for the six standard dice."; return false; }
            long total = 0;
            foreach (int count in counts)
            {
                if (count < 0 || count > MaximumDice)
                { error = "Use between 0 and 100 dice of each type."; return false; }
                total += count;
            }
            if (total == 0) { error = "Select at least one die before rolling."; return false; }
            if (total > MaximumDice) { error = "Roll at most 100 dice at once."; return false; }
            quantities = new Dictionary<int, int>();
            for (int i = 0; i < counts.Length; i++) if (counts[i] > 0) quantities.Add(Sides[i], counts[i]);
            return true;
        }
        public static Dictionary<int, int> ValidateCounts(int[] counts)
        {
            // Strict validation remains available at the authoritative network boundary.
            if (!TryValidateCounts(counts, out var quantities, out string error)) throw new FormatException(error);
            return quantities;
        }
        public static void ValidateRoll(SharedDiceRoll record)
        {
            if (record == null || record.id < 1 || record.result == null) throw new FormatException("Invalid dice result.");
            var result = record.result;
            if (string.IsNullOrWhiteSpace(result.rollerName) || result.rollerName.Length > 64 || result.isEmptyRoll ||
                result.entries == null || result.entries.Count < 1 || result.entries.Count > Sides.Length ||
                (!result.isDM && !result.visibleToPlayers)) throw new FormatException("Invalid dice result metadata.");
            var used = new HashSet<int>(); int count = 0, total = 0;
            foreach (var entry in result.entries)
            {
                if (!Sides.Contains(entry.sides) || !used.Add(entry.sides) || entry.count < 1 || entry.count > MaximumDice ||
                    entry.results == null || entry.results.Length != entry.count) throw new FormatException("Invalid dice result entries.");
                int subtotal = 0;
                foreach (int value in entry.results)
                {
                    if (value < 1 || value > entry.sides) throw new FormatException("A die result is out of range.");
                    subtotal += value;
                }
                count += entry.count; total += subtotal;
                if (entry.subtotal != subtotal) throw new FormatException("Invalid dice subtotal.");
            }
            if (count > MaximumDice || result.total != total) throw new FormatException("Invalid dice total.");
        }
        public static SharedDiceRoll Copy(SharedDiceRoll value) => JsonUtility.FromJson<SharedDiceRoll>(JsonUtility.ToJson(value));
        private static void AddHistory(List<SharedDiceRoll> history, SharedDiceRoll value)
        { history.Add(value); if (history.Count > HistoryLimit) history.RemoveAt(0); }
        private static string CleanName(string value)
        {
            string name = new string((value ?? "").Where(c => !char.IsControl(c)).Take(64).ToArray()).Trim();
            return name.Length == 0 ? "Player" : name;
        }
    }
}
