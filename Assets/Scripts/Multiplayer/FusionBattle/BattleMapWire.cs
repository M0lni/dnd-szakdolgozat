using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DnD.Multiplayer
{
    // Each Fusion reliable message is bounded. Images are separate immutable blobs;
    // painting, moving an image and Undo never embed its bytes in map metadata.
    public static class BattleMapWire
    {
        public const int ChunkBytes = 8 * 1024, HeaderBytes = 81;
        public const int MaximumCompressedBytes = 16 * 1024 * 1024;
        public const int MaximumJsonBytes = 64 * 1024 * 1024;
        public const int MaximumBufferedBytes = MaximumCompressedBytes + MapImageRules.MaximumTotalBytes;

        [Serializable]
        public sealed class Document
        {
            public int protocol = 2, revision, epoch;
            public string name, catalog;
            public MapSaveData map;
        }
        public sealed class Snapshot
        {
            public Document document;
            public byte[] compressed;
            public string hash;
            public readonly Dictionary<string, MapImageAsset> assets = new Dictionary<string, MapImageAsset>(StringComparer.Ordinal);
        }
        public sealed class Chunk
        {
            public byte kind;
            public int revision, index, count, total;
            public string hash;
            public byte[] payload;
        }
        public sealed class Assembly
        {
            public readonly byte Kind;
            public readonly int Revision, Total, Count;
            public readonly string Hash;
            private readonly byte[] buffer;
            private readonly bool[] received;
            private int completed;
            public int ReceivedBytes { get; private set; }
            public Assembly(Chunk chunk)
            {
                Kind = chunk.kind; Revision = chunk.revision; Hash = chunk.hash;
                Total = chunk.total; Count = chunk.count;
                buffer = new byte[Total]; received = new bool[Count];
            }
            public bool Add(Chunk chunk)
            {
                if (chunk.kind != Kind || chunk.revision != Revision || chunk.hash != Hash || chunk.total != Total || chunk.count != Count)
                    throw new FormatException("Inconsistent map transfer chunks.");
                if (!received[chunk.index])
                {
                    Buffer.BlockCopy(chunk.payload, 0, buffer, chunk.index * ChunkBytes, chunk.payload.Length);
                    received[chunk.index] = true; completed++; ReceivedBytes += chunk.payload.Length;
                }
                return completed == Count;
            }
            public byte[] Complete()
            {
                if (completed != Count || MapImageRules.Hash(buffer) != Hash) throw new FormatException("Map transfer checksum failed.");
                return buffer;
            }
        }

        public static bool ValidHash(string value) => value != null && value.Length == 64 &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');

        public static Snapshot Capture(MapManager manager, int revision)
        {
            if (revision < 1) throw new ArgumentOutOfRangeException(nameof(revision));
            var save = manager.CaptureSnapshot();
            var result = new Snapshot();
            var descriptors = new List<MapImageAsset>();
            foreach (var asset in save.imageAssets)
            {
                result.assets.Add(asset.id, asset);
                descriptors.Add(new MapImageAsset { id = asset.id, pixelWidth = asset.pixelWidth, pixelHeight = asset.pixelHeight });
            }
            save.imageAssets = descriptors;
            string name = MapPersistence.TryName(manager.currentMapName, out var valid, out _) ? valid : "Battle map";
            result.document = new Document { revision = revision, epoch = manager.WorkspaceEpoch, name = name, catalog = Catalog(manager), map = save };
            byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(result.document));
            if (json.Length > MaximumJsonBytes) throw new FormatException("The shared map metadata exceeds 64 MiB.");
            result.compressed = Compress(json);
            if (result.compressed.Length > MaximumCompressedBytes) throw new FormatException("The compressed shared map exceeds 16 MiB.");
            result.hash = MapImageRules.Hash(result.compressed);
            return result;
        }
        public static byte[] Compress(byte[] bytes)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, System.IO.Compression.CompressionLevel.Fastest, true)) gzip.Write(bytes, 0, bytes.Length);
                return output.ToArray();
            }
        }
        public static byte[] Decompress(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumCompressedBytes) throw new FormatException("Invalid compressed map size.");
            using (var input = new MemoryStream(bytes, false))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                var block = new byte[8192]; int count;
                while ((count = gzip.Read(block, 0, block.Length)) > 0)
                {
                    if (output.Length + count > MaximumJsonBytes) throw new FormatException("Expanded map metadata exceeds 64 MiB.");
                    output.Write(block, 0, count);
                }
                return output.ToArray();
            }
        }
        public static Document ReadDocument(byte[] compressed, int revision)
        {
            var value = JsonUtility.FromJson<Document>(Encoding.UTF8.GetString(Decompress(compressed)));
            if (value == null || value.protocol != 2 || value.epoch < 1 || value.revision != revision || revision < 1 || value.map == null || !ValidHash(value.catalog) ||
                !MapPersistence.TryName(value.name, out _, out _)) throw new FormatException("Invalid shared map metadata.");
            var map = value.map;
            if (map.schemaVersion != MapPersistence.CurrentSchema || map.imageAssets == null || map.images == null ||
                map.imageAssets.Count > MapImageRules.MaximumAssets || map.images.Count > MapImageRules.MaximumPlacements)
                throw new FormatException("Invalid map image lists or schema.");
            var assets = new HashSet<string>(StringComparer.Ordinal); long pixels = 0;
            foreach (var asset in map.imageAssets)
            {
                if (asset == null || !ValidHash(asset.id) || !assets.Add(asset.id) || !string.IsNullOrEmpty(asset.encodedData) ||
                    asset.pixelWidth < 1 || asset.pixelHeight < 1 || asset.pixelWidth > MapImageRules.MaximumDimension || asset.pixelHeight > MapImageRules.MaximumDimension)
                    throw new FormatException("Invalid map image descriptor.");
                pixels += (long)asset.pixelWidth * asset.pixelHeight;
            }
            if (pixels > MapImageRules.MaximumTotalPixels) throw new FormatException("The shared map exceeds its image pixel budget.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var image in map.images)
                if (!MapImageRules.ValidPlacement(image, map.mapSize) || !ids.Add(image.id) || !assets.Contains(image.assetId))
                    throw new FormatException("Invalid shared map image placement.");
            // Validate all cells and drawings before requesting image files.
            var bare = new MapSaveData { schemaVersion = map.schemaVersion, mapSize = map.mapSize, cellBaseSize = map.cellBaseSize,
                groundFlat = map.groundFlat, objectIds = map.objectIds, textureIds = map.textureIds, drawings = map.drawings,
                imageAssets = new List<MapImageAsset>(), images = new List<MapImagePlacement>() };
            MapPersistence.Decode(bare, map.cellBaseSize, out _, out _);
            return value;
        }
        public static byte[] WriteChunk(byte kind, int revision, string hash, byte[] source, int index)
        {
            int count = (source.Length + ChunkBytes - 1) / ChunkBytes;
            if (index < 0 || index >= count || !ValidHash(hash)) throw new ArgumentException("Invalid outgoing map chunk.");
            int offset = index * ChunkBytes, length = Math.Min(ChunkBytes, source.Length - offset);
            using (var stream = new MemoryStream(HeaderBytes + length))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(kind); writer.Write(revision); writer.Write(Encoding.ASCII.GetBytes(hash));
                writer.Write(index); writer.Write(count); writer.Write(source.Length); writer.Write(source, offset, length);
                return stream.ToArray();
            }
        }
        public static Chunk ReadChunk(byte[] bytes)
        {
            if (bytes == null || bytes.Length <= HeaderBytes || bytes.Length > HeaderBytes + ChunkBytes) throw new FormatException("Invalid map chunk size.");
            using (var stream = new MemoryStream(bytes, false))
            using (var reader = new BinaryReader(stream))
            {
                var chunk = new Chunk { kind = reader.ReadByte(), revision = reader.ReadInt32(), hash = Encoding.ASCII.GetString(reader.ReadBytes(64)),
                    index = reader.ReadInt32(), count = reader.ReadInt32(), total = reader.ReadInt32() };
                int maximum = chunk.kind == (byte)'M' ? MaximumCompressedBytes : chunk.kind == (byte)'I' ? MapImageRules.MaximumImageBytes : 0;
                if (chunk.revision < 1 || !ValidHash(chunk.hash) || chunk.total < 1 || chunk.total > maximum || chunk.index < 0 ||
                    chunk.count != (chunk.total + ChunkBytes - 1) / ChunkBytes || chunk.index >= chunk.count ||
                    bytes.Length - HeaderBytes != Math.Min(ChunkBytes, chunk.total - chunk.index * ChunkBytes))
                    throw new FormatException("Invalid map chunk header.");
                chunk.payload = reader.ReadBytes(bytes.Length - HeaderBytes); return chunk;
            }
        }
        public static string Catalog(MapManager manager)
        {
            var text = new StringBuilder("dnd-map-catalog-v1\n");
            AppendCatalog(text, manager.textureCatalog); AppendCatalog(text, manager.objectCatalog);
            foreach (var sprite in manager.objectSprites ?? Array.Empty<Sprite>()) text.Append(sprite == null ? "-" : sprite.name).Append('\n');
            return MapImageRules.Hash(Encoding.UTF8.GetBytes(text.ToString()));
        }
        private static void AppendCatalog(StringBuilder text, MapObjectCatalog catalog)
        {
            text.Append("catalog\n");
            if (catalog?.entries == null) return;
            foreach (var item in catalog.entries.Where(e => e != null).OrderBy(e => e.id))
                text.Append(item.id).Append(':').Append(item.key).Append(':').Append(item.cellsWide).Append(':').Append(item.cellsHigh)
                    .Append(':').Append(item.sprite == null ? "-" : item.sprite.name).Append('\n');
        }
    }
}
