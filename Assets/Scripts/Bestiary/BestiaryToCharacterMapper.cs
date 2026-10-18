using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

public static class BestiaryToCharacterMapper
{
    private static readonly Dictionary<string, string> SizeMap = new Dictionary<string, string>
    {
        ["T"] = "Tiny",
        ["S"] = "Small",
        ["M"] = "Medium",
        ["L"] = "Large",
        ["H"] = "Huge",
        ["G"] = "Gargantuan"
    };

    private static readonly Dictionary<string, string> AlignmentMap = new Dictionary<string, string>
    {
        ["L"] = "Lawful",
        ["C"] = "Chaotic",
        ["N"] = "Neutral",
        ["G"] = "Good",
        ["E"] = "Evil",
        ["U"] = "Unaligned"
    };

    public static CharacterData Map(JToken monster, BestiaryIndexEntry indexEntry)
    {
        if (monster == null)
        {
            Debug.LogError("[BestiaryToCharacterMapper] monster JToken null!");
            return null;
        }

        Debug.Log($"[BestiaryToCharacterMapper] Mapping: {indexEntry.Name} (ID: {indexEntry.Id})");

        CharacterData c = new CharacterData();

        // Alap azonosítás
        c.id = indexEntry.Id + "-" + Guid.NewGuid().ToString().Substring(0, 8);
        c.characterName = indexEntry.Name;
        c.bestiaryId = indexEntry.Id;
        c.isMonster = true;
        c.challengeRating = indexEntry.CrRaw ?? "";

        // ============================================
        // 5eTools strukturált adatok
        // ============================================

        // Fluff szöveg
        c.fluffText = monster["fluffText"]?.Value<string>() ?? "";

        // Kép path-ok
        c.tokenImagePath = monster["tokenImagePath"]?.Value<string>() ?? "";
        c.portraitImagePath = monster["portraitImagePath"]?.Value<string>() ?? "";

        // AC extra info (strukturált)
        var acToken = monster["ac"];
        if (acToken != null && acToken is JObject acObj)
        {
            c.ac = acObj["value"]?.Value<int?>() ?? 10;

            var fromArray = acObj["from"] as JArray;
            if (fromArray != null && fromArray.Count > 0)
            {
                var fromList = fromArray.Select(f => f.Value<string>()).Where(s => !string.IsNullOrEmpty(s)).ToList();
                c.acSource = string.Join(", ", fromList);
            }

            c.acCondition = acObj["condition"]?.Value<string>() ?? "";

            // Ha van condition, fűzzük hozzá az acSource-hoz
            if (!string.IsNullOrEmpty(c.acCondition))
            {
                if (!string.IsNullOrEmpty(c.acSource))
                    c.acSource += $" ({c.acCondition})";
                else
                    c.acSource = c.acCondition;
            }
        }
        else
        {
            // Fallback: régi formátum (csak szám)
            c.ac = monster["ac"]?.Value<int?>() ?? 10;
        }

        // HP (strukturált)
        var hpToken = monster["hp"];
        if (hpToken != null && hpToken is JObject hpObj)
        {
            c.hp = hpObj["average"]?.Value<int?>() ?? 1;
            c.currentHP = c.hp;
            c.hpFormula = hpObj["formula"]?.Value<string>() ?? "";
            c.hpSpecial = hpObj["special"]?.Value<string>() ?? "";

            // Ha van special, fűzzük hozzá a formula-hoz
            if (!string.IsNullOrEmpty(c.hpSpecial))
            {
                if (!string.IsNullOrEmpty(c.hpFormula))
                    c.hpFormula += $" ({c.hpSpecial})";
                else
                    c.hpFormula = c.hpSpecial;
            }
        }
        else
        {
            // Fallback: régi formátum
            var hp = monster["hp"];
            if (hp != null)
            {
                c.hp = hp["average"]?.Value<int?>() ?? 1;
                c.currentHP = c.hp;
                c.hpFormula = hp["formula"]?.Value<string>() ?? "";
            }
            else
            {
                c.hp = 1;
                c.currentHP = 1;
            }
        }

        // Speed (strukturált)
        var speedToken = monster["speed"];
        if (speedToken != null && speedToken is JObject speedObj)
        {
            c.speedText = speedObj["text"]?.Value<string>() ?? "";
            c.speed = speedObj["walk"]?.Value<int?>() ?? 30;
        }
        else
        {
            // Fallback: régi formátum
            c.speedText = ExtractSpeedText(speedToken);
            c.speed = ExtractWalkSpeed(speedToken);
        }

        // Ability scores (strukturált vagy régi)
        var abilityScoresToken = monster["abilityScores"];
        if (abilityScoresToken != null && abilityScoresToken is JObject abilityObj)
        {
            c.abilityScores = new int[6];
            c.abilityScores[0] = abilityObj["str"]?.Value<int?>() ?? 10;
            c.abilityScores[1] = abilityObj["dex"]?.Value<int?>() ?? 10;
            c.abilityScores[2] = abilityObj["con"]?.Value<int?>() ?? 10;
            c.abilityScores[3] = abilityObj["int"]?.Value<int?>() ?? 10;
            c.abilityScores[4] = abilityObj["wis"]?.Value<int?>() ?? 10;
            c.abilityScores[5] = abilityObj["cha"]?.Value<int?>() ?? 10;
        }
        else
        {
            // Fallback: régi formátum (közvetlen mezők)
            c.abilityScores = new int[6];
            c.abilityScores[0] = monster["str"]?.Value<int?>() ?? 10;
            c.abilityScores[1] = monster["dex"]?.Value<int?>() ?? 10;
            c.abilityScores[2] = monster["con"]?.Value<int?>() ?? 10;
            c.abilityScores[3] = monster["int"]?.Value<int?>() ?? 10;
            c.abilityScores[4] = monster["wis"]?.Value<int?>() ?? 10;
            c.abilityScores[5] = monster["cha"]?.Value<int?>() ?? 10;
        }

        // Proficiency bonus
        float? crNum = ParseCrNumeric(indexEntry.CrRaw);
        c.proficiencyBonus = CalculateProficiencyBonus(crNum);

        // Size
        var sizeToken = monster["size"];
        if (sizeToken is JArray sizeArray && sizeArray.Count > 0)
        {
            string sizeCode = sizeArray[0]?.Value<string>() ?? "M";
            c.size = SizeMap.ContainsKey(sizeCode) ? SizeMap[sizeCode] : sizeCode;
        }
        else if (sizeToken is JValue sizeValue)
        {
            string sizeCode = sizeValue.Value<string>() ?? "M";
            c.size = SizeMap.ContainsKey(sizeCode) ? SizeMap[sizeCode] : sizeCode;
        }
        else
        {
            c.size = "Medium";
        }

        // Alignment
        var alignToken = monster["alignment"];
        if (alignToken is JArray alignArray)
        {
            string alignPrefix = monster["alignmentPrefix"]?.Value<string>() ?? "";
            c.alignment = FormatAlignment(alignPrefix, alignArray);
        }
        else if (alignToken is JValue alignValue)
        {
            c.alignment = alignValue.Value<string>() ?? "Unaligned";
        }
        else
        {
            c.alignment = "Unaligned";
        }

        // Passive Perception
        c.passivePerception = monster["passive"]?.Value<int?>() ?? 10;

        // ============================================
        // SENSES (strukturált)
        // ============================================
        var sensesToken = monster["senses"];
        if (sensesToken != null && sensesToken is JObject sensesObj)
        {
            c.senses = CreateTraitEntry("Senses", FormatSenses(sensesObj));
        }
        else
        {
            // Fallback: régi formátum (string tömb)
            c.senses = CreateTraitEntry("Senses", FormatStringArray(sensesToken as JArray));
        }

        // ============================================
        // LANGUAGES (strukturált)
        // ============================================
        var languagesToken = monster["languages"];
        if (languagesToken != null && languagesToken is JObject languagesObj)
        {
            c.languages = CreateTraitEntry("Languages", FormatLanguages(languagesObj));
        }
        else
        {
            // Fallback: régi formátum (string tömb)
            c.languages = CreateTraitEntry("Languages", FormatStringArray(languagesToken as JArray));
        }

        // Damage/Condition modifiers
        c.damageResistances = CreateTraitEntry("Damage Resistances", FormatDamageModifierList(monster["resist"], "resist"));
        c.damageImmunities = CreateTraitEntry("Damage Immunities", FormatDamageModifierList(monster["immune"], "immune"));
        c.damageVulnerabilities = CreateTraitEntry("Damage Vulnerabilities", FormatDamageModifierList(monster["vulnerable"], "vulnerable"));
        c.conditionImmunities = CreateTraitEntry("Condition Immunities", FormatDamageModifierList(monster["conditionImmune"], "conditionImmune"));

        c.spellcasting = CreateTraitEntry("Spellcasting", ExtractSpellcastingText(monster["spellcasting"]));

        // List<TraitEntry> mezők
        c.traits = ExtractTraitList(monster["trait"]);
        c.actions = ExtractTraitList(monster["action"]);
        c.bonusActions = ExtractTraitList(monster["bonus"]);
        c.reactions = ExtractTraitList(monster["reaction"]);
        c.legendaryActions = ExtractTraitList(monster["legendary"]);
        c.skills = ExtractDictionaryAsTraits(monster["skill"] as JObject);
        c.savingThrows = ExtractDictionaryAsTraits(monster["save"] as JObject, "Saving Throw");

        // Osztály / faj
        c.characterClass = "Monster";
        c.race = indexEntry.Type ?? "Unknown";

        Debug.Log($"[BestiaryToCharacterMapper] Kész: {c.characterName}, " +
            $"HP={c.hp}, AC={c.ac}, Speed={c.speedText}, Size={c.size}, " +
            $"Traits={c.traits.Count}, Actions={c.actions.Count}, " +
            $"Skills={c.skills.Count}, Saves={c.savingThrows.Count}, " +
            $"Legendary={c.legendaryActions.Count}, " +
            $"Fluff={!string.IsNullOrEmpty(c.fluffText)}, " +
            $"Token={!string.IsNullOrEmpty(c.tokenImagePath)}, " +
            $"Portrait={!string.IsNullOrEmpty(c.portraitImagePath)}");

        return c;
    }

