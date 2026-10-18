using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace DnD.Multiplayer
{
    // Exists only in the live host process. Names and recycled PlayerRefs are not identities.
    public sealed class FusionReconnectRegistry
    {
        public const int MaximumParticipants = 256;
        private sealed class Participant
        {
            public string identity = Guid.NewGuid().ToString("N");
            public int player = -1, epoch;
        }
        private readonly Dictionary<string, Participant> credentials = new Dictionary<string, Participant>(StringComparer.Ordinal);
        private readonly Dictionary<int, Participant> active = new Dictionary<int, Participant>();
        private Participant host;
        private int nextEpoch;

        public void RegisterHost(int player)
        {
            if (player < 0) throw new ArgumentOutOfRangeException(nameof(player));
            if (host != null)
            {
                if (host.player != player) throw new InvalidOperationException("The live host identity cannot change.");
                return;
            }
            if (active.ContainsKey(player)) throw new InvalidOperationException("This connection is already registered.");
            host = new Participant { player = player, epoch = checked(++nextEpoch) };
            active.Add(player, host);
        }
        public bool CanJoin(string secret)
        {
            if (!ValidSecret(secret)) return false;
            return credentials.TryGetValue(Hash(secret), out var prior) ? prior.player < 0 : credentials.Count < MaximumParticipants;
        }
        public bool Connect(string secret, int player)
        {
            if (player < 0 || !ValidSecret(secret)) return false;
            string key = Hash(secret);
            if (credentials.TryGetValue(key, out var participant))
            {
                if (participant.player >= 0)
                    return participant.player == player && active.TryGetValue(player, out var current) && current == participant;
            }
            else
            {
                if (credentials.Count >= MaximumParticipants || active.ContainsKey(player)) return false;
                credentials.Add(key, participant = new Participant());
            }
            if (active.ContainsKey(player)) return false;
            participant.player = player; participant.epoch = checked(++nextEpoch);
            active.Add(player, participant);
            return true;
        }
        public void Disconnect(int player)
        {
            if (!active.TryGetValue(player, out var participant) || participant == host) return;
            active.Remove(player); participant.player = -1;
        }
        public string IdentityForPlayer(int player) => active.TryGetValue(player, out var p) ? p.identity : null;
        public int ConnectionEpoch(int player) => active.TryGetValue(player, out var p) ? p.epoch : 0;
        public int ActivePlayerForIdentity(string identity)
        {
            foreach (var pair in active)
                if (string.Equals(pair.Value.identity, identity, StringComparison.Ordinal)) return pair.Key;
            return -1;
        }
        public static bool ValidSecret(string secret)
        {
            if (secret == null || secret.Length != 64) return false;
            foreach (char c in secret) if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }
        internal static string Hash(string value)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }
    }
}
