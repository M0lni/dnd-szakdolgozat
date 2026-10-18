using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// ============================================================
// INDEX ENTRY: Egy szörny "címkártyája" az indexből
// ============================================================

[Serializable]
public class BestiaryIndexEntry
{
    [JsonProperty("id")] public string Id;
    [JsonProperty("name")] public string Name;
    [JsonProperty("source")] public string Source;
    [JsonProperty("cr")] public string CrRaw;
    [JsonProperty("ac")] public int? Ac;
    [JsonProperty("hp")] public int? Hp;
    [JsonProperty("icon")] public string Icon; // null lehet
    [JsonProperty("type"), JsonConverter(typeof(DnD.Bestiary.BestiaryTypeConverter))] public string Type;
    [JsonProperty("sourceCode")] public string SourceCode;
    [JsonProperty("segmentFile")] public string SegmentFile;
    [JsonProperty("missingStats")] public string[] MissingStats;
    [JsonProperty("tokenImagePath")] public string TokenImagePath;
    [JsonProperty("portraitImagePath")] public string PortraitImagePath;

    // --- Futás közben számolt mezők (nem a JSON-ból jönnek) ---

    [JsonIgnore] public string SegmentFileName;   // pl. "bestiary_segment_AI.json"
    [JsonIgnore] public float? CrNumeric;         // pl. 0.125, 0.5, 5, 15
}

// ============================================================
// BESTIARY INDEX: Betöltés, cache, keresés
// ============================================================

public class BestiaryIndex : MonoBehaviour
{
    [Header("Fájl útvonalak")]
    [Tooltip("Relatív út a StreamingAssets mappán belül")]
    [SerializeField] private string indexFilePath = "Data/Bestiary/bestiary_index.json";

    [Tooltip("Segment fájl neve minta: {0} helyére a Source mező értéke kerül")]
    [SerializeField] private string segmentFilePattern = "bestiary_segment_{0}.json";

    [Header("Opcionális: Source → Segment override")]
    [Tooltip("Ha egy source nem egyezik a fájlnévvel, itt felülírható")]
    public IReadOnlyList<BestiaryIndexEntry> AllEntries => _all;
    [SerializeField] private List<SourceSegmentMapping> segmentOverrides = new List<SourceSegmentMapping>();

    [Serializable]
    public struct SourceSegmentMapping
    {
        public string source;
        public string segmentFileName;
    }

    // --- Belső cache ---
    private Dictionary<string, BestiaryIndexEntry> _byId = new Dictionary<string, BestiaryIndexEntry>();
    private List<BestiaryIndexEntry> _all = new List<BestiaryIndexEntry>();
    private bool _loaded = false;
    private bool _loading = false;

    public bool IsLoaded => _loaded;
    public bool IsLoading => _loading;
    public int Count => _all.Count;
    public event Action OnLoaded;
    public event Action<string> OnError;

    // ============================================================
    // BETÖLTÉS
    // ============================================================

    public void LoadIndex()
    {
        if (_loaded || _loading) return;
        _loading = true;
        StartCoroutine(LoadCoroutine());
    }

    private System.Collections.IEnumerator LoadCoroutine()
    {
        string path = Path.Combine(Application.streamingAssetsPath, indexFilePath);
        string json = null;

#if UNITY_ANDROID && !UNITY_EDITOR
        // Android: UnityWebRequest kell a StreamingAssets-hez
        using (var www = UnityEngine.Networking.UnityWebRequest.Get(path))
        {
            yield return www.SendWebRequest();
            if (www.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
            {
                Fail($"Failed to load the index: {www.error}");
                yield break;
            }
            json = www.downloadHandler.text;
        }
#else
        // PC / Editor: közvetlen fájl olvasás
        try { json = File.ReadAllText(path); }
        catch (Exception ex)
        {
            Fail($"Failed to read the file ({indexFilePath}): {ex.Message}");
            yield break;
        }
#endif

        if (!ParseIndex(json)) yield break;
        _loading = false;
        _loaded = true;
        OnLoaded?.Invoke();
    }

    // ============================================================
    // PARSE: Robust, hibatűrő
    // ============================================================

    private void Fail(string message)
    {
        _loading = false;
        _loaded = false;
        Debug.LogError("[BestiaryIndex] " + message, this);
        OnError?.Invoke(message);
    }

    private bool ParseIndex(string json)
    {
        var settings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            Error = (sender, args) =>
            {
                Debug.LogWarning($"[BestiaryIndex] Parse figyelmeztetés: {args.ErrorContext.Path} — {args.ErrorContext.Error.Message}");
                args.ErrorContext.Handled = true;
            }
        };

        try
        {
            JArray array = JArray.Parse(json);
            _all.Clear(); _byId.Clear();
            var serializer = JsonSerializer.Create(settings);

            foreach (var token in array)
            {
                try
                {
                    var entry = token.ToObject<BestiaryIndexEntry>(serializer);
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name))
                        continue;

                    // CR számmá alakítása szűréshez
                    entry.CrNumeric = ParseCr(entry.CrRaw);

                    // Segment fájlnév feloldása (override vagy pattern)
                    entry.SegmentFileName = ResolveEntrySegmentFileName(entry);
                    if (!SafeFile(entry.SegmentFileName))
                        throw new InvalidDataException("Invalid segment filename for " + entry.Id);

                    // Duplikátum ellenőrzés
                    if (_byId.ContainsKey(entry.Id))
                    {
                        Debug.LogWarning($"[BestiaryIndex] Duplikált ID kihagyva: {entry.Id}");
                        continue;
                    }

                    _byId[entry.Id] = entry;
                    _all.Add(entry);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[BestiaryIndex] Bejegyzés kihagyva: {ex.Message}");
                }
            }

