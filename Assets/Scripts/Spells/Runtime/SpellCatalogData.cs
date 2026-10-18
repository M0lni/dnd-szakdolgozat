using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DnD.Spells
{
    public enum SpellSortField { Name, Level, School, Source }
    public enum SpellFlagFilter { Any, Yes, No }

    public static class SpellCatalogData
    {
        private static readonly HashSet<string> Schools = new HashSet<string>(StringComparer.Ordinal)
            { "Abjuration", "Conjuration", "Divination", "Enchantment", "Evocation", "Illusion", "Necromancy", "Transmutation" };

        public static string LevelLabel(int level) => level == 0 ? "Cantrips" : "Level " + level;
        public static string EntryMetadata(SpellIndexEntry value) => value.Source + "  |  " +
            (value.Level == 0 ? "Cantrip" : "Level " + value.Level) + "  |  " + value.School +
            (value.Ritual ? "  |  Ritual" : "") + (value.Concentration ? "  |  Concentration" : "");

        private static void Schema(string version)
        {
            if (string.IsNullOrEmpty(version) || version.Split('.')[0] != "1")
                throw new FormatException("Unsupported spell data schema: " + version);
        }

        private static void CheckEntry(string id, string name, string source, int level, string school, List<string> classes)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) ||
                !DnD.Items.ItemCatalogData.IsValidSource(source) || level < 0 || level > 9 ||
                !Schools.Contains(school ?? "") || classes == null || classes.Any(string.IsNullOrWhiteSpace))
                throw new FormatException("Invalid or incomplete spell record: " + name);
            if (classes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != classes.Count)
                throw new FormatException("Duplicate class name in spell record: " + name);
        }

        public static List<SpellIndexEntry> ParseIndex(string json)
        {
            var data = JsonConvert.DeserializeObject<SpellIndexDocument>(json);
            if (data == null || data.Spells == null) throw new FormatException("Missing spells array in spell index.");
            Schema(data.SchemaVersion);
            if (data.SpellCount != data.Spells.Count) throw new FormatException("Index spellCount does not match the records.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in data.Spells)
            {
                if (entry == null) throw new FormatException("Null spell index entry.");
                CheckEntry(entry.Id, entry.Name, entry.Source, entry.Level, entry.School, entry.Classes);
                if (!ids.Add(entry.Id)) throw new FormatException("Duplicate spell ID: " + entry.Id);
            }
            return data.Spells;
        }

        public static Dictionary<string, SpellRecord> ParseBook(string json, string source)
        {
            var data = JsonConvert.DeserializeObject<SpellBookDocument>(json);
            if (data == null || data.Spells == null) throw new FormatException("Missing spells array in spell book.");
            Schema(data.SchemaVersion);
            if (data.Source != source || data.SpellCount != data.Spells.Count)
                throw new FormatException("Spell book source/count differs from the requested data: " + source);
            var records = new Dictionary<string, SpellRecord>(StringComparer.Ordinal);
            foreach (var record in data.Spells)
            {
                if (record == null) throw new FormatException("Null spell record.");
                CheckEntry(record.Id, record.Name, record.Source, record.Level, record.School, record.Classes);
                if (record.Source != source || string.IsNullOrWhiteSpace(record.Description) ||
                    string.IsNullOrWhiteSpace(record.CastingTime?.Text) || string.IsNullOrWhiteSpace(record.Range?.Text) ||
                    string.IsNullOrWhiteSpace(record.Duration?.Text) || string.IsNullOrWhiteSpace(record.Components?.Text))
                    throw new FormatException("Incomplete spell details: " + record.Name);
                if (records.ContainsKey(record.Id)) throw new FormatException("Duplicate spell ID in book: " + record.Id);
                records.Add(record.Id, record);
            }
            return records;
        }

        public static bool MatchesIndex(SpellRecord record, SpellIndexEntry entry) => record != null && entry != null &&
            record.Id == entry.Id && record.Name == entry.Name && record.Source == entry.Source &&
            record.Level == entry.Level && record.School == entry.School && record.Ritual == entry.Ritual &&
            record.Concentration == entry.Concentration && record.Classes != null && entry.Classes != null &&
            new HashSet<string>(record.Classes, StringComparer.OrdinalIgnoreCase).SetEquals(entry.Classes);

        public static List<SpellIndexEntry> Query(IEnumerable<SpellIndexEntry> entries, string search,
            string source, int level, string school, string className, SpellFlagFilter ritual,
            SpellFlagFilter concentration, SpellSortField sort, bool ascending)
        {
            string[] words = (search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var result = entries.Where(entry => TextFilter(entry.Source, source) &&
                (level < 0 || level == entry.Level) && TextFilter(entry.School, school) &&
                (string.IsNullOrEmpty(className) || entry.Classes.Any(value => TextFilter(value, className))) &&
                Flag(entry.Ritual, ritual) && Flag(entry.Concentration, concentration) &&
                words.All(word => Contains(entry.Name, word) || Contains(entry.Source, word) || Contains(entry.School, word) ||
                                  Contains(entry.Level == 0 ? "Cantrip" : "Level " + entry.Level, word) ||
                                  entry.Classes.Any(value => Contains(value, word)))).ToList();
            result.Sort((a, b) =>
            {
                int primary;
                switch (sort)
                {
                    case SpellSortField.Level: primary = a.Level.CompareTo(b.Level); break;
                    case SpellSortField.School: primary = Compare(a.School, b.School); break;
                    case SpellSortField.Source: primary = Compare(a.Source, b.Source); break;
                    default: primary = Compare(a.Name, b.Name); break;
                }
                if (primary != 0) return ascending ? primary : -primary;
                int tie = Compare(a.Name, b.Name);
                if (tie == 0) tie = Compare(a.Source, b.Source);
                return tie != 0 ? tie : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
            });
            return result;
        }

        private static bool Flag(bool value, SpellFlagFilter filter) => filter == SpellFlagFilter.Any || value == (filter == SpellFlagFilter.Yes);
        private static int Compare(string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        private static bool TextFilter(string value, string filter) => string.IsNullOrEmpty(filter) || Compare(value, filter) == 0;
        private static bool Contains(string value, string word) => value != null && value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
