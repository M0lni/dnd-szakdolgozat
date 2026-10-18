using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DnD.Bestiary
{
    public enum BestiaryGrouping { None, Type, Challenge, Source }
    public enum BestiaryStatFilter { All, Provided, Missing }

    public sealed class BestiaryListItem
    {
        public BestiaryIndexEntry Entry;
        public string GroupKey;
        public string Caption;
        public int Count;
        public bool Collapsed;
        public bool IsHeader => Entry == null;
    }

    // No UI dependencies: filters, ordering and grouping can be checked independently.
    public static class BestiaryBrowserData
    {
        public static float? ParseCr(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            value = value.Trim();
            int slash = value.IndexOf('/');
            if (slash > 0 && float.TryParse(value.Substring(0, slash), NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                && float.TryParse(value.Substring(slash + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && b > 0)
                return a / b;
            return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                && !float.IsNaN(number) && !float.IsInfinity(number) ? number : (float?)null;
        }

        public static string Source(BestiaryIndexEntry entry) => !string.IsNullOrWhiteSpace(entry.SourceCode)
            ? entry.SourceCode : (entry.Source ?? "").ToUpperInvariant();
        public static string Type(BestiaryIndexEntry entry) => string.IsNullOrWhiteSpace(entry.Type) ? "Unknown type" : entry.Type.Trim();
        public static bool HasMissingStats(BestiaryIndexEntry entry) => entry.MissingStats != null && entry.MissingStats.Length > 0;
        public static string Metadata(BestiaryIndexEntry entry) => "CR " + (string.IsNullOrWhiteSpace(entry.CrRaw) ? "—" : entry.CrRaw)
            + "  |  " + Type(entry) + "  |  AC " + (entry.Ac.HasValue ? entry.Ac.Value.ToString(CultureInfo.InvariantCulture) : "—")
            + "  |  HP " + (entry.Hp.HasValue ? entry.Hp.Value.ToString(CultureInfo.InvariantCulture) : "special / —")
            + "  |  " + Source(entry) + (HasMissingStats(entry) ? "  |  Stats not supplied" : "");

        public static List<BestiaryIndexEntry> Query(IEnumerable<BestiaryIndexEntry> entries, string search,
            string source, string type, float? minCr, float? maxCr, BestiaryStatFilter stats,
            BestiaryIndex.SortField sort, bool ascending)
        {
            var words = (search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var result = new List<BestiaryIndexEntry>();
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                if (!string.IsNullOrEmpty(source) && !string.Equals(Source(entry), source, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(type) && !string.Equals(Type(entry), type, StringComparison.OrdinalIgnoreCase)) continue;
                var cr = entry.CrNumeric ?? ParseCr(entry.CrRaw);
                if (minCr.HasValue && (!cr.HasValue || cr.Value < minCr.Value)) continue;
                if (maxCr.HasValue && (!cr.HasValue || cr.Value > maxCr.Value)) continue;
                if (stats == BestiaryStatFilter.Missing && !HasMissingStats(entry)) continue;
                if (stats == BestiaryStatFilter.Provided && HasMissingStats(entry)) continue;
                string haystack = (entry.Name ?? "") + " " + Type(entry) + " " + Source(entry) + " CR " + (entry.CrRaw ?? "");
                if (words.Any(word => haystack.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                result.Add(entry);
            }
            result.Sort((a, b) => Compare(a, b, sort, ascending));
            return result;
        }

        public static int Compare(BestiaryIndexEntry a, BestiaryIndexEntry b, BestiaryIndex.SortField sort, bool ascending)
        {
            int value;
            switch (sort)
            {
                case BestiaryIndex.SortField.Cr: value = CompareOptional(a.CrNumeric ?? ParseCr(a.CrRaw), b.CrNumeric ?? ParseCr(b.CrRaw), ascending); break;
                case BestiaryIndex.SortField.Hp: value = CompareOptional(a.Hp.HasValue ? (float?)a.Hp.Value : null, b.Hp.HasValue ? (float?)b.Hp.Value : null, ascending); break;
                case BestiaryIndex.SortField.Ac: value = CompareOptional(a.Ac.HasValue ? (float?)a.Ac.Value : null, b.Ac.HasValue ? (float?)b.Ac.Value : null, ascending); break;
                case BestiaryIndex.SortField.Source: value = CompareText(Source(a), Source(b), ascending); break;
                case BestiaryIndex.SortField.Type: value = CompareText(Type(a), Type(b), ascending); break;
                default: value = CompareText(a.Name, b.Name, ascending); break;
            }
            if (value != 0) return value;
            value = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            if (value != 0) return value;
            value = StringComparer.OrdinalIgnoreCase.Compare(Source(a), Source(b));
            return value != 0 ? value : StringComparer.Ordinal.Compare(a.Id, b.Id);
        }
        private static int CompareText(string a, string b, bool ascending) => ascending
            ? StringComparer.OrdinalIgnoreCase.Compare(a, b) : StringComparer.OrdinalIgnoreCase.Compare(b, a);
        private static int CompareOptional(float? a, float? b, bool ascending)
        {
            if (!a.HasValue) return b.HasValue ? 1 : 0;
            if (!b.HasValue) return -1;
            return ascending ? a.Value.CompareTo(b.Value) : b.Value.CompareTo(a.Value);
        }

        public static string GroupKey(BestiaryIndexEntry entry, BestiaryGrouping grouping)
        {
            switch (grouping)
            {
                case BestiaryGrouping.Type: return "type:" + Type(entry).ToLowerInvariant();
                case BestiaryGrouping.Challenge: return "cr:" + ((entry.CrNumeric ?? ParseCr(entry.CrRaw))?.ToString("R", CultureInfo.InvariantCulture) ?? "unknown");
                case BestiaryGrouping.Source: return "source:" + Source(entry).ToLowerInvariant();
                default: return "";
            }
        }
        public static List<BestiaryListItem> BuildRows(IReadOnlyList<BestiaryIndexEntry> entries,
            BestiaryGrouping grouping, ISet<string> collapsed)
        {
            var rows = new List<BestiaryListItem>();
            if (grouping == BestiaryGrouping.None)
            {
                foreach (var entry in entries) rows.Add(new BestiaryListItem { Entry = entry });
                return rows;
            }
            var groups = entries.GroupBy(e => GroupKey(e, grouping)).ToList();
            groups.Sort((a, b) => grouping == BestiaryGrouping.Challenge
                ? CompareOptional(a.First().CrNumeric ?? ParseCr(a.First().CrRaw), b.First().CrNumeric ?? ParseCr(b.First().CrRaw), true)
                : StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key));
            foreach (var group in groups)
            {
                var first = group.First();
                string caption = grouping == BestiaryGrouping.Source ? Source(first)
                    : grouping == BestiaryGrouping.Challenge ? "CR " + (first.CrRaw ?? "Unknown")
                    : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Type(first));
                bool isCollapsed = collapsed != null && collapsed.Contains(group.Key);
                rows.Add(new BestiaryListItem { GroupKey = group.Key, Caption = caption, Count = group.Count(), Collapsed = isCollapsed });
                if (!isCollapsed) foreach (var entry in group) rows.Add(new BestiaryListItem { Entry = entry });
            }
            return rows;
        }
    }
}
