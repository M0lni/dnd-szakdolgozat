using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DnD.Spells
{
    [Serializable]
    public sealed class SpellIndexEntry
    {
        [JsonProperty("id", Required = Required.Always)] public string Id;
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("source", Required = Required.Always)] public string Source;
        [JsonProperty("level", Required = Required.Always)] public int Level;
        [JsonProperty("school", Required = Required.Always)] public string School;
        [JsonProperty("classes", Required = Required.Always)] public List<string> Classes;
        [JsonProperty("ritual", Required = Required.Always)] public bool Ritual;
        [JsonProperty("concentration", Required = Required.Always)] public bool Concentration;
    }

    public sealed class SpellIndexDocument
    {
        [JsonProperty("schemaVersion", Required = Required.Always)] public string SchemaVersion;
        [JsonProperty("spellCount", Required = Required.Always)] public int SpellCount;
        [JsonProperty("spells", Required = Required.Always)] public List<SpellIndexEntry> Spells;
    }

    public sealed class SpellBookDocument
    {
        [JsonProperty("schemaVersion", Required = Required.Always)] public string SchemaVersion;
        [JsonProperty("source", Required = Required.Always)] public string Source;
        [JsonProperty("spellCount", Required = Required.Always)] public int SpellCount;
        [JsonProperty("spells", Required = Required.Always)] public List<SpellRecord> Spells;
    }

    [Serializable]
    public sealed class SpellRecord
    {
        [JsonProperty("id", Required = Required.Always)] public string Id;
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("source", Required = Required.Always)] public string Source;
        [JsonProperty("page")] public int? Page;
        [JsonProperty("level", Required = Required.Always)] public int Level;
        [JsonProperty("school", Required = Required.Always)] public string School;
        [JsonProperty("classes", Required = Required.Always)] public List<string> Classes;
        [JsonProperty("ritual", Required = Required.Always)] public bool Ritual;
        [JsonProperty("concentration", Required = Required.Always)] public bool Concentration;
        [JsonProperty("castingTime", Required = Required.Always)] public SpellDisplayValue CastingTime;
        [JsonProperty("range", Required = Required.Always)] public SpellDisplayValue Range;
        [JsonProperty("duration", Required = Required.Always)] public SpellDisplayValue Duration;
        [JsonProperty("components", Required = Required.Always)] public SpellDisplayValue Components;
        [JsonProperty("description", Required = Required.Always)] public string Description;
        [JsonProperty("mechanics")] public JObject Mechanics;
        // Preserve tables, access conditions and related rules for future UI improvements.
        [JsonExtensionData] public IDictionary<string, JToken> ExtraData;
    }

    public sealed class SpellDisplayValue
    {
        [JsonProperty("text", Required = Required.Always)] public string Text;
        [JsonExtensionData] public IDictionary<string, JToken> ExtraData;
    }
}
