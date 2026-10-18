using System;
using System.Collections.Generic;
using System.Linq;

namespace DnD.Multiplayer
{
    // The first close reason survives later SDK callbacks and scene notifications.
    public sealed class FusionSessionExitState
    {
        public bool Requested { get; private set; }
        public string Message { get; private set; } = "";
        public bool Request(string message)
        {
            if (Requested) return false;
            Requested = true;
            Message = string.IsNullOrWhiteSpace(message) ? "The room connection was closed." : message;
            return true;
        }
        public void Reset() { Requested = false; Message = ""; }
        public static string LostConnection(bool hosting) => hosting ?
            "Your connection was lost. The hosted room has ended." :
            "The connection to the DM was lost or closed. This session has ended.";
        public static string Voluntary(bool hosting, bool canceled) => canceled ? "Connection attempt canceled." :
            hosting ? "You ended the session. The room is closed." : "You have left the session.";
    }

    // Compare host-supplied membership snapshots, without adding another wire protocol.
    public sealed class BattleParticipantTracker
    {
        private Dictionary<int, string> known = new Dictionary<int, string>();
        private bool initialized;
        public string[] Observe(IEnumerable<DnDFusionSession.LobbyPlayer> players)
        {
            var next = new Dictionary<int, string>();
            foreach (var player in players ?? Enumerable.Empty<DnDFusionSession.LobbyPlayer>())
                if (player != null) next[player.id] = player.name ?? "Player";
            string[] removed = initialized ? known.Where(pair => !next.ContainsKey(pair.Key))
                .OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray() : Array.Empty<string>();
            known = next; initialized = true;
            return removed;
        }
        public void Reset() { known.Clear(); initialized = false; }
    }
}
