using System;
using System.Collections.Generic;
using UnityEngine;

public enum MapTerrainType : byte
{
    Traversable = 0,
    DifficultTerrain = 1,
    Hole = 2,
    Solid = 3
}

public static class MapObjectRules
{
    public const int MaximumId = 4;
    // MaximumId only describes the four legacy sprite slots, not catalog capacity.
    public static bool IsValid(int value) => value >= 0;
    public static string Name(int value)
    {
        switch (value)
        {
            case 0: return "None";
            case 1: return "Tree";
            case 2: return "Chair";
            case 3: return "Table";
            case 4: return "Wall";
            default: return "Unknown";
        }
    }
}

public static class MapTerrainRules
{
    public static bool IsValid(int value) => value >= 0 && value <= 3;
    public static bool Walkable(MapTerrainType type) => type == MapTerrainType.Traversable || type == MapTerrainType.DifficultTerrain;
    public static bool BlocksSight(MapTerrainType type) => type == MapTerrainType.Solid;
    // Zero means ordinary ground movement cannot enter; future combat can handle flying/jumping separately.
    public static int TerrainCost(MapTerrainType type) => !Walkable(type) ? 0 : type == MapTerrainType.DifficultTerrain ? 2 : 1;
    public static string Name(MapTerrainType type)
    {
        switch (type)
        {
            case MapTerrainType.Traversable: return "Traversable";
            case MapTerrainType.DifficultTerrain: return "Difficult Terrain";
            case MapTerrainType.Hole: return "Hole";
            default: return "Solid";
        }
    }
    public static byte FromLegacy(byte value)
    {
        switch (value)
        {
            case 0: case 1: return (byte)MapTerrainType.Traversable; // old grass/stone
            case 2: return (byte)MapTerrainType.DifficultTerrain; // old water placeholder
            case 3: return (byte)MapTerrainType.Hole;
            case 4: return (byte)MapTerrainType.Solid;
            default: throw new FormatException("Unknown legacy ground type: " + value);
        }
    }
}

[Serializable]
public class MapData
{
    public int mapSize;
    // Inert legacy terrain values retained only to round-trip old map files.
    public byte[,] groundLayer;
    // Visual surface catalog IDs. 0 = no texture; no movement or visibility rules.
    public int[,] textureLayer;
    // 0=None; 1–4 retain legacy Tree/Chair/Table/Wall IDs. Catalog IDs are stable integers.
    public int[,] objectLayer;
    public List<DrawingStroke> drawingLayer;
    public List<MapImageAsset> imageAssets = new List<MapImageAsset>();
    public List<MapImagePlacement> images = new List<MapImagePlacement>();

    public MapData(int size)
    {
        if (size < 1 || size > MapPersistence.MaximumMapSize) throw new ArgumentOutOfRangeException(nameof(size));
        mapSize = size; groundLayer = new byte[size, size]; objectLayer = new int[size, size];
        textureLayer = new int[size, size];
        drawingLayer = new List<DrawingStroke>();
    }
    public bool ContainsCell(int x, int y) => x >= 0 && y >= 0 && x < mapSize && y < mapSize;
    public MapTerrainType GetTerrain(int x, int y)
    {
        if (!ContainsCell(x, y)) throw new ArgumentOutOfRangeException();
        return (MapTerrainType)groundLayer[x, y];
    }
}

[Serializable]
public class DrawingStroke
{
    // Map-local coordinates at zoom 1: x grows right, y grows down as negative values.
    public List<Vector2> points = new List<Vector2>();
    public Color color = Color.black;
    public float width = 3f;
    [NonSerialized] public float minX, minY, maxX, maxY;
}