    // ============================================================
    // ÚJ FORMÁZÓ FÜGGVÉNYEK — strukturált mezőkhöz
    // ============================================================

    /// <summary>
    /// Senses strukturált objektumot formázott stringgé alakít.
    /// {"darkvision": 60, "blindsight": null, "custom": ["passive Perception 13"]}
    /// → "Darkvision 60 ft., passive Perception 13"
    /// </summary>
    private static string FormatSenses(JObject sensesObj)
    {
        if (sensesObj == null) return "";

        var parts = new List<string>();

        // Standard érzékek
        string[] senseTypes = { "darkvision", "blindsight", "truesight", "tremorsense" };
        foreach (var senseType in senseTypes)
        {
            var value = sensesObj[senseType];
            if (value != null && value.Type != JTokenType.Null)
            {
                int range = value.Value<int>();
                if (range > 0)
                {
                    // Nagybetűvel kezdődő: Darkvision, Blindsight, stb.
                    string displayName = char.ToUpper(senseType[0]) + senseType.Substring(1);
                    parts.Add($"{displayName} {range} ft.");
                }
            }
        }

        // Egyéb (custom) érzékek
        var customArray = sensesObj["custom"] as JArray;
        if (customArray != null)
        {
            foreach (var custom in customArray)
            {
                string customText = custom.Value<string>();
                if (!string.IsNullOrEmpty(customText))
                    parts.Add(customText);
            }
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Languages strukturált objektumot formázott stringgé alakít.
    /// {"known": ["Common", "Goblin"], "any": null, "cantSpeak": true}
    /// → "Common, Goblin; can't speak"
    /// </summary>
    private static string FormatLanguages(JObject languagesObj)
    {
        if (languagesObj == null) return "";

        var parts = new List<string>();

        // Ismert nyelvek
        var knownArray = languagesObj["known"] as JArray;
        if (knownArray != null && knownArray.Count > 0)
        {
            var knownList = knownArray.Select(k => k.Value<string>()).Where(s => !string.IsNullOrEmpty(s)).ToList();
            if (knownList.Count > 0)
                parts.Add(string.Join(", ", knownList));
        }

        // "Any" nyelvek (pl. "any 2 standard languages")
        var anyValue = languagesObj["any"];
        if (anyValue != null && anyValue.Type != JTokenType.Null)
        {
            int anyCount = anyValue.Value<int>();
            if (anyCount > 0)
            {
                string anyText = anyCount == 1 ? "any one language" : $"any {anyCount} languages";
                parts.Add(anyText);
            }
        }

        // Ha nem tud beszélni
        bool cantSpeak = languagesObj["cantSpeak"]?.Value<bool>() ?? false;

        string result = string.Join(", ", parts);

        if (cantSpeak)
        {
            if (!string.IsNullOrEmpty(result))
                result += "; can't speak";
            else
                result = "can't speak";
        }

        return result;
    }

    // ============================================================
    // MEGLÉVŐ SEGÉDFÜGGVÉNYEK (változatlanok)
    // ============================================================

    private static int ExtractAc(JToken ac)
    {
        if (ac == null) return 10;
        if (ac is JArray arr && arr.Count > 0)
        {
            var first = arr[0];
            if (first is JObject obj) return obj["ac"]?.Value<int?>() ?? 10;
            if (first is JValue val) return val.Value<int?>() ?? 10;
        }
        if (ac is JValue v) return v.Value<int?>() ?? 10;
        return 10;
    }

    private static string ExtractSpeedText(JToken speed)
    {
        if (speed == null) return "";
        if (!(speed is JObject obj)) return "";

        var parts = new List<string>();
        foreach (var prop in obj.Properties())
        {
            string key = prop.Name;
            var val = prop.Value;
            if (val.Type == JTokenType.Integer)
            {
                parts.Add($"{key} {val.Value<int>()} ft.");
            }
            else if (val.Type == JTokenType.Object)
            {
                int num = val["number"]?.Value<int?>() ?? 0;
                string cond = val["condition"]?.Value<string>() ?? "";
                parts.Add($"{key} {num} ft. {cond}".Trim());
            }
        }
        return string.Join(", ", parts);
    }

    private static int ExtractWalkSpeed(JToken speed)
    {
        if (speed == null) return 30;
        if (speed is JObject obj)
        {
            var walk = obj["walk"];
            if (walk != null)
            {
                if (walk.Type == JTokenType.Integer) return walk.Value<int>();
                if (walk.Type == JTokenType.Object) return walk["number"]?.Value<int?>() ?? 30;
            }
        }
        return 30;
    }

    private static float? ParseCrNumeric(string cr)
    {
        if (string.IsNullOrWhiteSpace(cr)) return null;
        switch (cr.Trim())
        {
            case "1/8": return 0.125f;
            case "1/4": return 0.25f;
            case "1/2": return 0.5f;
            default:
                if (float.TryParse(cr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var v))
                    return v;
                return null;
        }
    }

    private static int CalculateProficiencyBonus(float? cr)
    {
        if (!cr.HasValue) return 2;
        float v = cr.Value;
        if (v >= 29) return 9;
        if (v >= 25) return 8;
        if (v >= 21) return 7;
        if (v >= 17) return 6;
        if (v >= 13) return 5;
        if (v >= 9) return 4;
        if (v >= 5) return 3;
        return 2;
    }

    private static string FormatAlignment(string prefix, JArray alignArray)
    {
        if (alignArray == null || alignArray.Count == 0) return "Unaligned";
        var parts = new List<string>();
        foreach (var a in alignArray)
        {
            string code = a.Value<string>();
            if (AlignmentMap.ContainsKey(code))
                parts.Add(AlignmentMap[code]);
            else
                parts.Add(code);
        }
        string result = string.Join(" ", parts);
        if (!string.IsNullOrEmpty(prefix)) result = prefix + result;
        return result;
    }

    private static string FormatStringArray(JArray arr)
    {
        if (arr == null) return "";
        var items = arr.Select(a => a.Value<string>()).Where(s => !string.IsNullOrEmpty(s));
        return string.Join(", ", items);
    }

    /// <summary>
    /// Általánosított formázó függvény damage/condition modifier listákhoz
    /// (resist, immune, vulnerable, conditionImmune).
    /// </summary>
    private static string FormatDamageModifierList(JToken token, string primaryKey)
    {
        if (token == null) return "";
        if (!(token is JArray arr)) return "";

        var items = new List<string>();
        foreach (var item in arr)
        {
            if (item.Type == JTokenType.String)
            {
                items.Add(item.Value<string>());
            }
            else if (item.Type == JTokenType.Object)
            {
                var subArray = item[primaryKey] as JArray;
                var note = item["note"]?.Value<string>() ?? "";

                var parts = new List<string>();
                if (subArray != null)
                    parts.AddRange(subArray.Select(i => i.Value<string>()));

                string text = string.Join(", ", parts);
                if (!string.IsNullOrEmpty(note))
                    text += $" ({note})";

                if (!string.IsNullOrEmpty(text))
                    items.Add(text);
            }
        }
        return string.Join(", ", items);
    }

    private static TraitEntry CreateTraitEntry(string name, string description)
    {
        return new TraitEntry { name = name, description = description };
    }

    private static List<TraitEntry> ExtractTraitList(JToken traitArray)
    {
        var result = new List<TraitEntry>();
        if (!(traitArray is JArray arr)) return result;

        foreach (var t in arr)
        {
            string name = t["name"]?.Value<string>() ?? "";
            JToken entries = t["entries"];
            string desc = ParseEntriesToRichText(entries);
            result.Add(new TraitEntry { name = name, description = desc });
        }
        return result;
    }

    private static List<TraitEntry> ExtractDictionaryAsTraits(JObject dict, string prefix = "")
    {
        var result = new List<TraitEntry>();
        if (dict == null) return result;

        foreach (var prop in dict.Properties())
        {
            string key = prop.Name;
            string val = prop.Value?.Value<string>() ?? "";
            string displayName = char.ToUpper(key[0]) + key.Substring(1);
            if (!string.IsNullOrEmpty(prefix)) displayName = $"{prefix} ({displayName})";
            result.Add(new TraitEntry { name = displayName, description = val });
        }
        return result;
    }

    /// <summary>
    /// Két spellcasting formátumot kezel:
    /// 
    /// 1. Standard (pl. lich): "spells" objektum szintekkel és "slots"-sal
    ///    {"0": {"spells": [...]}, "1": {"slots": 4, "spells": [...]}}
    /// 
    /// 2. Innate (pl. abjurer): "will" (at-will) és "daily" (napi X-szer) listák
    ///    {"will": [...], "daily": {"2e": [...], "1e": [...]}}
    /// 
    /// Mindkét esetben megjeleníti a headerEntries-t, a spell listákat szintenként,
    /// és az innate casting esetén a használati gyakoriságot (At Will, 2/day, stb.).
    /// </summary>
    private static string ExtractSpellcastingText(JToken spellcastingToken)
    {
        if (spellcastingToken == null) return "";
        if (!(spellcastingToken is JArray arr)) return spellcastingToken.ToString();

        var allSections = new List<string>();

        foreach (var sc in arr)
        {
            var sectionParts = new List<string>();

            // Név (pl. "Spellcasting" vagy "Innate Spellcasting")
            string name = sc["name"]?.Value<string>() ?? "";
            if (!string.IsNullOrEmpty(name))
                sectionParts.Add($"<b>{name}</b>");

            // Header entries (leírás a spellcasting-ról)
            var headerEntries = sc["headerEntries"] as JArray;
            if (headerEntries != null && headerEntries.Count > 0)
            {
                string header = string.Join(" ", headerEntries.Select(e => e.Value<string>()));
                if (!string.IsNullOrEmpty(header))
                    sectionParts.Add(header);
            }

            // === STANDARD SPELLCASTING (spells objektum) ===
            var spells = sc["spells"] as JObject;
            if (spells != null)
            {
                var spellLevels = new List<string>();

                foreach (var level in spells.Properties())
                {
                    var levelData = level.Value as JObject;
                    if (levelData == null) continue;

                    var spellsList = levelData["spells"] as JArray;
                    if (spellsList == null || spellsList.Count == 0) continue;

                    int slots = levelData["slots"]?.Value<int?>() ?? 0;
                    string levelName = level.Name == "0" ? "Cantrips" : $"Level {level.Name}";
                    string spellNames = string.Join(", ", spellsList.Select(s => s.Value<string>()));

                    if (level.Name == "0")
                    {
                        // Cantrips — nincs slot
                        spellLevels.Add($"<b>{levelName}:</b> {spellNames}");
                    }
                    else
                    {
                        // Slot-okkal együtt
                        spellLevels.Add($"<b>{levelName} ({slots} slot{(slots != 1 ? "s" : "")}):</b> {spellNames}");
                    }
                }

                if (spellLevels.Count > 0)
                    sectionParts.Add(string.Join("\n", spellLevels));
            }

            // === INNATE SPELLCASTING (will + daily) ===
            var will = sc["will"] as JArray;
            var daily = sc["daily"] as JObject;

            if (will != null && will.Count > 0)
            {
                string willSpells = string.Join(", ", will.Select(s => s.Value<string>()));
                sectionParts.Add($"<b>At Will:</b> {willSpells}");
            }

            if (daily != null)
            {
                var dailyParts = new List<string>();

                foreach (var freq in daily.Properties())
                {
                    var freqSpells = freq.Value as JArray;
                    if (freqSpells == null || freqSpells.Count == 0) continue;

                    // A kulcs formátuma: "2e" = 2/day each, "1e" = 1/day each
                    string key = freq.Name;
                    int count = 0;

                    // Szám kinyerése a kulcsból (pl. "2e" → 2, "1e" → 1)
                    if (key.Length >= 1 && char.IsDigit(key[0]))
                    {
                        // Próbáljuk meg parsolni a számot
                        string numStr = "";
                        foreach (char c in key)
                        {
                            if (char.IsDigit(c)) numStr += c;
                            else break;
                        }
                        int.TryParse(numStr, out count);
                    }

                    string freqLabel;
                    if (count == 1)
                        freqLabel = "1/day";
                    else if (count > 1)
                        freqLabel = $"{count}/day";
                    else
                        freqLabel = key; // Ha nem tudtuk parsolni, használjuk az eredeti kulcsot

                    string spellNames = string.Join(", ", freqSpells.Select(s => s.Value<string>()));
                    dailyParts.Add($"<b>{freqLabel}:</b> {spellNames}");
                }

                if (dailyParts.Count > 0)
                    sectionParts.Add(string.Join("\n", dailyParts));
            }

            // Összefűzzük a szekciót
            if (sectionParts.Count > 0)
                allSections.Add(string.Join("\n\n", sectionParts));
        }

        return string.Join("\n\n", allSections);
    }

    private static string ParseEntriesToRichText(JToken entries)
    {
        if (entries == null) return "";
        if (!(entries is JArray arr)) return entries.ToString();

        var parts = new List<string>();
        foreach (var entry in arr)
        {
            string text = ParseSingleEntry(entry);
            if (!string.IsNullOrEmpty(text))
                parts.Add(text);
        }
        return string.Join("\n\n", parts);
    }

    private static string ParseSingleEntry(JToken entry)
    {
        if (entry.Type == JTokenType.String)
            return entry.Value<string>();

        if (entry.Type == JTokenType.Object)
        {
            string type = entry["type"]?.Value<string>() ?? "";

            switch (type)
            {
                case "list":
                    var items = entry["items"] as JArray;
                    if (items != null)
                    {
                        var listParts = new List<string>();
                        foreach (var item in items)
                        {
                            string itemText = ParseSingleEntry(item);
                            if (!string.IsNullOrEmpty(itemText))
                                listParts.Add($"• {itemText}");
                        }
                        return string.Join("\n", listParts);
                    }
                    return "";

                case "entries":
                    string subName = entry["name"]?.Value<string>() ?? "";
                    var subEntries = entry["entries"] as JArray;
                    string subText = subEntries != null ? ParseEntriesToRichText(subEntries) : "";
                    if (!string.IsNullOrEmpty(subName))
                        return $"<b>{subName}</b>\n{subText}";
                    return subText;

                case "quote":
                case "note":
                    string noteText = entry["entry"]?.Value<string>() ?? entry.ToString();
                    return $"<i>{noteText}</i>";

                case "table":
                    return "<i>[table]</i>";

                default:
                    var defaultEntries = entry["entries"] as JArray;
                    if (defaultEntries != null)
                        return ParseEntriesToRichText(defaultEntries);
                    return entry.ToString();
            }
        }

        return entry.ToString();
    }
}