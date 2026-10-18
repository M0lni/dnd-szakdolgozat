using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DnD.Traits
{
    public sealed class TraitFeatureType
    {
        public string Code;
        public string Name;
    }

    public sealed class TraitIndexEntry
    {
        public string Id, Name, Source, Kind, Category;
        public int? Level;
        public string ClassName, ClassSource, SubclassName, SubclassSource;
        public string RaceName, RaceSource, SubraceName, ParentId, ParentName;
        public string VariantName, PrerequisiteText;
        public bool IsVariant, IsNested;
        public string[] ClassNames;
        public List<TraitFeatureType> FeatureTypes;
        public string SearchText => string.Join(" ", new[] { Name, Source, Category, ClassName,
            SubclassName, RaceName, SubraceName, ParentName, VariantName, PrerequisiteText,
            string.Join(" ", ClassNames), string.Join(" ", FeatureTypes.Select(t => t.Name)) });
        public string Context => string.Join(" · ", new[] { ParentName, Source,
            Level.HasValue ? "Level " + Level.Value : "", IsNested ? "Sub-feature / choice" : "",
            IsVariant ? "Variant / optional" : "" }.Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    public sealed class TraitRecord
    {
        public TraitIndexEntry Index;
        public string Description;
    }

    public sealed class TraitProgression
    {
        public string TraitId;
        public int Level;
    }

    public sealed class TraitParent
    {
        public string Id, Kind, Name, Source, ClassName, ClassSource;
        public List<string> TraitIds;
        public List<TraitProgression> Progression;
    }

    public static class TraitData
    {
        private static string Text(JObject obj, string field) => (string)obj[field] ?? "";
        public static bool SafeSource(string source) => !string.IsNullOrEmpty(source) &&
            source.All(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'));
        private static JObject Root(string json, string array, string count)
        {
            var root = JObject.Parse(json);
            if ((int?)root["schemaVersion"] != 1 || !(root[array] is JArray items) || (int?)root[count] != items.Count)
                throw new FormatException("Unsupported or incomplete trait JSON: " + array);
            return root;
        }
        public static TraitIndexEntry ParseEntry(JObject obj)
        {
            var entry = new TraitIndexEntry
            {
                Id = Text(obj, "id"), Name = Text(obj, "name"), Source = Text(obj, "source"),
                Kind = Text(obj, "kind"), Category = Text(obj, "category"), Level = (int?)obj["level"],
                ClassName = Text(obj, "className"), ClassSource = Text(obj, "classSource"),
                SubclassName = Text(obj, "subclassName"), SubclassSource = Text(obj, "subclassSource"),
                RaceName = Text(obj, "raceName"), RaceSource = Text(obj, "raceSource"),
                SubraceName = Text(obj, "subraceName"), ParentId = Text(obj, "parentId"), ParentName = Text(obj, "parentName"),
                VariantName = Text(obj, "variantName"), PrerequisiteText = Text(obj, "prerequisiteText"),
                IsVariant = (bool?)obj["isVariant"] ?? false, IsNested = (bool?)obj["isNested"] ?? false,
                ClassNames = (obj["classNames"] as JArray)?.Values<string>().Where(s => s != null).ToArray() ?? new string[0],
                FeatureTypes = new List<TraitFeatureType>()
            };
            if (string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name) || !SafeSource(entry.Source) ||
                !new[] { "classFeature", "subclassFeature", "racialTrait", "feat", "optionalfeature" }.Contains(entry.Kind) ||
                (entry.Level.HasValue && entry.Level.Value < 0)) throw new FormatException("Invalid trait entry: " + entry.Id);
            if (obj["featureTypes"] is JArray types)
                foreach (var type in types.OfType<JObject>())
                    entry.FeatureTypes.Add(new TraitFeatureType { Code = Text(type, "code"), Name = Text(type, "name") });
            return entry;
        }
        public static List<TraitIndexEntry> ParseIndex(string json)
        {
            var root = Root(json, "traits", "traitCount");
            var result = ((JArray)root["traits"]).Select(t => ParseEntry((JObject)t)).ToList();
            if (result.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() != result.Count)
                throw new FormatException("Duplicate trait IDs in index.");
            return result;
        }
        public static List<TraitParent> ParseParents(string json, IReadOnlyDictionary<string, TraitIndexEntry> entries)
        {
            var root = Root(json, "parents", "parentCount");
            var result = new List<TraitParent>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var obj in ((JArray)root["parents"]).OfType<JObject>())
            {
                var meta = obj["metadata"] as JObject ?? new JObject();
                var parent = new TraitParent
                {
                    Id = Text(obj, "id"), Kind = Text(obj, "kind"), Name = Text(obj, "name"), Source = Text(obj, "source"),
                    ClassName = Text(meta, "className"), ClassSource = Text(meta, "classSource"),
                    TraitIds = (obj["traitIds"] as JArray)?.Values<string>().ToList() ?? new List<string>(),
                    Progression = new List<TraitProgression>()
                };
                if (!ids.Add(parent.Id) || string.IsNullOrWhiteSpace(parent.Id) || !SafeSource(parent.Source) ||
                    !new[] { "class", "subclass", "race" }.Contains(parent.Kind))
                    throw new FormatException("Invalid or duplicate profile: " + parent.Id);
                foreach (var id in parent.TraitIds)
                    // Some profiles intentionally reuse canonical definitions from another profile.
                    if (id == null || !entries.ContainsKey(id))
                        throw new FormatException("Profile references a missing trait: " + id);
                if (obj["progression"] is JArray progression)
                    foreach (var row in progression.OfType<JObject>())
                    {
                        string id = Text(row, "traitId"); int? level = (int?)row["level"];
                        if (!parent.TraitIds.Contains(id) || !level.HasValue || level.Value < 0)
                            throw new FormatException("Invalid profile progression: " + parent.Name);
                        parent.Progression.Add(new TraitProgression { TraitId = id, Level = level.Value });
                    }
                result.Add(parent);
            }
            var allParents = new HashSet<string>(result.Select(p => p.Id), StringComparer.Ordinal);
            foreach (var entry in entries.Values)
                if (!string.IsNullOrEmpty(entry.ParentId) && !allParents.Contains(entry.ParentId))
                    throw new FormatException("Missing profile for " + entry.Name);
            return result;
        }
        public static Dictionary<string, TraitRecord> ParseBook(string json, string source)
        {
            var root = Root(json, "traits", "traitCount");
            if (Text(root, "source") != source) throw new FormatException("Book source mismatch: " + source);
            var result = new Dictionary<string, TraitRecord>(StringComparer.Ordinal);
            foreach (var obj in ((JArray)root["traits"]).OfType<JObject>())
            {
                var entry = ParseEntry(obj);
                string description = Text(obj, "description");
                if (entry.Source != source || string.IsNullOrWhiteSpace(description))
                    throw new FormatException("Missing trait text or incorrect source: " + entry.Name);
                result.Add(entry.Id, new TraitRecord { Index = entry, Description = description });
            }
            return result;
        }
        public static bool Matches(TraitIndexEntry a, TraitIndexEntry b) => a.Id == b.Id && a.Name == b.Name &&
            a.Source == b.Source && a.Kind == b.Kind && a.ParentId == b.ParentId && a.Level == b.Level &&
            a.IsNested == b.IsNested && a.IsVariant == b.IsVariant;

        // Progression is authoritative: never recursively grant dependencyIds or all nested choices.
        public static List<TraitIndexEntry> BulkEntries(TraitParent parent,
            IReadOnlyDictionary<string, TraitIndexEntry> entries, int? untilLevel)
        {
            if (parent == null) return new List<TraitIndexEntry>();
            if (untilLevel.HasValue && (untilLevel.Value < 1 || untilLevel.Value > 20))
                throw new ArgumentOutOfRangeException(nameof(untilLevel));
            var selected = new List<TraitIndexEntry>();
            if (parent.Kind == "race")
            {
                foreach (string id in parent.TraitIds)
                {
                    var entry = entries[id];
                    if (!untilLevel.HasValue || !entry.Level.HasValue || entry.Level <= untilLevel)
                        selected.Add(entry);
                }
            }
            else
            {
                foreach (var step in parent.Progression)
                {
                    var entry = entries[step.TraitId];
                    if (!entry.IsNested && !entry.IsVariant && (!untilLevel.HasValue || step.Level <= untilLevel.Value))
                        selected.Add(entry);
                }
            }
            return selected.GroupBy(t => t.Id, StringComparer.Ordinal).Select(g => g.First())
                .OrderBy(t => t.Level ?? 0).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static bool TryLevel(string text, out int level) => int.TryParse(text, NumberStyles.None,
            CultureInfo.InvariantCulture, out level) && level >= 1 && level <= 20;
    }
}
