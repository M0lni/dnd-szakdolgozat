using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DnD.CombatUI.Details;

public static class BattlePlayerDocument
{
    private static readonly string[] Abilities = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };
    private static readonly string[] Skills = { "Acrobatics", "Animal Handling", "Arcana", "Athletics", "Deception", "History", "Insight", "Intimidation", "Investigation", "Medicine", "Nature", "Perception", "Performance", "Persuasion", "Religion", "Sleight of Hand", "Stealth", "Survival" };
    // Same order and proficiency calculation as CharacterSheetUI.
    private static readonly int[] SkillAbilities = { 1, 4, 3, 0, 5, 3, 4, 5, 3, 4, 3, 4, 5, 5, 3, 1, 1, 4 };
    private static string Join(params string[] values) => string.Join(" • ", values.Where(v => !string.IsNullOrWhiteSpace(v)));
    private static bool Flag(bool[] flags, int index) => flags != null && index < flags.Length && flags[index];
    private static string Bonus(CharacterData data, int ability, bool proficient)
    {
        if (data.abilityScores == null || ability >= data.abilityScores.Length) return "Not supplied";
        int modifier = (int)Math.Floor((data.abilityScores[ability] - 10.0) / 2.0);
        return DetailDocuments.Signed(modifier + (proficient ? data.proficiencyBonus : 0)) + (proficient ? " • proficient" : "");
    }
    public static DetailDocument Build(CharacterData data, Func<string, int, bool> edit)
    {
        var doc = DetailDocuments.Character(data, edit);
        doc.Subtitle = Join("PLAYER CHARACTER", data.race, data.characterClass + " • Level " + data.level);
        doc.Source = "Save character shares changes and writes them to the owner's original saved file.";
        foreach (var metric in new[] { new DetailMetric("SPEED", data.speed.ToString(CultureInfo.InvariantCulture), "ft.", edit == null ? null : new Func<int, bool>(v => edit("speed", v))),
            new DetailMetric("PROFICIENCY", data.proficiencyBonus.ToString(CultureInfo.InvariantCulture), "", edit == null ? null : new Func<int, bool>(v => edit("proficiencyBonus", v))) }) doc.Vitals.Add(metric);
        var identity = doc.Section("Character"); identity.Add("Class & level", data.characterClass + " • " + data.level);
        identity.Add("Race", data.race); identity.Add("Background", data.background); identity.Add("Alignment", data.alignment);
        var saves = doc.Sections.First(s => s.Title == "Saving throws"); saves.Entries.Clear();
        for (int i = 0; i < 6; i++) saves.Add(Abilities[i], Bonus(data, i, Flag(data.savingThrowProficiencies, i)));
        var skills = doc.Sections.First(s => s.Title == "Skills"); skills.Entries.Clear();
        for (int i = 0; i < Skills.Length; i++) skills.Add(Skills[i] + " (" + Abilities[SkillAbilities[i]] + ")", Bonus(data, SkillAbilities[i], Flag(data.skillProficiencies, i)));
        if (data.characterTraits != null)
            foreach (var group in data.characterTraits.Where(t => t != null).GroupBy(t => t.GroupTitle))
            {
                var section = doc.Section("Features & traits • " + group.Key);
                foreach (var trait in group)
                    section.Add(trait.name, Join(trait.category, trait.level < 0 ? "" : "Level " + trait.level, trait.source) + "\n\n" + trait.description);
            }
        var equipment = doc.Section("Inventory");
        if (data.inventoryItems != null) foreach (var item in data.inventoryItems.Where(i => i != null))
            equipment.Add(item.name + " ×" + item.quantity, Join(item.type, item.rarity, item.source) + "\nDamage: " + item.damage + "\nRange: " + item.range);
        if (data.inventorySchemaVersion < 1 && data.inventory != null) foreach (var item in data.inventory) equipment.Add("", item);
        doc.Section("Currency").Add("Coins", "GP " + data.goldPieces + " • SP " + data.silverPieces + " • CP " + data.copperPieces);
        var casting = doc.Section("Player spellcasting"); casting.Add("Spell attack bonus", DetailDocuments.Signed(data.spellAttackBonus));
        casting.Add("Spell save DC", data.spellSaveDC.ToString(CultureInfo.InvariantCulture));
        var slots = doc.Section("Spell slots");
        if (data.spellSlots != null) foreach (var slot in data.spellSlots.Where(s => s != null && s.total > 0).OrderBy(s => s.level))
        {
            int used = slot.used == null ? 0 : slot.used.Take(slot.total).Count(v => v);
            slots.Add("Level " + slot.level, (slot.total - used) + " available / " + slot.total + " total • " + used + " used");
        }
        if (data.characterSpells != null) foreach (var group in data.characterSpells.Where(s => s != null).OrderBy(s => s.level).ThenBy(s => s.name).GroupBy(s => s.level))
        {
            var section = doc.Section(group.Key == 0 ? "Cantrips" : "Spells • Level " + group.Key);
            foreach (var spell in group) section.Add(spell.name, Join(spell.school, spell.source, spell.prepared ? "Prepared" : "Not prepared", spell.ritual ? "Ritual" : "", spell.concentration ? "Concentration" : "") +
                "\nCasting: " + spell.castingTime + "\nRange: " + spell.range + "\nDuration: " + spell.duration);
        }
        return doc;
    }
}
