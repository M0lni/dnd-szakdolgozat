using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

// The catalogue migration changes reference metadata, never combat values or
// character-building choices. Disk writes remain explicit character saves.
public static class SrdCatalogCompatibility
{
    private static JObject manifest;
    private static Dictionary<string, JObject> items, spells, traits;
    private static HashSet<string> retiredTraits;
    private static bool attempted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        attempted = false;
        manifest = null;
        items = spells = traits = null;
        retiredTraits = null;
    }

    private static Dictionary<string, JObject> Records(string path, string array)
    {
        var root = JObject.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, path)));
        var result = new Dictionary<string, JObject>(StringComparer.Ordinal);
        foreach (var token in (JArray)root[array])
        {
            var record = (JObject)token;
            result.Add(record.Value<string>("id"), record);
        }
        return result;
    }

    private static bool Load()
    {
        if (attempted) return manifest != null;
        attempted = true;
        string path = Path.Combine(Application.streamingAssetsPath, "Data/catalog_compatibility.json");
        if (!File.Exists(path)) return false;
        try
        {
            var candidate = JObject.Parse(File.ReadAllText(path));
            if (candidate.Value<int>("schemaVersion") != 1 || candidate.Value<string>("catalogue") != "SRD51")
                throw new FormatException("Unsupported catalogue compatibility data.");
            items = Records("Data/Items/Jsons/SRD51/items.json", "items");
            spells = Records("Data/Spells/Jsons/SRD51/spells.json", "spells");
            traits = Records("Data/Traits/Jsons/SRD51/traits.json", "traits");
            retiredTraits = new HashSet<string>(((JArray)candidate["retiredTraitIds"]).Values<string>(), StringComparer.Ordinal);
            manifest = candidate;
            return true;
        }
        catch (Exception error)
        {
            manifest = null;
            Debug.LogWarning("[SRD Catalogue] Character references were not migrated: " + error.Message);
            return false;
        }
    }

    private static JObject Find(string kind, string id, Dictionary<string, JObject> records)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (records.TryGetValue(id, out var direct)) return direct;
        string mapped = (string)manifest["aliases"]?[kind]?[id];
        return mapped != null && records.TryGetValue(mapped, out var value) ? value : null;
    }

    public static void Apply(CharacterData character)
    {
        if (character == null || character.isMonster || character.catalogueSchemaVersion >= 1 || !Load()) return;
        if (character.inventoryItems != null)
            foreach (var row in character.inventoryItems)
            {
                if (row == null) continue;
                var record = Find("items", row.itemId, items);
                if (record == null) continue; // Unlisted items remain removable custom inventory rows.
                row.itemId = (string)record["id"];
                row.name = (string)record["name"];
                row.source = (string)record["source"];
                row.rarity = (string)record["rarity"];
                row.type = (string)record["type"]?["name"] ?? row.type;
                // Preserve quantity, entryId and the character's damage/range values.
            }
        if (character.characterSpells != null)
        {
            foreach (var row in character.characterSpells)
            {
                if (row == null) continue;
                var record = Find("spells", row.spellId, spells);
                if (record == null) continue;
                row.spellId = (string)record["id"];
                row.name = (string)record["name"];
                row.source = (string)record["source"];
                row.level = (int)record["level"];
                row.school = (string)record["school"];
                row.castingTime = (string)record["castingTime"]?["text"];
                row.range = (string)record["range"]?["text"];
                row.duration = (string)record["duration"]?["text"];
                row.ritual = (bool)record["ritual"];
                row.concentration = (bool)record["concentration"];
            }
            var seen = new Dictionary<string, DnD.Spells.CharacterSpellData>(StringComparer.Ordinal);
            character.characterSpells.RemoveAll(row =>
            {
                if (row == null || string.IsNullOrEmpty(row.spellId)) return false;
                if (!seen.TryGetValue(row.spellId, out var first)) { seen.Add(row.spellId, row); return false; }
                first.prepared |= row.prepared;
                return true;
            });
        }
        if (character.characterTraits != null)
        {
            foreach (var row in character.characterTraits)
            {
                if (row == null) continue;
                var record = Find("traits", row.traitId, traits);
                if (record != null)
                {
                    row.traitId = (string)record["id"];
                    row.name = (string)record["name"];
                    row.source = (string)record["source"];
                    row.kind = (string)record["kind"];
                    row.parentId = (string)record["parentId"] ?? "";
                    row.parentName = (string)record["parentName"] ?? "";
                    row.parentSource = row.source;
                    row.category = (string)record["category"];
                    row.level = (int?)record["level"] ?? -1;
                    row.description = (string)record["description"];
                    row.isLegacy = false;
                    var labels = new List<string>();
                    foreach (var type in (JArray)record["featureTypes"])
                        labels.Add((string)type["name"]);
                    row.optionCategory = string.Join(" / ", labels);
                }
                else if (row.traitId != null && retiredTraits.Contains(row.traitId))
                {
                    row.description = "This feature is not included in the installed SRD 5.1 catalogue. " +
                        "Its previous description has been removed. Review or remove this entry, or use your own permitted notes.";
                    row.source = "";
                    row.parentSource = "";
                    row.isLegacy = true;
                }
                // Free-form notes and unknown custom IDs are not rewritten.
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            character.characterTraits.RemoveAll(row => row != null && !row.isLegacy &&
                !string.IsNullOrEmpty(row.traitId) && !seen.Add(row.traitId));
        }
        character.catalogueSchemaVersion = 1;
    }

    // Back up the on-disk original before its first explicit save in the new format.
    // The backup sits outside Characters, so neither character picker can import it.
    public static void BackupBeforeSave(string filePath)
    {
        if (!File.Exists(filePath) || !Load()) return;
        var original = JObject.Parse(File.ReadAllText(filePath));
        if ((int?)original["catalogueSchemaVersion"] >= 1) return;
        var characterFolder = Directory.GetParent(filePath);
        var charactersFolder = characterFolder?.Parent;
        if (charactersFolder?.Parent == null || charactersFolder.Name != "Characters")
            throw new IOException("Cannot locate the character migration backup folder.");
        string folder = Path.Combine(charactersFolder.Parent.FullName, "CatalogMigrationBackups", "SRD51", characterFolder.Name);
        string backup = Path.Combine(folder, "data.json");
        if (File.Exists(backup)) return;
        Directory.CreateDirectory(folder);
        File.Copy(filePath, backup, false);
    }
}
