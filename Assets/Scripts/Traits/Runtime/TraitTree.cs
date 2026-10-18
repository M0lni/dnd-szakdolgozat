using System;
using System.Collections.Generic;
using System.Linq;

namespace DnD.Traits
{
    public sealed class TraitTreeGroup
    {
        public string Id, Title, Kind;
        public TraitParent Parent;
        public List<TraitIndexEntry> Entries = new List<TraitIndexEntry>();
        public List<TraitTreeGroup> Children = new List<TraitTreeGroup>();
    }
    public sealed class TraitTreeRow
    {
        public TraitTreeGroup Group;
        public TraitIndexEntry Entry;
        public CharacterTraitData Owned;
        public int Depth;
        public bool Expanded;
    }
    public sealed class TraitFilter
    {
        public string Search = "", Source = "", Kind = "", ClassName = "", OptionCode = "";
        public int? MaximumLevel;
        public bool Active => !string.IsNullOrWhiteSpace(Search) || Source != "" || Kind != "" ||
            ClassName != "" || OptionCode != "" || MaximumLevel.HasValue;
        public bool Matches(TraitIndexEntry entry)
        {
            if (Source != "" && entry.Source != Source || Kind != "" && entry.Kind != Kind ||
                ClassName != "" && entry.ClassName != ClassName && !entry.ClassNames.Contains(ClassName) ||
                OptionCode != "" && !entry.FeatureTypes.Any(t => t.Code == OptionCode) ||
                MaximumLevel.HasValue && entry.Level.HasValue && entry.Level.Value > MaximumLevel.Value) return false;
            var words = Search.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string haystack = entry.SearchText;
            return words.All(word => haystack.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
    public static class TraitTree
    {
        private static IEnumerable<TraitIndexEntry> Order(IEnumerable<TraitIndexEntry> entries) =>
            entries.OrderBy(e => e.Level ?? 0).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Source);
        public static List<TraitTreeGroup> Build(IReadOnlyList<TraitParent> parents, IReadOnlyDictionary<string, TraitIndexEntry> entries)
        {
            var roots = new List<TraitTreeGroup>
            {
                new TraitTreeGroup { Id = "classes", Title = "Classes & subclasses", Kind = "class" },
                new TraitTreeGroup { Id = "races", Title = "Races, subraces & variants", Kind = "race" },
                new TraitTreeGroup { Id = "feats", Title = "Feats", Kind = "feat" },
                new TraitTreeGroup { Id = "options", Title = "Optional features & choices", Kind = "optionalfeature" }
            };
            var classGroups = new Dictionary<string, TraitTreeGroup>();
            foreach (var parent in parents.Where(p => p.Kind == "class").OrderBy(p => p.Name).ThenBy(p => p.Source))
            {
                var group = Profile(parent, entries);
                roots[0].Children.Add(group); classGroups[parent.Name + "|" + parent.Source] = group;
            }
            foreach (var parent in parents.Where(p => p.Kind == "subclass").OrderBy(p => p.Name).ThenBy(p => p.Source))
            {
                string key = parent.ClassName + "|" + parent.ClassSource;
                if (!classGroups.TryGetValue(key, out var group))
                {
                    group = new TraitTreeGroup { Id = "class_context_" + key,
                        Title = parent.ClassName + " [" + parent.ClassSource + "]", Kind = "class" };
                    roots[0].Children.Add(group); classGroups.Add(key, group);
                }
                group.Children.Add(Profile(parent, entries));
            }
            roots[0].Children = roots[0].Children.OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var parent in parents.Where(p => p.Kind == "race").OrderBy(p => p.Name).ThenBy(p => p.Source))
                roots[1].Children.Add(Profile(parent, entries));
            foreach (var source in entries.Values.Where(e => e.Kind == "feat").GroupBy(e => e.Source).OrderBy(g => g.Key))
                roots[2].Children.Add(new TraitTreeGroup { Id = "feats_" + source.Key, Title = "Feats [" + source.Key + "]",
                    Kind = "feat", Entries = Order(source).ToList() });
            var options = entries.Values.Where(e => e.Kind == "optionalfeature").ToList();
            foreach (var type in options.SelectMany(e => e.FeatureTypes).GroupBy(t => t.Code).Select(g => g.First()).OrderBy(t => t.Name))
                roots[3].Children.Add(new TraitTreeGroup { Id = "option_" + type.Code, Title = type.Name, Kind = "optionalfeature",
                    Entries = Order(options.Where(e => e.FeatureTypes.Any(t => t.Code == type.Code))).ToList() });
            var untyped = options.Where(e => e.FeatureTypes.Count == 0).ToList();
            if (untyped.Count > 0) roots[3].Children.Add(new TraitTreeGroup { Id = "option_other", Title = "Other optional features",
                Kind = "optionalfeature", Entries = Order(untyped).ToList() });
            return roots;
        }
        private static TraitTreeGroup Profile(TraitParent parent, IReadOnlyDictionary<string, TraitIndexEntry> entries)
        {
            var group = new TraitTreeGroup { Id = parent.Id, Title = parent.Name + " [" + parent.Source + "]", Kind = parent.Kind, Parent = parent };
            var all = parent.TraitIds.Select(id => entries[id]).ToList();
            group.Entries = Order(all.Where(e => !e.IsNested && (parent.Kind == "race" || !e.IsVariant))).ToList();
            var nested = all.Where(e => e.IsNested).ToList();
            var variants = all.Where(e => !e.IsNested && e.IsVariant && parent.Kind != "race").ToList();
            if (nested.Count > 0) group.Children.Add(new TraitTreeGroup { Id = parent.Id + "_nested", Kind = parent.Kind,
                Title = "Sub-features & choices · " + parent.Name, Entries = Order(nested).ToList() });
            if (variants.Count > 0) group.Children.Add(new TraitTreeGroup { Id = parent.Id + "_variants", Kind = parent.Kind,
                Title = "Optional / variant features · " + parent.Name, Entries = Order(variants).ToList() });
            return group;
        }
        public static List<TraitTreeRow> Flatten(IEnumerable<TraitTreeGroup> groups, HashSet<string> expanded, TraitFilter filter)
        {
            var result = new List<TraitTreeRow>();
            foreach (var group in groups) Append(group, 0, expanded, filter, result);
            return result;
        }
        private static bool HasMatches(TraitTreeGroup group, TraitFilter filter) =>
            (filter.OptionCode == "" || !group.Id.StartsWith("option_", StringComparison.Ordinal) || group.Id == "option_" + filter.OptionCode) &&
            (group.Entries.Any(filter.Matches) || group.Children.Any(child => HasMatches(child, filter)));
        private static void Append(TraitTreeGroup group, int depth, HashSet<string> expanded, TraitFilter filter, List<TraitTreeRow> rows)
        {
            if (filter.Active && !HasMatches(group, filter)) return;
            bool open = filter.Active || expanded.Contains(group.Id);
            rows.Add(new TraitTreeRow { Group = group, Depth = depth, Expanded = open });
            if (!open) return;
            foreach (var entry in group.Entries.Where(filter.Matches))
                rows.Add(new TraitTreeRow { Entry = entry, Depth = depth + 1 });
            foreach (var child in group.Children) Append(child, depth + 1, expanded, filter, rows);
        }
    }
}
