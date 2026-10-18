using System;
using System.Collections.Generic;
using System.Linq;
using DnD.Items;
using DnD.CombatUI.Details;
using Newtonsoft.Json.Linq;
namespace DnD.CombatUI.Reference
{
    public enum ItemReferenceGrouping { None, Type, Rarity, Source }
    public sealed class ItemReferenceItem
    {
        public ItemIndexEntry Entry;
        public string GroupKey, Caption;
        public int Count;
        public bool Collapsed;
        public bool IsHeader => Entry == null;
    }
    public static class BattleItemData
    {
        // Source identifiers from the 2014 catalogue; revised sources are excluded.
        private static readonly HashSet<string> AllowedSources = new HashSet<string>(StringComparer.Ordinal)
        { "AAG", "AI", "AZfyT", "AitFR-AVT", "AitFR-THP", "BAM", "BGDIA", "BGG", "BMT", "CM", "CRCotN", "CoA", "CoS", "DC", "DMG", "DSotDQ", "DitLCoT", "EET", "EGW", "ERLW", "FTD", "GGR", "GoS", "HAT-LMI", "HftT", "HotDQ", "IDRotF", "IMR", "JttRC", "KftGV", "LFL", "LLK", "LMoP", "LoX", "MCV2DC", "MM", "MOT", "MTF", "NRH-AT", "NRH-TLT", "OGA", "OotA", "PHB", "PSX", "PaBTSO", "PotA", "QftIS", "RMBRE", "RoT", "RoTOS", "SCAG", "SCC", "SDW", "SKT", "SatO", "TCE", "TTP", "TftYP", "ToA", "VEoR", "VGM", "VRGR", "WBtW", "WDH", "WDMM", "XGE" };
        public static bool Supports(ItemIndexEntry entry) => entry != null && AllowedSources.Contains(entry.Source ?? "");
        public static bool Matches(ItemIndexEntry entry, ItemRecord record) => entry != null && record != null && entry.Id == record.Id && entry.Name == record.Name && entry.Source == record.Source && entry.Rarity == record.Rarity;
        public static string Metadata(ItemIndexEntry entry) => entry.Source + "  |  " + ItemCatalogData.RarityLabel(entry.Rarity) + "  |  " + entry.Type;
        public static List<ItemReferenceItem> Rows(IReadOnlyList<ItemIndexEntry> entries, ItemReferenceGrouping grouping, ISet<string> collapsed)
        {
            var rows = new List<ItemReferenceItem>();
            if (grouping == ItemReferenceGrouping.None)
            { foreach (var entry in entries) rows.Add(new ItemReferenceItem { Entry = entry }); return rows; }
            var groups = entries.GroupBy(e => grouping == ItemReferenceGrouping.Type ? e.Type : grouping == ItemReferenceGrouping.Rarity ? e.Rarity : e.Source);
            var ordered = grouping == ItemReferenceGrouping.Rarity ? groups.OrderBy(g => ItemCatalogData.RarityRank(g.Key)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                : groups.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var group in ordered)
            {
                string key = grouping + ":" + group.Key;
                bool hidden = collapsed != null && collapsed.Contains(key);
                rows.Add(new ItemReferenceItem { GroupKey = key, Caption = grouping == ItemReferenceGrouping.Rarity ? ItemCatalogData.RarityLabel(group.Key) : group.Key, Count = group.Count(), Collapsed = hidden });
                if (!hidden) foreach (var entry in group) rows.Add(new ItemReferenceItem { Entry = entry });
            }
            return rows;
        }
        private static JToken Extra(ItemRecord record, string key) => record.ExtraData != null && record.ExtraData.TryGetValue(key, out var value) ? value : null;
        public static DetailDocument Document(ItemRecord record, ItemIndexEntry entry = null)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var doc = new DetailDocument { Name = record.Name,
                Subtitle = (entry?.Type ?? record.Type?.Name ?? "Item") + (entry != null && !string.IsNullOrEmpty(record.Type?.Name) && entry.Type != record.Type.Name ? "  •  " + record.Type.Name : "") + "  •  " + ItemCatalogData.RarityLabel(record.Rarity),
                Source = record.Source + (record.Page.HasValue ? "  •  Page " + record.Page.Value : "") + "  •  2014 rules reference" };
            var attunement = doc.Section("Attunement");
            if (record.Attunement != null)
            {
                attunement.Add("Requirement", record.Attunement.Required ? "Requires attunement" : record.Attunement.Optional ? "Optional attunement" : "No attunement required");
                attunement.Add("Restrictions", record.Attunement.RequirementText);
            }
            // The normalized header already contains the correct units, conditional armor formula,
            // property labels and stat wording. Split its labels rather than guessing from raw mechanics.
            string full = (record.Description ?? "").Replace("\r\n", "\n");
            int boundary = full.IndexOf("\n\n", StringComparison.Ordinal);
            string header = boundary < 0 ? full : full.Substring(0, boundary);
            bool normalized = header.StartsWith((record.Name ?? "") + "\nType:", StringComparison.Ordinal);
            if (normalized)
            {
                var stats = doc.Section("Equipment details");
                foreach (string line in header.Split('\n').Skip(1))
                {
                    if (line.StartsWith("Type:", StringComparison.Ordinal) || line.StartsWith("Rarity:", StringComparison.Ordinal) || line.StartsWith("Requires attunement", StringComparison.Ordinal) || line == "Optional attunement") continue;
                    int colon = line.IndexOf(':');
                    if (colon > 0) stats.Add(line.Substring(0, colon), line.Substring(colon + 1));
                    else stats.Add("", line);
                }
            }
            if (!normalized)
            {
                // Legacy/custom data keeps its complete description, including any extra stat lines.
                doc.Section("Full description").Add("", record.Description);
                return doc;
            }
            var rules = doc.Section("Item rules");
            var headings = new HashSet<string>(StringComparer.Ordinal) { "Additional rules", "Base item rules", "Item type rules" };
            foreach (string key in new[] { "properties", "masteries" })
                if (Extra(record, key) is JArray values)
                    foreach (var value in values.OfType<JObject>()) if (value["name"]?.Type == JTokenType.String) headings.Add(value["name"].Value<string>());
            foreach (string paragraph in (record.RulesText ?? "").Replace("\r\n", "\n").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int newline = paragraph.IndexOf('\n');
                if (newline > 0 && headings.Contains(paragraph.Substring(0, newline))) rules.Add(paragraph.Substring(0, newline), paragraph.Substring(newline + 1));
                else rules.Add("", paragraph);
            }
            doc.Section("Background").Add("", record.FluffText);
            if (Extra(record, "relatedItems") is JArray related)
            {
                var section = doc.Section("Referenced item rules");
                foreach (var item in related.OfType<JObject>()) section.Add((item["name"]?.Value<string>() ?? "Item") + " (" + (item["source"]?.Value<string>() ?? "") + ")", item["description"]?.Value<string>());
            }
            doc.Section("Unavailable references").Add("", DetailDocuments.Text(Extra(record, "missingContent")));
            return doc;
        }
    }
}
