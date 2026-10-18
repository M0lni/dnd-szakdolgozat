using System;
using System.Collections.Generic;
using System.Linq;

namespace DnD.Multiplayer
{
    public static class BattleNpcControlRules
    {
        public const int MaximumControllers = 32;
        public static int[] CopyReceived(int[] ids)
        {
            if (ids == null) return Array.Empty<int>();
            if (ids.Length > MaximumControllers || ids.Any(id => id < 0))
                throw new FormatException("Invalid NPC controller list.");
            return ids.Distinct().OrderBy(id => id).ToArray();
        }
        public static int[] Validate(IEnumerable<int> requested, IEnumerable<int> connectedPlayers)
        {
            if (requested == null) throw new ArgumentNullException(nameof(requested));
            int[] input = requested.Take(MaximumControllers + 1).ToArray();
            var result = CopyReceived(input);
            var connected = new HashSet<int>(connectedPlayers ?? Array.Empty<int>());
            if (result.Any(id => !connected.Contains(id)))
                throw new InvalidOperationException("Choose connected players. The DM always retains control.");
            return result;
        }
        public static int[] RetainConnected(int[] current, IEnumerable<int> connectedPlayers)
        {
            var connected = new HashSet<int>(connectedPlayers ?? Array.Empty<int>());
            return CopyReceived(current).Where(connected.Contains).ToArray();
        }
    }
}
