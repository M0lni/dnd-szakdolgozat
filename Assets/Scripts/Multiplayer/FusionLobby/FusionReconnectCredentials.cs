using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace DnD.Multiplayer
{
    // Local metadata only: never contains or writes the original CharacterData.
    public sealed class FusionReconnectCredentials
    {
        [Serializable]
        private sealed class Document
        {
            public int protocol = 1;
            public string secret;
            public string[] characterIds = Array.Empty<string>();
        }
        private readonly string path;
        private Document document;
        public string Secret => document.secret;
        public IReadOnlyList<string> CharacterIds => Array.AsReadOnly((string[])document.characterIds.Clone());
        public static string LocalScope => Application.isEditor ?
            "editor:" + Application.dataPath.Replace('\\', '/').TrimEnd('/').ToLowerInvariant() : "player";

        private FusionReconnectCredentials(string path, Document document) { this.path = path; this.document = document; }
        public static FusionReconnectCredentials Open(string root, string scope, string appId, string region, string version, string code)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(scope) || string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("Reconnect storage requires a local folder and room identity.");
            string context = JsonUtility.ToJson(new Context { app = appId.Trim(), region = (region ?? "").Trim().ToLowerInvariant(),
                version = version ?? "", code = code.Trim().ToUpperInvariant() });
            string folder = Path.Combine(root, "DnDFusionReconnect", "v1", FusionReconnectRegistry.Hash(scope));
            string path = Path.Combine(folder, FusionReconnectRegistry.Hash(context) + ".json");
            try
            {
                Directory.CreateDirectory(folder);
                if (!File.Exists(path))
                {
                    var bytes = new byte[32];
                    using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
                    var fresh = new Document { secret = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant() };
                    string temp = WriteTemporary(path, fresh);
                    try
                    {
                        try { File.Move(temp, path); }
                        catch (IOException) { if (!File.Exists(path)) throw; } // Another process created the same identity first.
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                return new FusionReconnectCredentials(path, Read(path));
            }
            catch (Exception error)
            {
                // Never silently replace a damaged credential and lose ownership.
                throw new InvalidOperationException("Reconnect identity could not be loaded or created. Check local storage access; existing reconnect data has been kept.", error);
            }
        }
        [Serializable]
        private sealed class Context { public string app, region, version, code; }
        public void RememberImported(string id)
        {
            BattleCharacterAuthority.ValidateId(id);
            var current = Read(path);
            if (current.secret != document.secret) throw new InvalidOperationException("The local reconnect identity changed. Leave and join the room again.");
            if (current.characterIds.Contains(id, StringComparer.Ordinal)) { document = current; return; }
            if (current.characterIds.Length >= BattleCharacterAuthority.MaximumCharacters)
                throw new InvalidOperationException("The reconnect identity already contains the maximum number of character bindings.");
            var next = new Document { secret = current.secret, characterIds = current.characterIds.Concat(new[] { id }).ToArray() };
            string temp = WriteTemporary(path, next);
            try { File.Replace(temp, path, null); document = next; }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        private static Document Read(string path)
        {
            if (new FileInfo(path).Length > 64 * 1024) throw new FormatException("Reconnect metadata exceeds its limit.");
            var value = JsonUtility.FromJson<Document>(File.ReadAllText(path, Encoding.UTF8));
            if (value == null || value.protocol != 1 || !FusionReconnectRegistry.ValidSecret(value.secret) ||
                value.characterIds == null || value.characterIds.Length > BattleCharacterAuthority.MaximumCharacters ||
                value.characterIds.Distinct(StringComparer.Ordinal).Count() != value.characterIds.Length)
                throw new FormatException("Reconnect metadata is invalid.");
            foreach (string id in value.characterIds) BattleCharacterAuthority.ValidateId(id);
            return value;
        }
        private static string WriteTemporary(string path, Document value)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(value));
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                return temp;
            }
            catch { if (File.Exists(temp)) File.Delete(temp); throw; }
        }
    }
}
