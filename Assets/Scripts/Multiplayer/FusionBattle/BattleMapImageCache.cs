using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DnD.Multiplayer
{
    // A dedicated cache, never the original Maps, BattleCopies or Characters folders.
    public sealed class BattleMapImageCache
    {
        public const long DiskBudget = 128L * 1024 * 1024;
        private readonly string folder;
        public static string DefaultFolder => Path.Combine(Application.temporaryCachePath, "DnDBattleMapImages", "v1",
            MapImageRules.Hash(Encoding.UTF8.GetBytes(Application.dataPath)).Substring(0, 16));
        public BattleMapImageCache(string directory) { folder = directory ?? throw new ArgumentNullException(nameof(directory)); }
        private string FilePath(string hash)
        { if (!BattleMapWire.ValidHash(hash)) throw new FormatException("Invalid map image hash."); return Path.Combine(folder, hash + ".image"); }
        public bool TryRead(MapImageAsset asset, out byte[] bytes)
        {
            bytes = null; string path = FilePath(asset.id);
            if (!File.Exists(path)) return false;
            try
            {
                var file = new FileInfo(path);
                if (file.Length < 24 || file.Length > MapImageRules.MaximumImageBytes) throw new FormatException("Invalid cached image length.");
                var value = File.ReadAllBytes(path); Validate(asset, value);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow); bytes = value; return true;
            }
            catch (FormatException) { File.Delete(path); return false; }
        }
        public static void Validate(MapImageAsset asset, byte[] bytes)
        {
            MapImageRules.ReadDimensions(bytes, out int width, out int height);
            if (width != asset.pixelWidth || height != asset.pixelHeight || MapImageRules.Hash(bytes) != asset.id)
                throw new FormatException("Map image checksum or dimensions do not match.");
        }
        public void Put(MapImageAsset asset, byte[] bytes)
        {
            Validate(asset, bytes); Directory.CreateDirectory(folder);
            string path = FilePath(asset.id), temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            var files = new DirectoryInfo(folder).GetFiles("*.image").OrderBy(f => f.LastWriteTimeUtc).ToArray();
            long total = files.Sum(f => f.Length);
            foreach (var file in files) { if (total <= DiskBudget) break; total -= file.Length; file.Delete(); }
        }
        public void Remove(string hash) { string path = FilePath(hash); if (File.Exists(path)) File.Delete(path); }
        public void Clear()
        { if (Directory.Exists(folder)) foreach (string path in Directory.GetFiles(folder, "*.image")) File.Delete(path); }
    }
}
