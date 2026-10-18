using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public class BestiarySegmentLoader : MonoBehaviour
{
    [SerializeField] private string segmentsPath = "Data/Bestiary";
    private readonly Dictionary<string, Dictionary<string, JObject>> segments = new Dictionary<string, Dictionary<string, JObject>>();
    private readonly Dictionary<string, CharacterData> characters = new Dictionary<string, CharacterData>();
    public string LastError { get; private set; }

    // The caller receives its own record; the cache cannot be edited by a details panel.
    public JObject LoadMonsterRecord(BestiaryIndexEntry entry)
    {
        LastError = null;
        if (entry == null || string.IsNullOrWhiteSpace(entry.Id)) return FailRecord("Missing bestiary entry.");
        string filename = entry.SegmentFileName;
        if (string.IsNullOrWhiteSpace(filename) || filename.IndexOfAny(new[] { '/', '\\', ':' }) >= 0
            || !filename.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return FailRecord("Invalid segment filename for " + entry.Name + ".");
        if (!segments.TryGetValue(filename, out var records))
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return FailRecord("This synchronous bestiary loader is intended for the desktop application.");
#else
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, segmentsPath, filename);
                var array = JObject.Parse(File.ReadAllText(path))["monsters"] as JArray;
                if (array == null) return FailRecord("Missing monsters array in " + filename + ".");
                records = new Dictionary<string, JObject>(StringComparer.Ordinal);
                foreach (var token in array)
                {
                    if (!(token is JObject record)) continue;
                    string id = record["id"]?.Value<string>();
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (records.ContainsKey(id)) return FailRecord("Duplicate monster ID in " + filename + ": " + id);
                    records.Add(id, record);
                }
                segments.Add(filename, records);
            }
            catch (Exception error) { return FailRecord("Unable to load " + filename + ": " + error.Message); }
#endif
        }
        if (!records.TryGetValue(entry.Id, out var result)) return FailRecord("Monster not found: " + entry.Id + " in " + filename + ".");
        return (JObject)result.DeepClone();
    }

    public CharacterData LoadMonsterAsCharacter(BestiaryIndexEntry entry)
    {
        LastError = null;
        if (entry == null) { FailRecord("Missing bestiary entry."); return null; }
        try
        {
            if (!characters.TryGetValue(entry.Id, out var original))
            {
                var record = LoadMonsterRecord(entry);
                if (record == null) return null;
                original = BestiaryToCharacterMapper.Map(record, entry);
                if (original == null) { FailRecord("Unable to map " + entry.Name + "."); return null; }
                // Prefer complete normalized text when it is available in the record.
                string casting = record["spellcastingText"]?.Value<string>();
                if (!string.IsNullOrWhiteSpace(casting))
                    original.spellcasting = new TraitEntry { name = "Spellcasting", description = casting };
                characters.Add(entry.Id, original);
            }
            // Also deep-copy single TraitEntry fields and newly added player fields.
            // Serialization preserves all fields and isolates mutable trait data.
            return JsonConvert.DeserializeObject<CharacterData>(JsonConvert.SerializeObject(original));
        }
        catch (Exception error) { FailRecord("Unable to create " + entry.Name + ": " + error.Message); return null; }
    }

    public void ClearCache() { segments.Clear(); characters.Clear(); LastError = null; }
    private JObject FailRecord(string message)
    {
        LastError = message;
        Debug.LogError("[BestiarySegmentLoader] " + message, this);
        return null;
    }
}
