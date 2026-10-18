using System;
using System.Collections.Generic;

[Serializable]
public class MapSaveData
{
    // Schemas 0–2 use objectFlat. Schema 3 uses integer objectIds for the catalog.
    public int schemaVersion;
    public int mapSize;
    public float cellBaseSize;
    public byte[] groundFlat;
    public byte[] objectFlat;
    public int[] objectIds;
    // Schema 4: separate visual surface IDs, independent of objects and legacy terrain.
    public int[] textureIds;
    public List<DrawingStroke> drawings;
    // Schema 5 embeds image files, deduplicated separately from editable placements.
    public List<MapImageAsset> imageAssets;
    public List<MapImagePlacement> images;
}
