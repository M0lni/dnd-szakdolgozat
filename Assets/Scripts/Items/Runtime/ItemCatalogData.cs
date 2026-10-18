using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace DnD.Items
{
    public enum ItemSortField { Name, Source, Rarity, Type }

    // Data-only logic, independent of the scene and the selected character.
    public static class ItemCatalogData
    {
        private static readonly Regex SourcePattern = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9_-]*\z");
        private static readonly Dictionary<string, int> RarityOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "none", 0 }, { "common", 1 }, { "uncommon", 2 }, { "rare", 3 },
            { "very rare", 4 }, { "legendary", 5 }, { "artifact", 6 },
            { "varies", 7 }, { "unknown (magic)", 8 }, { "unknown", 9 }
        };

        public static bool IsValidSource(string source)
        {
            return !string.IsNullOrEmpty(source) && SourcePattern.IsMatch(source);
        }

        private static void CheckSchema(string version)
        {
            if (string.IsNullOrEmpty(version) || version.Split('.')[0] != "1")
                throw new FormatException("Unsupported item data schema: " + version);
        }

        public static List<ItemIndexEntry> ParseIndex(string json)
        {
            var document = JsonConvert.DeserializeObject<ItemIndexDocument>(json);
            if (document == null || document.Items == null)
                throw new FormatException("The index is missing its items array.");
            CheckSchema(document.SchemaVersion);
            if (document.ItemCount != document.Items.Count)
                throw new FormatException("The index itemCount does not match the number of records.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in document.Items)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name) ||
                    !IsValidSource(entry.Source) || string.IsNullOrWhiteSpace(entry.Type) || string.IsNullOrWhiteSpace(entry.Rarity))
                    throw new FormatException("Incomplete or invalid item index entry.");
                if (!ids.Add(entry.Id))
                    throw new FormatException("Duplicate item ID: " + entry.Id);
            }
            return document.Items;
        }

        public static Dictionary<string, ItemRecord> ParseBook(string json, string source)
        {
            var document = JsonConvert.DeserializeObject<ItemBookDocument>(json);
            if (document == null || document.Items == null)
                throw new FormatException("The book data is missing its items array.");
            CheckSchema(document.SchemaVersion);
            if (!string.Equals(document.Source, source, StringComparison.Ordinal))
                throw new FormatException("The book data source differs from the requested source: " + source);
            var result = new Dictionary<string, ItemRecord>(StringComparer.Ordinal);
            foreach (var record in document.Items)
            {
                if (record == null || string.IsNullOrWhiteSpace(record.Id) || string.IsNullOrWhiteSpace(record.Name) ||
                    record.Source != source || string.IsNullOrWhiteSpace(record.Description))
                    throw new FormatException("Incomplete or invalid item record in book data: " + source);
                if (result.ContainsKey(record.Id))
                    throw new FormatException("Duplicate item ID in book data: " + record.Id);
                if (record.Images == null) record.Images = new List<ItemImageInfo>();
                result.Add(record.Id, record);
            }
            return result;
        }

        public static List<ItemIndexEntry> Query(IEnumerable<ItemIndexEntry> entries, string search,
            string source, string rarity, string type, ItemSortField sort, bool ascending)
        {
            // All words must match, but may match different basic fields.
            string[] words = (search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var result = entries.Where(entry =>
                MatchesFilter(entry.Source, source) && MatchesFilter(entry.Rarity, rarity) && MatchesFilter(entry.Type, type) &&
                words.All(word => Contains(entry.Name, word) || Contains(entry.Source, word) ||
                                  Contains(entry.Rarity, word) || Contains(entry.Type, word))).ToList();
            result.Sort((a, b) =>
            {
                int primary;
                switch (sort)
                {
                    case ItemSortField.Source: primary = CompareText(a.Source, b.Source); break;
                    case ItemSortField.Rarity:
                        primary = RarityRank(a.Rarity).CompareTo(RarityRank(b.Rarity));
                        if (primary == 0) primary = CompareText(a.Rarity, b.Rarity);
                        break;
                    case ItemSortField.Type: primary = CompareText(a.Type, b.Type); break;
                    default: primary = CompareText(a.Name, b.Name); break;
                }
                if (primary != 0) return ascending ? primary : -primary;
                int tie = CompareText(a.Name, b.Name);
                if (tie == 0) tie = CompareText(a.Source, b.Source);
                return tie != 0 ? tie : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
            });
            return result;
        }

        public static int RarityRank(string rarity)
        {
            return rarity != null && RarityOrder.TryGetValue(rarity, out int rank) ? rank : 10;
        }

        public static string RarityLabel(string rarity)
        {
            switch (rarity)
            {
                case "none": return "None";
                case "unknown": return "Unknown";
                case "unknown (magic)": return "Unknown (magic)";
                case "varies": return "Varies";
                default: return rarity ?? "Unknown";
            }
        }

        private static int CompareText(string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        private static bool MatchesFilter(string value, string filter) => string.IsNullOrEmpty(filter) ||
            string.Equals(value, filter, StringComparison.OrdinalIgnoreCase);
        private static bool Contains(string value, string word) => value != null && value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
