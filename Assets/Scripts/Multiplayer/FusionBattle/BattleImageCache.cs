using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DnD.Multiplayer
{
    public sealed class BattleImageCache
    {
        public const int IconDimension = 256, PortraitDimension = 768;
        public const int IconBytes = 96 * 1024, PortraitBytes = 320 * 1024;
        public const long DiskBudget = 128L * 1024 * 1024;
        public string Folder { get; }
        public BattleImageCache(string folder) { Folder = Path.GetFullPath(folder); Directory.CreateDirectory(Folder); }
        public static string DefaultFolder => Path.Combine(Application.temporaryCachePath, "DnDBattleImages", "v1",
            MapImageRules.Hash(Encoding.UTF8.GetBytes(Application.dataPath)).Substring(0, 16));
        public static bool ValidHash(string hash) => hash != null && hash.Length == 64 && hash.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        public string FilePath(string hash)
        {
            if (!ValidHash(hash)) throw new FormatException("Invalid image content identifier.");
            return Path.Combine(Folder, hash + ".png");
        }
        public bool Has(string hash) => ValidHash(hash) && File.Exists(FilePath(hash));
        public bool TryRead(string hash, out byte[] data)
        {
            data = null;
            if (!Has(hash)) return false;
            try
            {
                string path = FilePath(hash);
                if (new FileInfo(path).Length > PortraitBytes) throw new FormatException("Cached image exceeds its limit.");
                var bytes = File.ReadAllBytes(path);
                Validate(bytes, hash, false);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
                data = bytes; return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                try { File.Delete(FilePath(hash)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return false;
            }
        }
        public static void Validate(byte[] data, string hash, bool icon)
        {
            if (!ValidHash(hash) || data == null || data.Length < 33 || data.Length > (icon ? IconBytes : PortraitBytes))
                throw new FormatException("The received image exceeds its size limit.");
            // Wire images are normalized PNG, never file paths or arbitrary original files.
            if (data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71 || data[24] != 8)
                throw new FormatException("The received image is not an 8-bit PNG.");
            MapImageRules.ReadDimensions(data, out int width, out int height);
            if (width > (icon ? IconDimension : PortraitDimension) || height > (icon ? IconDimension : PortraitDimension))
                throw new FormatException("The received image exceeds its pixel limit.");
            if (MapImageRules.Hash(data) != hash) throw new FormatException("Image data does not match its content identifier.");
        }
        public void Put(string hash, byte[] data, bool icon)
        {
            Validate(data, hash, icon);
            if (TryRead(hash, out _)) return;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try { if (!texture.LoadImage(data)) throw new FormatException("The received PNG could not be decoded."); }
            finally { BattleImageCodec.Release(texture); }
            string path = FilePath(hash), temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, data);
                try { File.Move(temporary, path); }
                catch (IOException) { if (!TryRead(hash, out _)) throw; }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            long bytes = 0;
            foreach (var file in new DirectoryInfo(Folder).GetFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc))
            {
                bytes += file.Length;
                if (bytes > DiskBudget && file.FullName != path) file.Delete();
            }
        }
        public void Clear()
        {
            // Only this dedicated cache directory; never Characters or StreamingAssets.
            foreach (var file in new DirectoryInfo(Folder).GetFiles("*.png")) file.Delete();
        }
    }
}
