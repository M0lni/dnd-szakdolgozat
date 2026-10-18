using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

public enum MapImageLayer { Background, Surface, Foreground }

[Serializable]
public sealed class MapImageAsset
{
    public string id, encodedData;
    public int pixelWidth, pixelHeight;
    public MapImageAsset Copy() => new MapImageAsset { id = id, encodedData = encodedData, pixelWidth = pixelWidth, pixelHeight = pixelHeight };
}

[Serializable]
public sealed class MapImagePlacement
{
    public string id, assetId, name;
    // Center position and dimensions in cells. Y grows down. Angle grows clockwise.
    public float x, y, width = 10, height = 10, angle, opacity = 1;
    public bool visible = true, locked;
    public MapImageLayer layer = MapImageLayer.Surface;
    public MapImagePlacement Copy() => new MapImagePlacement { id = id, assetId = assetId, name = name,
        x = x, y = y, width = width, height = height, angle = angle, opacity = opacity, visible = visible, locked = locked, layer = layer };
}

public static class MapImageRules
{
    public const int MaximumAssets = 32, MaximumPlacements = 64, MaximumDimension = 4096;
    public const int MaximumImageBytes = 8 * 1024 * 1024, MaximumTotalBytes = 24 * 1024 * 1024;
    public const long MaximumTotalPixels = 32L * 1024 * 1024;
    public static string Hash(byte[] bytes)
    { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    public static bool ValidPlacement(MapImagePlacement item, int size)
    {
        return item != null && !string.IsNullOrWhiteSpace(item.id) && item.id.Length <= 64 && !string.IsNullOrWhiteSpace(item.assetId) &&
            !string.IsNullOrWhiteSpace(item.name) && item.name.Length <= 128 &&
            MapCoordinates.Finite(item.x) && item.x >= 0 && item.x <= size && MapCoordinates.Finite(item.y) && item.y >= 0 && item.y <= size &&
            MapCoordinates.Finite(item.width) && item.width >= 0.01f && item.width <= 2048 &&
            MapCoordinates.Finite(item.height) && item.height >= 0.01f && item.height <= 2048 &&
            MapCoordinates.Finite(item.angle) && Mathf.Abs(item.angle) <= 36000 &&
            MapCoordinates.Finite(item.opacity) && item.opacity >= 0 && item.opacity <= 1 && (int)item.layer >= 0 && (int)item.layer <= 2;
    }
    public static float NormalizeAngle(float value) => (value % 360 + 360) % 360;
    public static void CloneLayer(List<MapImageAsset> assets, List<MapImagePlacement> images, int size, bool validateBytes,
        out List<MapImageAsset> assetCopies, out List<MapImagePlacement> imageCopies)
    {
        if (assets == null || images == null || assets.Count > MaximumAssets || images.Count > MaximumPlacements)
            throw new FormatException("Map image lists are missing or exceed their limits.");
        assetCopies = new List<MapImageAsset>(); imageCopies = new List<MapImagePlacement>();
        var assetIds = new HashSet<string>(StringComparer.Ordinal); var ids = new HashSet<string>(StringComparer.Ordinal);
        long totalBytes = 0, totalPixels = 0;
        foreach (var asset in assets)
        {
            if (asset == null || asset.id == null || asset.id.Length != 64 || !assetIds.Add(asset.id) ||
                string.IsNullOrEmpty(asset.encodedData) || asset.encodedData.Length > ((MaximumImageBytes + 2) / 3) * 4 ||
                asset.pixelWidth < 1 || asset.pixelHeight < 1 || asset.pixelWidth > MaximumDimension || asset.pixelHeight > MaximumDimension)
                throw new FormatException("Invalid or duplicate embedded image asset.");
            totalPixels += (long)asset.pixelWidth * asset.pixelHeight;
            // Base64 must have canonical length/padding. Full data validation occurs on save/load/import.
            if (asset.encodedData.Length % 4 != 0) throw new FormatException("Invalid image encoding length.");
            int padding = asset.encodedData.EndsWith("==", StringComparison.Ordinal) ? 2 : asset.encodedData.EndsWith("=", StringComparison.Ordinal) ? 1 : 0;
            totalBytes += asset.encodedData.Length / 4 * 3 - padding;
            if (validateBytes)
            {
                byte[] bytes = Convert.FromBase64String(asset.encodedData);
                ReadDimensions(bytes, out int width, out int height);
                if (width != asset.pixelWidth || height != asset.pixelHeight || Hash(bytes) != asset.id)
                    throw new FormatException("Embedded image dimensions or hash do not match its data.");
            }
            assetCopies.Add(asset.Copy());
        }
        if (totalBytes > MaximumTotalBytes || totalPixels > MaximumTotalPixels)
            throw new FormatException("Embedded images exceed the 24 MiB or total pixel budget.");
        foreach (var item in images)
        {
            if (!ValidPlacement(item, size) || !ids.Add(item.id) || !assetIds.Contains(item.assetId))
                throw new FormatException("Invalid image placement, duplicate ID, or missing image asset.");
            imageCopies.Add(item.Copy());
        }
    }
    public static void ReadDimensions(byte[] bytes, out int width, out int height)
    {
        width = height = 0;
        if (bytes == null || bytes.Length < 24 || bytes.Length > MaximumImageBytes) throw new FormatException("Image must be PNG/JPG and at most 8 MiB.");
        if (bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71 && bytes[4] == 13 && bytes[5] == 10 && bytes[6] == 26 && bytes[7] == 10 &&
            bytes[8] == 0 && bytes[9] == 0 && bytes[10] == 0 && bytes[11] == 13 && bytes[12] == 73 && bytes[13] == 72 && bytes[14] == 68 && bytes[15] == 82)
        {
            uint w = ReadBigEndian(bytes, 16), h = ReadBigEndian(bytes, 20);
            if (w > MaximumDimension || h > MaximumDimension) throw new FormatException("Image dimensions exceed 4096 pixels.");
            width = (int)w; height = (int)h;
        }
        else if (bytes[0] == 255 && bytes[1] == 216)
        {
            int position = 2;
            while (position < bytes.Length)
            {
                if (bytes[position++] != 255) throw new FormatException("Invalid JPEG marker.");
                while (position < bytes.Length && bytes[position] == 255) position++;
                if (position >= bytes.Length) break;
                int marker = bytes[position++];
                if (marker == 217 || marker == 218) break;
                if (marker == 216 || marker == 1 || marker >= 208 && marker <= 215) continue;
                if (position + 2 > bytes.Length) break;
                int length = bytes[position] * 256 + bytes[position + 1];
                if (length < 2 || position + length > bytes.Length) throw new FormatException("Truncated JPEG segment.");
                if (marker >= 192 && marker <= 207 && marker != 196 && marker != 200 && marker != 204)
                {
                    if (length < 8) throw new FormatException("Invalid JPEG frame.");
                    height = bytes[position + 3] * 256 + bytes[position + 4]; width = bytes[position + 5] * 256 + bytes[position + 6]; break;
                }
                position += length;
            }
        }
        if (width < 1 || height < 1 || width > MaximumDimension || height > MaximumDimension)
            throw new FormatException("Image must be PNG/JPG, with dimensions 1–4096 pixels.");
    }
    private static uint ReadBigEndian(byte[] bytes, int offset) => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
    public static Vector2 LocalPoint(MapImagePlacement item, Vector2 cells)
    {
        Vector2 delta = cells - new Vector2(item.x, item.y); float angle = -item.angle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(angle) * delta.x - Mathf.Sin(angle) * delta.y, Mathf.Sin(angle) * delta.x + Mathf.Cos(angle) * delta.y);
    }
    public static bool Contains(MapImagePlacement item, Vector2 cells)
    {
        Vector2 local = LocalPoint(item, cells);
        return Mathf.Abs(local.x) <= item.width * 0.5f && Mathf.Abs(local.y) <= item.height * 0.5f;
    }
}

// Image bytes are immutable strings shared between snapshots; placements are copied.
public sealed class MapImageStateAction : MapAction
{
    private readonly List<MapImageAsset> beforeAssets, afterAssets;
    private readonly List<MapImagePlacement> beforeImages, afterImages;
    private readonly int mapSize;
    public MapImageStateAction(MapData before, MapData after)
    {
        mapSize = before.mapSize;
        if (after.mapSize != mapSize) throw new InvalidOperationException("Image action map sizes differ.");
        MapImageRules.CloneLayer(before.imageAssets, before.images, mapSize, false, out beforeAssets, out beforeImages);
        MapImageRules.CloneLayer(after.imageAssets, after.images, mapSize, false, out afterAssets, out afterImages);
    }
    public override void ExecuteUndo(MapData data) { Apply(data, beforeAssets, beforeImages); }
    public override void ExecuteRedo(MapData data) { Apply(data, afterAssets, afterImages); }
    private void Apply(MapData data, List<MapImageAsset> assets, List<MapImagePlacement> images)
    {
        if (data.mapSize != mapSize) throw new InvalidOperationException("Image history belongs to another map size.");
        MapImageRules.CloneLayer(assets, images, mapSize, false, out data.imageAssets, out data.images);
    }
}
