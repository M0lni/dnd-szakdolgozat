using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// Import is bounded BEFORE any Unity texture allocation. Windows WIC scales the
// source on a worker thread; Unity's documented thread-safe array encoders keep
// decoding/encoding off the networking/main thread. Source files are read-only.
public static class MapImageImporter
{
    public const int MaximumSide = 2048, MaximumOutputBytes = 1024 * 1024;
    public const int MaximumSourceSide = 32768;
    public const long MaximumSourcePixels = 100000000, MaximumSourceBytes = 64L * 1024 * 1024;
    public sealed class Pixels
    {
        public int width, height, originalWidth, originalHeight;
        public byte[] rgba;
    }
    public sealed class Result
    {
        public byte[] bytes;
        public int width, height, originalWidth, originalHeight;
    }
    public static Task<Result> ImportAsync(string path) => Task.Run(() => Import(path));
    public static Result Import(string path)
    {
        path = Path.GetFullPath((path ?? "").Trim().Trim('"'));
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < 24 || info.Length > MaximumSourceBytes)
            throw new FormatException("Choose an existing PNG/JPG file up to 64 MiB.");
        using (var stream = File.OpenRead(path))
        {
            var header = new byte[8]; if (stream.Read(header, 0, header.Length) != header.Length) throw new FormatException("The image file is incomplete.");
            bool png = header[0] == 137 && header[1] == 80 && header[2] == 78 && header[3] == 71 && header[4] == 13 && header[5] == 10 && header[6] == 26 && header[7] == 10;
            bool jpg = header[0] == 255 && header[1] == 216 && header[2] == 255;
            if (!png && !jpg) throw new FormatException("Choose a valid PNG or JPG image.");
        }
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        return Encode(MapImageWindowsDecoder.Read(path));
#else
        // No oversized fallback LoadImage: it could allocate the original huge
        // texture before its dimensions are checked. Small valid files remain usable.
        byte[] bytes = File.ReadAllBytes(path); MapImageRules.ReadDimensions(bytes, out int width, out int height);
        if (width > MaximumSide || height > MaximumSide || bytes.Length > MaximumOutputBytes)
            throw new FormatException("Automatic large-image conversion requires Windows. Export a PNG/JPG up to 2048 pixels and 1 MiB first.");
        return new Result { bytes = bytes, width = width, height = height, originalWidth = width, originalHeight = height };
#endif
    }
    public static void ValidateSourceSize(int width, int height)
    {
        if (width < 1 || height < 1 || width > MaximumSourceSide || height > MaximumSourceSide || (long)width * height > MaximumSourcePixels)
            throw new FormatException("This source image exceeds the import safety limit (32768 pixels per side / 100 megapixels). Export a smaller copy and try again.");
    }
    public static void TargetSize(int width, int height, out int targetWidth, out int targetHeight)
    {
        ValidateSourceSize(width, height);
        double scale = Math.Min(1, (double)MaximumSide / Math.Max(width, height));
        targetWidth = Math.Max(1, (int)Math.Round(width * scale)); targetHeight = Math.Max(1, (int)Math.Round(height * scale));
    }
    public static Result Encode(Pixels input)
    {
        if (input == null || input.width < 1 || input.height < 1 || input.width > MaximumSide || input.height > MaximumSide ||
            input.rgba == null || input.rgba.Length != checked(input.width * input.height * 4)) throw new FormatException("The image decoder returned invalid pixel data.");
        bool alpha = false;
        for (int i = 3; i < input.rgba.Length; i += 4) if (input.rgba[i] != 255) { alpha = true; break; }
        int width = input.width, height = input.height; byte[] pixels = input.rgba;
        while (true)
        {
            byte[] bytes = ImageConversion.EncodeArrayToPNG(pixels, GraphicsFormat.R8G8B8A8_UNorm, (uint)width, (uint)height, (uint)(width * 4));
            if (!alpha && (bytes == null || bytes.Length > MaximumOutputBytes))
                bytes = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_UNorm, (uint)width, (uint)height, (uint)(width * 4), 85);
            if (bytes != null && bytes.Length > 0 && bytes.Length <= MaximumOutputBytes)
            {
                MapImageRules.ReadDimensions(bytes, out int checkedWidth, out int checkedHeight);
                if (checkedWidth != width || checkedHeight != height) throw new FormatException("Converted image dimensions do not match.");
                return new Result { bytes = bytes, width = width, height = height, originalWidth = input.originalWidth, originalHeight = input.originalHeight };
            }
            if (width == 1 && height == 1) throw new FormatException("The image could not be converted within the transfer limit.");
            int nextWidth = Math.Max(1, width * 3 / 4), nextHeight = Math.Max(1, height * 3 / 4);
            pixels = Resize(pixels, width, height, nextWidth, nextHeight); width = nextWidth; height = nextHeight;
        }
    }
    private static byte[] Resize(byte[] source, int width, int height, int newWidth, int newHeight)
    {
        var result = new byte[checked(newWidth * newHeight * 4)];
        for (int y = 0; y < newHeight; y++)
        {
            double fy = Math.Max(0, Math.Min(height - 1, (y + .5) * height / newHeight - .5));
            int y0 = (int)fy, y1 = Math.Min(y0 + 1, height - 1); double vy = fy - y0;
            for (int x = 0; x < newWidth; x++)
            {
                double fx = Math.Max(0, Math.Min(width - 1, (x + .5) * width / newWidth - .5));
                int x0 = (int)fx, x1 = Math.Min(x0 + 1, width - 1); double vx = fx - x0;
                for (int c = 0; c < 4; c++)
                {
                    double a = source[(y0 * width + x0) * 4 + c] * (1 - vx) + source[(y0 * width + x1) * 4 + c] * vx;
                    double b = source[(y1 * width + x0) * 4 + c] * (1 - vx) + source[(y1 * width + x1) * 4 + c] * vx;
                    result[(y * newWidth + x) * 4 + c] = (byte)Math.Round(a * (1 - vy) + b * vy);
                }
            }
        }
        return result;
    }
}
