using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class CharacterData
{
    // Egyedi azonosító
    public string id = "";

    // Alap adatok
    public string characterName = "New Character";
    public string characterClass = "Fighter";
    public int level = 1;
    public string race = "Human";
    public string alignment = "Lawful Good";
    public string background = "Soldier";

    // Harcértékek
    public int hp = 10;
    public int currentHP = 10;
    public int ac = 10;
    public int speed = 30;
    public int proficiencyBonus = 2;

    // Version of the installed catalogue reference migration.
    public int catalogueSchemaVersion = 0;

    // Bestiary / szörny-specifikus
    public string bestiaryId = "";
    public bool isMonster = false;
    public string challengeRating = "";
    public string hpFormula = "";

    // Szöveges mezők (TraitEntry-ként)
    public string speedText = "";
    public string size = "";
    public int passivePerception = 10;

    // TraitEntry mezők (egyetlen elem, név + leírás)
    public TraitEntry senses = new TraitEntry();
    public TraitEntry languages = new TraitEntry();
    public TraitEntry damageResistances = new TraitEntry();
    public TraitEntry damageImmunities = new TraitEntry();
    public TraitEntry damageVulnerabilities = new TraitEntry();
    public TraitEntry conditionImmunities = new TraitEntry();
    public TraitEntry spellcasting = new TraitEntry();

    // List<TraitEntry> mezők (több elem, mindegyik név + leírás)
    public List<TraitEntry> traits = new List<TraitEntry>();
    public List<TraitEntry> actions = new List<TraitEntry>();
    public List<TraitEntry> bonusActions = new List<TraitEntry>();
    public List<TraitEntry> reactions = new List<TraitEntry>();
    public List<TraitEntry> legendaryActions = new List<TraitEntry>();
    public List<TraitEntry> skills = new List<TraitEntry>();
    public List<TraitEntry> savingThrows = new List<TraitEntry>();

    // Ability score-ok: 0=STR, 1=DEX, 2=CON, 3=INT, 4=WIS, 5=CHA
    public int[] abilityScores = new int[6] { 10, 10, 10, 10, 10, 10 };

    // Saving throw proficienciák (6 db checkbox)
    public bool[] savingThrowProficiencies = new bool[6];

    // Skill proficienciák (18 db checkbox)
    public bool[] skillProficiencies = new bool[18];

    // Szöveges listák
    public List<string> features = new List<string>();
    public List<string> inventory = new List<string>();

    // Structured inventory. The old string list is migrated once, without guessing item IDs.
    public int inventorySchemaVersion = 0;
    public List<DnD.Items.InventoryItemData> inventoryItems = new List<DnD.Items.InventoryItemData>();
    public int goldPieces = 0;
    public int silverPieces = 0;
    public int copperPieces = 0;

    // Player spell list and manually managed spellcasting values.
    public int spellsSchemaVersion = 0;
    public List<DnD.Spells.CharacterSpellData> characterSpells = new List<DnD.Spells.CharacterSpellData>();
    public List<DnD.Spells.SpellSlotData> spellSlots = new List<DnD.Spells.SpellSlotData>();
    public int spellAttackBonus = 0;
    public int spellSaveDC = 0;

    // Player traits. Legacy traits/features and monster fields remain available.
    public int traitsSchemaVersion = 0;
    public List<DnD.Traits.CharacterTraitData> characterTraits = new List<DnD.Traits.CharacterTraitData>();

    // Portré adatok (játékos karakterekhez)
    public string portraitFileName = "";
    public string portraitHash = "";
    public string iconFileName = "";
    public string iconHash = "";

    // ============================================
    // Strukturált bestiary-adatok
    // ============================================

    // Fluff szöveg (szörny leírása, rich text)
    public string fluffText = "";

    // Kép path-ok (StreamingAssets-beli relatív path-ok)
    public string tokenImagePath = "";
    public string portraitImagePath = "";

    // AC extra info
    public string acSource = "";      // pl. "natural armor, shield"
    public string acCondition = "";   // pl. "with shield" — ha van, összefűzve az acSource-sal

    // HP extra info
    public string hpSpecial = "";   // pl. "regains 20 hp at start of turn" — ha van, összefűzve a hpFormula-val

    // Segédfüggvény
    public int GetModifier(int abilityIndex)
    {
        int score = abilityScores[abilityIndex];
        return Mathf.FloorToInt((score - 10) / 2f);
    }
}