            if (_all.Count == 0) { Fail("The bestiary index contains no valid records."); return false; }
            Debug.Log($"[BestiaryIndex] Betöltve: {_all.Count} bejegyzés. Források: {string.Join(", ", GetAllSources())}");
            return true;
        }
        catch (Exception ex)
        {
            _all.Clear(); _byId.Clear();
            Fail($"Failed to parse the index: {ex.Message}");
            return false;
        }
    }

    // ============================================================
    // CR PARSER: "1/8" → 0.125, "1/2" → 0.5, "12" → 12
    // ============================================================

    private float? ParseCr(string cr)
    {
        return DnD.Bestiary.BestiaryBrowserData.ParseCr(cr);
    }

    // ============================================================
    // SEGMENT FÁJLNÉV FELDOLDÁS
    // ============================================================

    private string ResolveSegmentFileName(string source, string jsonFile = null)
    {
        if (string.IsNullOrEmpty(source)) return string.Format(segmentFilePattern, "UNKNOWN");

        var overrideEntry = segmentOverrides.FirstOrDefault(o => string.Equals(o.source, source, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(overrideEntry.segmentFileName))
            return overrideEntry.segmentFileName;

        return string.IsNullOrEmpty(jsonFile) ? string.Format(segmentFilePattern, source) : jsonFile;
    }

    // ============================================================
    // KERESŐ API
    // ============================================================

    /// <summary>Egyedi ID alapján keres. Null, ha nincs ilyen.</summary>
    public BestiaryIndexEntry GetById(string id)
    {
        _byId.TryGetValue(id, out var e);
        return e;
    }

    /// <summary>Név alapján keres (tartalmazás, kis-nagybetű nem számít).</summary>
    public IReadOnlyList<BestiaryIndexEntry> SearchByName(string query, int limit = 50)
    {
        if (string.IsNullOrWhiteSpace(query)) return _all.Take(limit).ToList();
        var q = query.ToLowerInvariant();
        return _all.Where(x => x.Name != null && x.Name.ToLowerInvariant().Contains(q))
                   .Take(limit).ToList();
    }

    /// <summary>Összes adott forráskönyvből származó szörny.</summary>
    public IReadOnlyList<BestiaryIndexEntry> GetBySource(string source)
    {
        return _all.Where(x => x.Source == source).ToList();
    }

    /// <summary>CR tartomány szűrés (mindkét határ opcionális).</summary>
    public IReadOnlyList<BestiaryIndexEntry> FilterByCrRange(float? minCr, float? maxCr)
    {
        var query = _all.AsEnumerable();
        if (minCr.HasValue)
            query = query.Where(x => x.CrNumeric.HasValue && x.CrNumeric.Value >= minCr.Value);
        if (maxCr.HasValue)
            query = query.Where(x => x.CrNumeric.HasValue && x.CrNumeric.Value <= maxCr.Value);
        return query.ToList();
    }

    /// <summary>Összes egyedi forráskönyv kód, ABC sorrendben.</summary>
    public IReadOnlyList<string> GetAllSources()
    {
        return _all.Select(x => x.Source).Where(s => !string.IsNullOrEmpty(s))
                   .Distinct().OrderBy(x => x).ToList();
    }

    /// <summary>Segment fájl nevének lekérdezése source alapján.</summary>
    public string GetSegmentFileName(string source)
    {
        return ResolveSegmentFileName(source);
    }

    public string ResolveEntrySegmentFileName(BestiaryIndexEntry entry)
    {
        return ResolveSegmentFileName(entry.Source, entry.SegmentFile);
    }

    public IReadOnlyList<BestiaryIndexEntry> SearchByNameOrType(string query, int limit = 100)
    {
        if (string.IsNullOrWhiteSpace(query)) return _all.Take(limit).ToList();

        var q = query.ToLowerInvariant();
        var seen = new HashSet<string>(); // Duplikáció elkerülése ID alapján
        var results = new List< BestiaryIndexEntry > ();

        foreach (var entry in _all)
        {
            if (results.Count >= limit) break;

            bool nameMatch = entry.Name != null && entry.Name.ToLowerInvariant().Contains(q);
            bool typeMatch = entry.Type != null && entry.Type.ToLowerInvariant().Contains(q);

            if ((nameMatch || typeMatch) && seen.Add(entry.Id))
            {
                results.Add(entry);
            }
        }

        return results;
    }

    public void SortBy(List<BestiaryIndexEntry> list, SortField field, bool ascending)
    {
        list.Sort((a, b) => DnD.Bestiary.BestiaryBrowserData.Compare(a, b, field, ascending));
    }

    private static bool SafeFile(string value) => !string.IsNullOrWhiteSpace(value)
        && value.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && value != "." && value != ".."
        && value.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    public enum SortField { Name, Cr, Hp, Ac, Source, Type }
}
