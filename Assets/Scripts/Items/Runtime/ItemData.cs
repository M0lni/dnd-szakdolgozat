using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DnD.Items
{
    [Serializable]
    public sealed class ItemIndexEntry
    {
        [JsonProperty("id", Required = Required.Always)] public string Id;
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("source", Required = Required.Always)] public string Source;
        [JsonProperty("rarity", Required = Required.Always)] public string Rarity;
        [JsonProperty("type", Required = Required.Always)] public string Type;
    }

    public sealed class ItemIndexDocument
    {
        [JsonProperty("schemaVersion", Required = Required.Always)] public string SchemaVersion;
        [JsonProperty("itemCount", Required = Required.Always)] public int ItemCount;
        [JsonProperty("items", Required = Required.Always)] public List<ItemIndexEntry> Items;
    }

    public sealed class ItemBookDocument
    {
        [JsonProperty("schemaVersion", Required = Required.Always)] public string SchemaVersion;
        [JsonProperty("source", Required = Required.Always)] public string Source;
        [JsonProperty("items", Required = Required.Always)] public List<ItemRecord> Items;
    }

    [Serializable]
    public sealed class ItemRecord
    {
        [JsonProperty("id", Required = Required.Always)] public string Id;
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("source", Required = Required.Always)] public string Source;
        [JsonProperty("page")] public int? Page;
        [JsonProperty("rarity")] public string Rarity;
        [JsonProperty("type")] public ItemTypeInfo Type;
        [JsonProperty("recordKind")] public string RecordKind;
        [JsonProperty("description", Required = Required.Always)] public string Description;
        [JsonProperty("rulesText")] public string RulesText;
        [JsonProperty("fluffText")] public string FluffText;
        [JsonProperty("mechanics")] public JObject Mechanics;
        [JsonProperty("attunement")] public ItemAttunement Attunement;
        [JsonProperty("images")] public List<ItemImageInfo> Images = new List<ItemImageInfo>();
        [JsonProperty("textFullyResolved")] public bool TextFullyResolved;

        // Preserve additional converter fields for the later inventory implementation.
        [JsonExtensionData] public IDictionary<string, JToken> ExtraData;
    }

    [Serializable]
    public sealed class ItemTypeInfo
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("source")] public string Source;
        [JsonProperty("code")] public string Code;
        [JsonProperty("description")] public string Description;
    }

    [Serializable]
    public sealed class ItemAttunement
    {
        [JsonProperty("required")] public bool Required;
        [JsonProperty("optional")] public bool Optional;
        [JsonProperty("requirementText")] public string RequirementText;
    }

    [Serializable]
    public sealed class ItemImageInfo
    {
        [JsonProperty("path")] public string Path;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("title")] public string Title;
        [JsonProperty("credit")] public string Credit;
        [JsonProperty("width")] public int? Width;
        [JsonProperty("height")] public int? Height;
    }
}
