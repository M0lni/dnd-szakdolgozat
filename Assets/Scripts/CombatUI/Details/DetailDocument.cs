using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DnD.CombatUI.Details
{
    public sealed class DetailMetric
    {
        public string Label, Value, Hint;
        public Func<int, bool> Edit;
        public DetailMetric(string label, string value, string hint = "", Func<int, bool> edit = null)
        { Label = label; Value = value; Hint = hint; Edit = edit; }
    }
    public sealed class DetailEntry
    {
        public string Title, Body;
        public DetailEntry(string title, string body) { Title = title; Body = body; }
    }
    public sealed class DetailSection
    {
        public string Title;
        public readonly List<DetailEntry> Entries = new List<DetailEntry>();
        public DetailSection(string title) { Title = title; }
        public void Add(string title, string body)
        { if (!string.IsNullOrWhiteSpace(body)) Entries.Add(new DetailEntry(title ?? "", body.Trim())); }
    }
    public sealed class DetailDocument
    {
        public string Name, Subtitle, Source;
        public readonly List<DetailMetric> Vitals = new List<DetailMetric>();
        public readonly List<DetailMetric> Abilities = new List<DetailMetric>();
        public readonly List<DetailSection> Sections = new List<DetailSection>();
        public DetailSection Section(string title) { var section = new DetailSection(title); Sections.Add(section); return section; }
    }

    // Adapters use existing data only. In particular a missing bestiary stat stays missing.
    public static class DetailDocuments
    {
        private static readonly string[] AbilityKeys = { "str", "dex", "con", "int", "wis", "cha" };
        public static string Signed(int value) => value >= 0 ? "+" + value : value.ToString(CultureInfo.InvariantCulture);
        public static string Text(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return "";
            if (token is JArray array) return string.Join("\n", array.Select(Text).Where(x => !string.IsNullOrWhiteSpace(x)));
            if (token is JObject obj)
            {
                string body = Text(obj["entries"] ?? obj["entry"] ?? obj["items"]);
                return Join("\n", Text(obj["name"]), body);
            }
            return token.ToString();
        }
        private static string Join(string separator, params string[] parts) => string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        private static string Stat(JToken token) { var text = Text(token); return text.Length == 0 ? "—" : text; }
        private static string Bonus(JToken token) => int.TryParse(Text(token), out var number) ? Signed(number) : Stat(token);
        private static void Scores(DetailDocument doc, Func<int, int?> score)
        {
            for (int i = 0; i < 6; i++)
            {
                int? value = score(i);
                doc.Abilities.Add(new DetailMetric(AbilityKeys[i].ToUpperInvariant(), value?.ToString(CultureInfo.InvariantCulture) ?? "—",
                    value.HasValue ? Signed((int)Math.Floor((value.Value - 10) / 2.0)) + " modifier" : "Not supplied"));
            }
        }
        private static void Blocks(DetailDocument doc, JObject record, string key, string title, string headerKey = null)
        {
            var section = doc.Section(title);
            if (headerKey != null) section.Add("", Text(record[headerKey]));
            if (record[key] is JArray entries)
                foreach (var entry in entries)
                    if (entry is JObject obj) section.Add(Text(obj["name"]), Text(obj["entries"] ?? obj["entry"]));
                    else section.Add("", Text(entry));
        }
        public static DetailDocument Bestiary(JObject record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var doc = new DetailDocument {
                Name = Text(record["name"]),
                Subtitle = Join("  •  ", Text(record["sizeText"]), Text(record["typeText"] ?? record["type"]), Text(record["alignment"])),
                Source = Join("  •  ", Text(record["sourceCode"] ?? record["source"]), record["page"] == null ? "" : "Page " + Text(record["page"]))
            };
            doc.Vitals.Add(new DetailMetric("HIT POINTS", Stat(record["hp"]?["average"])));
            doc.Vitals.Add(new DetailMetric("ARMOR CLASS", Stat(record["ac"]?["value"])));
            doc.Vitals.Add(new DetailMetric("CHALLENGE", Stat(record["cr"])));
            Scores(doc, i => int.TryParse(Text(record["abilityScores"]?[AbilityKeys[i]]), out var value) ? value : (int?)null);
            var core = doc.Section("Combat & movement");
            core.Add("Armor", Text(record["acText"]));
            core.Add("Hit dice", Text(record["hp"]?["formula"]));
            core.Add("Special hit points", Text(record["hp"]?["special"]));
            core.Add("Speed", Text(record["speed"]?["text"]));
            core.Add("Proficiency bonus", Bonus(record["proficiencyBonus"]));
            core.Add("Proficiency note", Text(record["proficiencyNote"]));
            core.Add("Passive perception", string.IsNullOrWhiteSpace(Text(record["passiveText"])) ? Stat(record["passive"]) : Text(record["passiveText"]));
            if (record["crDetails"] is JObject cr)
            { core.Add("Challenge in lair", Text(cr["lair"])); core.Add("Challenge in coven", Text(cr["coven"])); }
            var awareness = doc.Section("Senses & languages");
            awareness.Add("Senses", Text(record["senses"]?["custom"]));
            awareness.Add("Languages", Text(record["languages"]?["known"]));
            if (record["languages"]?["any"]?.Type != JTokenType.Null) awareness.Add("Additional languages", Text(record["languages"]?["any"]));
            if (record["languages"]?["cantSpeak"]?.Value<bool>() == true) awareness.Add("Speech", "Cannot speak");
            var defenses = doc.Section("Defenses");
            defenses.Add("Damage resistances", Text(record["resist"]));
            defenses.Add("Damage immunities", Text(record["immune"]));
            defenses.Add("Damage vulnerabilities", Text(record["vulnerable"]));
            defenses.Add("Condition immunities", Text(record["conditionImmune"]));
            var checks = doc.Section("Saving throws & skills");
            foreach (string key in new[] { "save", "skill" })
                if (record[key] is JObject values)
                    foreach (var property in values.Properties()) checks.Add(property.Name.ToUpperInvariant(), Text(property.Value));
            SkillChoices(checks, record);
            Blocks(doc, record, "trait", "Traits");
            doc.Section("Spellcasting").Add("", Text(record["spellcastingText"]));
            Blocks(doc, record, "action", "Actions", "actionHeaderText");
            Blocks(doc, record, "bonus", "Bonus actions", "bonusHeaderText");
            Blocks(doc, record, "reaction", "Reactions", "reactionHeaderText");
            Blocks(doc, record, "legendary", "Legendary actions", "legendaryHeaderText");
            Blocks(doc, record, "mythic", "Mythic actions", "mythicHeaderText");
            Blocks(doc, record, "variant", "Variants");
            LegendaryUses(doc.Sections.First(section => section.Title == "Legendary actions"), record);
            Extras(doc, record);
            doc.Section("Background").Add("", Text(record["fluffText"]));
            doc.Section("Data notes").Add("Stats not supplied", Text(record["missingStats"]));
            return doc;
        }
        private static void SkillChoices(DetailSection section, JObject record)
        {
            if (!(record["skillOptions"] is JArray choices)) return;
            foreach (var choice in choices)
                if (choice["oneOf"] is JObject values)
                    section.Add("Choose one skill", string.Join(", ", values.Properties().Select(p => p.Name + " " + Text(p.Value))));
        }
        private static void LegendaryUses(DetailSection section, JObject record)
        {
            if (int.TryParse(Text(record["legendaryActions"]), out var count) && count > 0)
                section.Entries.Insert(0, new DetailEntry("Uses per round", count.ToString(CultureInfo.InvariantCulture)));
            section.Add("Uses in lair", Text(record["legendaryActionsLair"]));
        }
        public static void Extras(DetailDocument doc, JObject record)
        {
            if (record == null) return;
            doc.Section("Lair actions").Add("", Text(record["lairActionsText"]));
            doc.Section("Regional effects").Add("", Text(record["regionalEffectsText"]));
            doc.Section("Mythic encounter").Add("", Text(record["mythicEncounterText"]));
        }
        public static void SupplementCharacter(DetailDocument doc, JObject record)
        {
            if (record == null) return;
            foreach (var pair in new[] { ("Actions", "actionHeaderText"), ("Bonus actions", "bonusHeaderText"), ("Reactions", "reactionHeaderText"), ("Legendary actions", "legendaryHeaderText") })
            {
                string header = Text(record[pair.Item2]);
                if (!string.IsNullOrWhiteSpace(header)) doc.Sections.First(section => section.Title == pair.Item1).Entries.Insert(0, new DetailEntry("", header));
            }
            SkillChoices(doc.Sections.First(section => section.Title == "Skills"), record);
            LegendaryUses(doc.Sections.First(section => section.Title == "Legendary actions"), record);
            Blocks(doc, record, "mythic", "Mythic actions", "mythicHeaderText");
            Blocks(doc, record, "variant", "Variants");
            Extras(doc, record);
            doc.Source = Join("  •  ", Text(record["sourceCode"] ?? record["source"]), record["page"] == null ? "" : "Page " + Text(record["page"]), doc.Source);
        }
        public static DetailDocument Character(CharacterData data, Func<string, int, bool> edit)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var doc = new DetailDocument {
                Name = data.characterName,
                Subtitle = Join("  •  ", data.size, data.race, data.alignment, data.isMonster ? (string.IsNullOrEmpty(data.challengeRating) ? "" : "CR " + data.challengeRating) : "Level " + data.level + " " + data.characterClass),
                Source = "Combat changes apply to this roster entry."
            };
            foreach (var field in new[] { "currentHP", "hp", "ac" })
            {
                string captured = field;
                int value = field == "currentHP" ? data.currentHP : field == "hp" ? data.hp : data.ac;
                doc.Vitals.Add(new DetailMetric(field == "currentHP" ? "CURRENT HP" : field == "hp" ? "MAXIMUM HP" : "ARMOR CLASS", value.ToString(CultureInfo.InvariantCulture),
                    "", edit == null ? null : new Func<int, bool>(v => edit(captured, v))));
            }
            Scores(doc, i => data.abilityScores != null && i < data.abilityScores.Length ? data.abilityScores[i] : (int?)null);
            var core = doc.Section("Combat & movement");
            core.Add("Speed", string.IsNullOrWhiteSpace(data.speedText) ? data.speed + " ft." : data.speedText);
            core.Add("Proficiency bonus", Signed(data.proficiencyBonus)); core.Add("Passive perception", data.passivePerception.ToString());
            core.Add("Hit dice", data.hpFormula);
            core.Add("Armor", Join(", ", data.acSource, data.acCondition)); core.Add("Special hit points", data.hpSpecial);
            var awareness = doc.Section("Senses & languages"); Add(awareness, data.senses, "Senses"); Add(awareness, data.languages, "Languages");
            var defenses = doc.Section("Defenses");
            Add(defenses, data.damageResistances, "Damage resistances"); Add(defenses, data.damageImmunities, "Damage immunities");
            Add(defenses, data.damageVulnerabilities, "Damage vulnerabilities"); Add(defenses, data.conditionImmunities, "Condition immunities");
            List(doc, "Saving throws", data.savingThrows); List(doc, "Skills", data.skills); List(doc, "Traits", data.traits);
            Add(doc.Section("Spellcasting"), data.spellcasting, "");
            List(doc, "Actions", data.actions); List(doc, "Bonus actions", data.bonusActions); List(doc, "Reactions", data.reactions); List(doc, "Legendary actions", data.legendaryActions);
            var features = doc.Section("Features");
            if (data.features != null) foreach (string feature in data.features) features.Add("", feature);
            doc.Section("Background").Add("", data.fluffText);
            return doc;
        }
        private static void Add(DetailSection section, TraitEntry entry, string fallback)
        { if (entry != null) section.Add(string.IsNullOrWhiteSpace(entry.name) ? fallback : entry.name, entry.description); }
        private static void List(DetailDocument doc, string title, List<TraitEntry> entries)
        { var section = doc.Section(title); if (entries != null) foreach (var entry in entries) Add(section, entry, ""); }
    }
}
