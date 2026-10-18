using System;
using System.Collections.Generic;
using System.Linq;
using DnD.Spells;
using DnD.CombatUI.Details;
using Newtonsoft.Json.Linq;

namespace DnD.CombatUI.Reference
{
    public enum SpellReferenceGrouping { None, Level, School, Source }
    public sealed class SpellReferenceItem
    {
        public SpellIndexEntry Entry;
        public string GroupKey, Caption;
        public int Count;
        public bool Collapsed;
        public bool IsHeader => Entry == null;
    }
    public static class BattleSpellData
    {
        // Sources in the user's agreed, 525-spell 2014 catalogue. Shared character data is untouched.
        private static readonly HashSet<string> AllowedSources = new HashSet<string>(StringComparer.Ordinal)
        { "AAG", "AI", "AitFR-AVT", "BMT", "EGW", "FTD", "GGR", "IDRotF", "LLK", "PHB", "SCC", "SatO", "TCE", "XGE" };
        public static bool Supports(SpellIndexEntry entry) => entry != null && AllowedSources.Contains(entry.Source ?? "");
        public static List<SpellReferenceItem> Rows(IReadOnlyList<SpellIndexEntry> entries, SpellReferenceGrouping grouping, ISet<string> collapsed)
        {
            var rows = new List<SpellReferenceItem>();
            if (grouping == SpellReferenceGrouping.None)
            { foreach (var entry in entries) rows.Add(new SpellReferenceItem { Entry = entry }); return rows; }
            var groups = entries.GroupBy(e => grouping == SpellReferenceGrouping.Level ? e.Level.ToString()
                : grouping == SpellReferenceGrouping.School ? e.School : e.Source);
            var ordered = grouping == SpellReferenceGrouping.Level ? groups.OrderBy(g => g.First().Level)
                : groups.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var group in ordered)
            {
                string key = grouping + ":" + group.Key;
                bool hidden = collapsed != null && collapsed.Contains(key);
                rows.Add(new SpellReferenceItem { GroupKey = key, Caption = grouping == SpellReferenceGrouping.Level ? SpellCatalogData.LevelLabel(group.First().Level) : group.Key,
                    Count = group.Count(), Collapsed = hidden });
                if (!hidden) foreach (var entry in group) rows.Add(new SpellReferenceItem { Entry = entry });
            }
            return rows;
        }
        private static string Extra(SpellRecord record, string name) => record.ExtraData != null && record.ExtraData.TryGetValue(name, out var value) ? DetailDocuments.Text(value) : "";
        public static DetailDocument Document(SpellRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var doc = new DetailDocument { Name = record.Name,
                Subtitle = (record.Level == 0 ? "Cantrip" : "Level " + record.Level) + "  •  " + record.School + (record.Ritual ? "  •  Ritual" : "") + (record.Concentration ? "  •  Concentration" : ""),
                Source = record.Source + (record.Page.HasValue ? "  •  Page " + record.Page.Value : "") + "  •  2014 rules reference" };
            var casting = doc.Section("Casting & range");
            casting.Add("Casting time", record.CastingTime?.Text); casting.Add("Range", record.Range?.Text);
            var requirements = doc.Section("Components & duration");
            requirements.Add("Components", record.Components?.Text); requirements.Add("Duration", record.Duration?.Text);
            requirements.Add("Ritual", record.Ritual ? "Yes" : "No"); requirements.Add("Concentration", record.Concentration ? "Required" : "Not required");
            string rules = Extra(record, "rulesText");
            doc.Section("Spell effect").Add("", string.IsNullOrWhiteSpace(rules) ? record.Description : rules);
            // Without rulesText the complete description remains the fallback, including higher levels and fluff.
            if (!string.IsNullOrWhiteSpace(rules))
            {
                doc.Section("At higher levels").Add("", Extra(record, "higherLevelText"));
                doc.Section("Background").Add("", Extra(record, "fluffText"));
            }
            var access = doc.Section("Classes & access");
            if (record.Classes != null) access.Add("Classes", string.Join(", ", record.Classes));
            if (record.ExtraData != null && record.ExtraData.TryGetValue("classAccess", out var classAccess) && classAccess is JArray accesses)
            {
                var extraLines = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in accesses.OfType<JObject>())
                {
                    string kind = entry["accessType"]?.Value<string>();
                    if (kind == "base") continue;
                    string className = entry["className"]?.Value<string>() ?? "Class";
                    string subclass = entry["subclassName"]?.Value<string>();
                    string source = entry["definedInSource"]?.Value<string>();
                    string level = entry["unlockClassLevel"]?.ToString();
                    string line = className + " — " + (string.IsNullOrWhiteSpace(subclass) ? "Optional spell list" : subclass)
                        + (string.IsNullOrWhiteSpace(source) ? "" : " (" + source + ")")
                        + (string.IsNullOrWhiteSpace(level) ? "" : ", available from class level " + level);
                    if (extraLines.Add(line)) access.Add("Additional access", line);
                }
            }
            if (record.Mechanics != null)
            {
                var mechanics = doc.Section("Rules summary");
                foreach (var pair in new[] { ("savingThrow", "Saving throw"), ("damageInflict", "Damage types"), ("conditionInflict", "Conditions") })
                    mechanics.Add(pair.Item2, DetailDocuments.Text(record.Mechanics[pair.Item1]));
            }
            return doc;
        }
    }
}
