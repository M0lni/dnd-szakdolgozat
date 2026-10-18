using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public static class MapPersistence
{
    public const int CurrentSchema = 5;
    public const int MaximumMapSize = 512;
    public const int MaximumStrokePoints = 200000;
    public const int MaximumTotalPoints = 1000000;
    public const long MaximumFileBytes = 64 * 1024 * 1024;
    public static bool ValidCellSize(float value) => MapCoordinates.Finite(value) && value >= 8 && value <= 512;

    public static bool TryName(string value, out string name, out string error)
    {
        name = (value ?? "").Trim(); error = null;
        if (name.Length == 0 || name.Length > 100 || name.EndsWith(".") || name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0)
        { error = "Use a map name of 1–100 characters without <> : \" / \\ | ? * or a final dot."; return false; }
        foreach (char c in name) if (char.IsControl(c)) { error = "The map name contains a control character."; return false; }
        string stem = name.Split('.')[0].ToUpperInvariant();
        if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem == "CLOCK$" ||
            stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9')
        { error = "This map name is reserved by Windows. Choose another name."; return false; }
        return true;
    }

    public static MapData Decode(MapSaveData save, float legacyCellSize, out float cellSize, out bool migrated)
    {
        if (save == null) throw new FormatException("The map file contains no map data.");
        if (save.schemaVersion < 0 || save.schemaVersion > CurrentSchema) throw new FormatException("Unsupported map schema version.");
        if (save.mapSize < 1 || save.mapSize > MaximumMapSize) throw new FormatException("Map size must be 1–" + MaximumMapSize + ".");
        int count = save.mapSize * save.mapSize;
        bool catalogSchema = save.schemaVersion >= 3;
        if (save.groundFlat == null || save.groundFlat.Length != count ||
            (catalogSchema ? save.objectIds == null || save.objectIds.Length != count : save.objectFlat == null || save.objectFlat.Length != count))
            throw new FormatException("The cell arrays do not match the saved map size.");
        if (save.schemaVersion >= 4 && (save.textureIds == null || save.textureIds.Length != count))
            throw new FormatException("Texture array does not match the saved map size.");
        migrated = save.schemaVersion == 0;
        cellSize = migrated ? legacyCellSize : save.cellBaseSize;
        if (!ValidCellSize(cellSize)) throw new FormatException("Cell size must be a finite number from 8 to 512.");
        var model = new MapData(save.mapSize);
        for (int y = 0; y < save.mapSize; y++)
            for (int x = 0; x < save.mapSize; x++)
            {
                int index = y * save.mapSize + x;
                byte terrain = migrated ? MapTerrainRules.FromLegacy(save.groundFlat[index]) : save.groundFlat[index];
                int obj = catalogSchema ? save.objectIds[index] : save.objectFlat[index];
                int maximumLegacyObject = save.schemaVersion >= 2 ? MapObjectRules.MaximumId : 3;
                if (!MapTerrainRules.IsValid(terrain) || !MapObjectRules.IsValid(obj) || !catalogSchema && obj > maximumLegacyObject)
                    throw new FormatException("Invalid terrain or object ID.");
                int texture = save.schemaVersion >= 4 ? save.textureIds[index] : 0;
                if (texture < 0) throw new FormatException("Invalid texture ID.");
                model.groundLayer[x, y] = terrain; model.objectLayer[x, y] = obj; model.textureLayer[x, y] = texture;
            }
        model.drawingLayer = CloneDrawings(save.drawings ?? new List<DrawingStroke>());
        if (save.schemaVersion >= 5)
            MapImageRules.CloneLayer(save.imageAssets, save.images, save.mapSize, true, out model.imageAssets, out model.images);
        return model;
    }

    public static MapSaveData Encode(MapData model, float cellSize)
    {
        if (model == null || !ValidCellSize(cellSize)) throw new FormatException("Invalid map or cell size.");
        if (model.mapSize < 1 || model.mapSize > MaximumMapSize || model.groundLayer == null || model.objectLayer == null || model.textureLayer == null ||
            model.textureLayer.GetLength(0) != model.mapSize || model.textureLayer.GetLength(1) != model.mapSize ||
            model.groundLayer.GetLength(0) != model.mapSize || model.groundLayer.GetLength(1) != model.mapSize ||
            model.objectLayer.GetLength(0) != model.mapSize || model.objectLayer.GetLength(1) != model.mapSize)
            throw new FormatException("The map model dimensions differ.");
        int count = model.mapSize * model.mapSize;
        var save = new MapSaveData { schemaVersion = CurrentSchema, mapSize = model.mapSize, cellBaseSize = cellSize,
            groundFlat = new byte[count], objectIds = new int[count], textureIds = new int[count], drawings = CloneDrawings(model.drawingLayer) };
        for (int y = 0; y < model.mapSize; y++)
            for (int x = 0; x < model.mapSize; x++)
            {
                byte terrain = model.groundLayer[x, y]; int obj = model.objectLayer[x, y];
                if (!MapTerrainRules.IsValid(terrain) || !MapObjectRules.IsValid(obj)) throw new FormatException("Unknown terrain or object ID.");
                int texture = model.textureLayer[x, y];
                if (texture < 0) throw new FormatException("Invalid texture ID.");
                save.textureIds[y * model.mapSize + x] = texture;
                save.groundFlat[y * model.mapSize + x] = terrain; save.objectIds[y * model.mapSize + x] = obj;
            }
        MapImageRules.CloneLayer(model.imageAssets, model.images, model.mapSize, true, out save.imageAssets, out save.images);
        return save;
    }

    private static List<DrawingStroke> CloneDrawings(List<DrawingStroke> drawings)
    {
        if (drawings == null) throw new FormatException("The drawing list is missing.");
        var result = new List<DrawingStroke>(); int total = 0;
        foreach (var stroke in drawings)
        {
            if (stroke == null || stroke.points == null || stroke.points.Count == 0 || stroke.points.Count > MaximumStrokePoints ||
                !MapCoordinates.Finite(stroke.width) || stroke.width <= 0 || stroke.width > 1024 || !FiniteColor(stroke.color))
                throw new FormatException("A drawing contains invalid points, width or color.");
            total += stroke.points.Count;
            if (total > MaximumTotalPoints) throw new FormatException("The map contains too many drawing points.");
            var copy = new DrawingStroke { width = stroke.width, color = stroke.color, points = new List<Vector2>(stroke.points.Count) };
            foreach (var point in stroke.points)
            {
                if (!MapCoordinates.Finite(point.x) || !MapCoordinates.Finite(point.y) || Mathf.Abs(point.x) > 1000000 || Mathf.Abs(point.y) > 1000000)
                    throw new FormatException("A drawing contains an invalid coordinate.");
                copy.points.Add(point);
            }
            MapCoordinates.RecalculateBounds(copy); result.Add(copy);
        }
        return result;
    }
    private static bool FiniteColor(Color color) => MapCoordinates.Finite(color.r) && MapCoordinates.Finite(color.g) &&
        MapCoordinates.Finite(color.b) && MapCoordinates.Finite(color.a) && color.r >= 0 && color.r <= 1 &&
        color.g >= 0 && color.g <= 1 && color.b >= 0 && color.b <= 1 && color.a >= 0 && color.a <= 1;

    public static MapData Read(string path, float legacyCellSize, out float cellSize, out bool migrated)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("The selected map file does not exist.");
        if (info.Length > MaximumFileBytes) throw new FormatException("The map file exceeds 64 MiB.");
        return Decode(JsonUtility.FromJson<MapSaveData>(File.ReadAllText(path)), legacyCellSize, out cellSize, out migrated);
    }
    public static void WriteAtomic(string path, MapData model, float cellSize, bool backupLegacy)
    {
        string json = JsonUtility.ToJson(Encode(model, cellSize), true);
        if (Encoding.UTF8.GetByteCount(json) > MaximumFileBytes) throw new FormatException("The map exceeds the 64 MiB file limit.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                string backup = path + ".legacy.bak";
                if (backupLegacy && !File.Exists(backup)) File.Copy(path, backup);
                File.Replace(temporary, path, null);
            }
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
