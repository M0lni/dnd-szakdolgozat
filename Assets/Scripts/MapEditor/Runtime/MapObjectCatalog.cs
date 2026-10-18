using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class MapObjectDefinition
{
    public int id;
    public string key;
    public string displayName;
    public string category;
    public string sourceName;
    public string sourceUrl;
    public string license = "CC0-1.0";
    [TextArea] public string tags;
    public Sprite sprite;
    [Range(1, 16)] public int cellsWide = 1, cellsHigh = 1;
}

[CreateAssetMenu(menuName = "DnD/Maps/Object Catalog", fileName = "MapObjectCatalog")]
public sealed class MapObjectCatalog : ScriptableObject
{
    public List<MapObjectDefinition> entries = new List<MapObjectDefinition>();
    private Dictionary<int, MapObjectDefinition> byId;
    private Vector2Int maximumFootprint = Vector2Int.one;
    public Vector2Int MaximumFootprint { get { if (byId == null) RebuildIndex(); return maximumFootprint; } }

    private void OnEnable() { byId = null; }
    private void OnValidate() { byId = null; }
    public void RebuildIndex()
    {
        byId = new Dictionary<int, MapObjectDefinition>();
        maximumFootprint = Vector2Int.one;
        foreach (var item in entries ?? new List<MapObjectDefinition>())
        {
            if (item == null || item.id <= MapObjectRules.MaximumId || string.IsNullOrWhiteSpace(item.key)) continue;
            if (byId.ContainsKey(item.id))
                Debug.LogError("Duplicate object catalog ID " + item.id + ". Fix the catalog before using it.", this);
            else byId.Add(item.id, item);
            maximumFootprint.x = Mathf.Max(maximumFootprint.x, Mathf.Clamp(item.cellsWide, 1, 16));
            maximumFootprint.y = Mathf.Max(maximumFootprint.y, Mathf.Clamp(item.cellsHigh, 1, 16));
        }
    }
    public bool TryGet(int id, out MapObjectDefinition item)
    { if (byId == null) RebuildIndex(); return byId.TryGetValue(id, out item); }
    public List<MapObjectDefinition> Search(string query, string category = null, string source = null)
    {
        return (entries ?? new List<MapObjectDefinition>()).Where(item => item != null && item.sprite != null &&
            item.id > MapObjectRules.MaximumId &&
            (string.IsNullOrEmpty(category) || string.Equals(item.category, category, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(source) || string.Equals(item.sourceName, source, StringComparison.OrdinalIgnoreCase)) &&
            MapObjectSearch.Matches(item, query))
            .OrderBy(item => item.category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.displayName, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.key, StringComparer.Ordinal).ToList();
    }
    public List<string> Categories() => Values(item => item.category);
    public List<string> Sources() => Values(item => item.sourceName);
    private List<string> Values(Func<MapObjectDefinition, string> value)
    {
        return (entries ?? new List<MapObjectDefinition>()).Where(item => item != null && item.sprite != null)
            .Select(value).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
    }
    public void Validate()
    {
        var ids = new HashSet<int>(); var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in entries ?? new List<MapObjectDefinition>())
        {
            if (item == null || item.id <= MapObjectRules.MaximumId || string.IsNullOrWhiteSpace(item.key) ||
                !ids.Add(item.id) || !keys.Add(item.key) || string.IsNullOrWhiteSpace(item.displayName) ||
                string.IsNullOrWhiteSpace(item.category) || string.IsNullOrWhiteSpace(item.sourceName) ||
                item.cellsWide < 1 || item.cellsWide > 16 || item.cellsHigh < 1 || item.cellsHigh > 16)
                throw new FormatException("Catalog entries need unique IDs/keys, names, categories and sources.");
        }
    }
}

public static class MapObjectSearch
{
    public static string Normalize(string text)
    {
        var result = new StringBuilder();
        foreach (char c in (text ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            result.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return result.ToString().Normalize(NormalizationForm.FormC);
    }
    public static bool Matches(MapObjectDefinition item, string query)
    {
        string haystack = Normalize(item.displayName + " " + item.category + " " + item.sourceName + " " + item.tags);
        return Normalize(query).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(token => haystack.Contains(token));
    }
    // Derived from a permanent source key, never from list position or display name.
    public static int StableId(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A permanent object key is required.", nameof(key));
        using (var hash = SHA256.Create())
        {
            byte[] bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(key));
            uint raw = (uint)bytes[0] | ((uint)bytes[1] << 8) | ((uint)bytes[2] << 16) | ((uint)bytes[3] << 24);
            return (int)(raw & 0x3fffffff) + 1024;
        }
    }
}

[Serializable]
public sealed class MapObjectManifest { public int version = 1; public string kind; public List<MapObjectManifestEntry> entries; }
[Serializable]
public sealed class MapObjectManifestEntry
{
    public string key, displayName, category, sourceName, sourceUrl, license, tags, spritePath;
    public int cellsWide = 1, cellsHigh = 1;
    // Optional rectangle in an original PNG atlas, using bottom-left coordinates.
    public int x, y, width, height;
}
