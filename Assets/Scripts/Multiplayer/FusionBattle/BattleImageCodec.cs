using System;
using System.IO;
using UnityEngine;

namespace DnD.Multiplayer
{
    public static class BattleImageCodec
    {
        public static void Release(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
        }
        public static string SafePath(string root, string relative)
        {
            if (string.IsNullOrEmpty(relative)) return null;
            if (Path.IsPathRooted(relative)) throw new FormatException("Image names must be relative to their local image folder.");
            string folder = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string result = Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
            var comparison = Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!result.StartsWith(folder, comparison)) throw new FormatException("Image path leaves its local image folder.");
            return result;
        }
        public static string Fingerprint(string path)
        {
            if (string.IsNullOrEmpty(path)) return "none";
            var file = new FileInfo(path);
            return file.Exists ? path + ":" + file.Length + ":" + file.LastWriteTimeUtc.Ticks : "missing:" + path;
        }
        public static byte[] ReadAndEncode(string path, bool icon, bool allowWebP)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var file = new FileInfo(path);
            if (!file.Exists) throw new FileNotFoundException("The character image file was not found.", path);
            if (file.Length > MapImageRules.MaximumImageBytes) throw new FormatException("Source images must be at most 8 MiB.");
            byte[] original = File.ReadAllBytes(path);
            if (!allowWebP) MapImageRules.ReadDimensions(original, out _, out _);
            Texture2D texture = DnD.Items.ItemImageDecoder.Decode(original, out string error);
            if (texture == null) throw new FormatException(error);
            try
            {
                if (texture.width > MapImageRules.MaximumDimension || texture.height > MapImageRules.MaximumDimension)
                    throw new FormatException("Source image dimensions must be at most 4096 pixels.");
                return Encode(texture, icon);
            }
            finally { Release(texture); }
        }
        public static byte[] Encode(Texture source, bool icon)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            int maximum = icon ? BattleImageCache.IconDimension : BattleImageCache.PortraitDimension;
            while (true)
            {
                float ratio = Mathf.Min(1, (float)maximum / Mathf.Max(source.width, source.height));
                int width = Mathf.Max(1, Mathf.RoundToInt(source.width * ratio)), height = Mathf.Max(1, Mathf.RoundToInt(source.height * ratio));
                var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var previous = RenderTexture.active;
                bool previousSrgb = GL.sRGBWrite;
                var copy = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
                byte[] encoded;
                try
                {
                    GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                    Graphics.Blit(source, target);
                    RenderTexture.active = target;
                    copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                    copy.Apply(false, false);
                    encoded = copy.EncodeToPNG();
                }
                finally
                {
                    GL.sRGBWrite = previousSrgb; RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(target); Release(copy);
                }
                if (encoded != null && encoded.Length <= (icon ? BattleImageCache.IconBytes : BattleImageCache.PortraitBytes)) return encoded;
                if (maximum <= 32) throw new FormatException("The image could not be reduced to the transfer limit.");
                maximum /= 2;
            }
        }
    }
}
