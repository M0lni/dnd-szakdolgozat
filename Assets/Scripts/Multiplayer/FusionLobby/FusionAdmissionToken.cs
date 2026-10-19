using System;

namespace DnD.Multiplayer
{
    // Admission stays within a conservative 128-byte transport budget.
    // Full display names travel on the authenticated reliable lobby channel.
    public static class FusionAdmissionToken
    {
        public const int MaximumBytes = 128;
        private const int HeaderBytes = 5, SecretBytes = 32, ProofBytes = 32;
        private const byte Version = 3;

        public static byte[] Encode(string resumeKey, string proof)
        {
            if (!FusionReconnectRegistry.ValidSecret(resumeKey))
                throw new FormatException("The reconnect key is invalid.");
            bool protectedRoom = !string.IsNullOrEmpty(proof);
            if (protectedRoom && (proof.Length != ProofBytes * 2 || !IsHex(proof)))
                throw new FormatException("The password verification data is invalid.");
            var token = new byte[HeaderBytes + SecretBytes + (protectedRoom ? ProofBytes : 0)];
            token[0] = (byte)'D'; token[1] = (byte)'N'; token[2] = (byte)'D';
            token[3] = Version; token[4] = protectedRoom ? (byte)1 : (byte)0;
            WriteHex(resumeKey, token, HeaderBytes);
            if (protectedRoom) WriteHex(proof, token, HeaderBytes + SecretBytes);
            return token;
        }

        public static bool TryDecode(byte[] token, out string resumeKey, out string proof, out string error)
        {
            resumeKey = proof = null; error = null;
            if (token == null || token.Length < HeaderBytes || token.Length > MaximumBytes)
            { error = "Connection data is missing or has an invalid size."; return false; }
            if (token[0] != (byte)'D' || token[1] != (byte)'N' || token[2] != (byte)'D')
            { error = "Unsupported connection data format. Update both peers and create a new room."; return false; }
            if (token[3] != Version)
            { error = "Incompatible connection protocol. Update both peers and create a new room."; return false; }
            if (token[4] > 1)
            { error = "Connection data has invalid flags."; return false; }
            bool protectedRoom = token[4] == 1;
            int expected = HeaderBytes + SecretBytes + (protectedRoom ? ProofBytes : 0);
            if (token.Length != expected)
            { error = "Connection data length is invalid (received " + token.Length + " bytes, expected " + expected + " bytes)."; return false; }
            resumeKey = BitConverter.ToString(token, HeaderBytes, SecretBytes).Replace("-", "").ToLowerInvariant();
            proof = protectedRoom ? BitConverter.ToString(token, HeaderBytes + SecretBytes, ProofBytes).Replace("-", "") : "";
            return true;
        }

        private static bool IsHex(string text)
        {
            foreach (char value in text) if (Digit(value) < 0) return false;
            return true;
        }
        private static int Digit(char value)
        {
            if (value >= '0' && value <= '9') return value - '0';
            if (value >= 'a' && value <= 'f') return value - 'a' + 10;
            if (value >= 'A' && value <= 'F') return value - 'A' + 10;
            return -1;
        }
        private static void WriteHex(string text, byte[] destination, int offset)
        {
            for (int i = 0; i < text.Length; i += 2)
                destination[offset + i / 2] = (byte)((Digit(text[i]) << 4) | Digit(text[i + 1]));
        }
    }
}
