using DnD.CombatUI.Details;
using DnD.Multiplayer;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DetailsPanel : MonoBehaviour
{
    [Header("Panel")]
    public GameObject panelRoot;
    public Button closeButton;
    public ScrollRect scrollRect;
    public RectTransform content;

    [Header("Fix szöveges mezők")]
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI subtitleText;
    public TextMeshProUGUI strText;
    public TextMeshProUGUI dexText;
    public TextMeshProUGUI conText;
    public TextMeshProUGUI intText;
    public TextMeshProUGUI wisText;
    public TextMeshProUGUI chaText;
    public TextMeshProUGUI speedText;
    public TextMeshProUGUI proficiencyText;
    public TextMeshProUGUI passivePerceptionText;

    [Header("Szerkeszthető mezők")]
    public TMP_InputField maxHpInput;
    public TMP_InputField currentHpInput;
    public TMP_InputField acInput;

    [Header("Prefabok")]
    public GameObject sectionTitlePrefab;
    public GameObject traitItemPrefab;

    [Header("Structured details")]
    public StatBlockView structuredView;
    public BattlePlayerCharacters playerCharacters;
    public Button saveCharacterButton;
    public Button editCharacterButton;
    public DnD.Spells.SpellCatalog playerSpellCatalog;
    public DnD.Items.ItemCatalog playerItemCatalog;
    private CharacterSelectionManager selection;
    private bool wired, shown;
    private int revision;
    private bool refreshDerived;
    private bool sharedRefreshPending, combatEditPending;
    private CharacterData displayedValues;
    private readonly Dictionary<string, int> submittedValues = new Dictionary<string, int>();
    private CharacterData _currentCharacter;
    private bool _isEditing = false;
    private List<GameObject> _dynamicItems = new List<GameObject>();
    private RosterManager rosterManager;

    void Awake() => Wire();
    void Start() { Wire(); BindSelection(); if (!shown && panelRoot != null) panelRoot.SetActive(false); }
    void OnEnable() { Wire(); BindSelection(); }
    private void Wire()
    {
        if (wired) return; wired = true;
        closeButton?.onClick.AddListener(Hide);
        saveCharacterButton?.onClick.AddListener(SaveCharacter);
        editCharacterButton?.onClick.AddListener(EditCharacter);
        if (structuredView != null) return;
        maxHpInput?.onEndEdit.AddListener(OnMaxHpEndEdit);
        currentHpInput?.onEndEdit.AddListener(OnCurrentHpEndEdit);
        acInput?.onEndEdit.AddListener(OnAcEndEdit);
    }
    private void BindSelection()
    {
        if (rosterManager == null) rosterManager = FindFirstObjectByType<RosterManager>();
        if (selection == CharacterSelectionManager.Instance) return;
        if (selection != null) selection.OnSelectionChanged -= OnSelectionChanged;
        selection = CharacterSelectionManager.Instance;
        if (selection != null) selection.OnSelectionChanged += OnSelectionChanged;
    }
    void OnDisable()
    {
        Hide();
        if (selection != null) selection.OnSelectionChanged -= OnSelectionChanged;
        selection = null;
    }
    void OnDestroy()
    {
        closeButton?.onClick.RemoveListener(Hide);
        saveCharacterButton?.onClick.RemoveListener(SaveCharacter);
        editCharacterButton?.onClick.RemoveListener(EditCharacter);
        maxHpInput?.onEndEdit.RemoveListener(OnMaxHpEndEdit);
        currentHpInput?.onEndEdit.RemoveListener(OnCurrentHpEndEdit);
        acInput?.onEndEdit.RemoveListener(OnAcEndEdit);
    }

    // ============================================
    // KÖZPONTI KIJELÖLÉSRE REAGÁLÁS
    // ============================================

    void OnSelectionChanged(string characterId)
    {
        if (!shown || panelRoot == null || !panelRoot.activeSelf) return;
        if (string.IsNullOrEmpty(characterId)) { Hide(); return; }
        if (rosterManager == null) rosterManager = FindFirstObjectByType<RosterManager>();
        CharacterData data = rosterManager?.GetCharacterData(characterId);
        if (data == null) { Hide(); return; }
        if (data != _currentCharacter) Show(data);
    }

    // ============================================
    // PANEL MEGNYITÁS / BEZÁRÁS
    // ============================================

    public void Show(CharacterData character)
    {
        if (!BattlePlayerCharacters.CanViewCurrent(character)) { Hide(); return; }
        if (panelRoot == null || character == null) return;
        Wire(); BindSelection();
        structuredView?.CommitFocusedInputs();
        refreshDerived = false; sharedRefreshPending = false; feedback = null; submittedValues.Clear();
        revision++; _currentCharacter = character; shown = true;
        panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling();
        RefreshAll();
        if (IsPlayer(character) && structuredView != null) StartCoroutine(LoadPlayerDescriptions(character, revision));
        if (scrollRect != null) { scrollRect.StopMovement(); scrollRect.verticalNormalizedPosition = 1; }
    }
    public void Hide()
    {
        structuredView?.CommitFocusedInputs();
        StopAllCoroutines();
        refreshDerived = false; sharedRefreshPending = false; feedback = null; submittedValues.Clear();
        revision++; shown = false; _currentCharacter = null;
        structuredView?.Clear();
        ClearPrivateText();
        if (panelRoot != null) panelRoot.SetActive(false);
    }
    private void ClearPrivateText()
    {
        foreach (var text in new[] { nameText, subtitleText, strText, dexText, conText, intText, wisText, chaText,
            speedText, proficiencyText, passivePerceptionText })
            if (text != null) text.text = "";
        foreach (var input in new[] { maxHpInput, currentHpInput, acInput })
            if (input != null) input.SetTextWithoutNotify("");
        if (structuredView != null)
        {
            foreach (var text in new[] { structuredView.heading, structuredView.subtitle, structuredView.source, structuredView.statusText })
                if (text != null) text.text = "";
        }
        ClearDynamicItems();
        saveCharacterButton?.gameObject.SetActive(false);
        editCharacterButton?.gameObject.SetActive(false);
    }
    private bool EditStructured(CharacterData character, int version, string field, int value)
    {
        if (!shown || _currentCharacter != character || revision != version || !BattlePlayerCharacters.CanViewCurrent(character) || !BattlePlayerCharacters.CanEditCurrent(character)) return false;
        return SubmitCombatValue(character, field, value);
    }
    private BattlePlayerCharacters Players() => playerCharacters != null ? playerCharacters :
        (playerCharacters = FindFirstObjectByType<BattlePlayerCharacters>());
    private bool SubmitCombatValue(CharacterData character, string field, int value)
    {
        if (!BattlePlayerCharacters.CanViewCurrent(character) || !BattlePlayerCharacters.CanEditCurrent(character) || displayedValues == null) return false;
        // CommitFocusedInputs can invoke end-edit again for an unchanged field.
        if (submittedValues.TryGetValue(field, out int submitted) && submitted == value) return true;
        int expected;
        try { expected = BattleCombatValues.Read(displayedValues, field); }
        catch (System.Exception) { return false; }
        if (value == expected) return true;
        if (combatEditPending || Players() == null) return false;
        if (field == "speed" && value < 0) return false;
        submittedValues[field] = value;
        _ = SendCombatValue(character, field, value, expected);
        return true;
    }
    private async System.Threading.Tasks.Task SendCombatValue(CharacterData character, string field, int value, int expected)
    {
        combatEditPending = true;
        string message;
        try { message = await Players().ChangeCombatValueAsync(character, field, value, expected); }
        catch (System.Exception error) { message = error.Message; }
        finally { combatEditPending = false; }
        if (this == null || !shown || _currentCharacter != character) return;
        // Rebuild on the next LateUpdate, after the end-edit callback has completed.
        feedback = message; sharedRefreshPending = true;
    }
    private string feedback;
    private bool HasFocusedInput() => structuredView != null ? structuredView.HasFocusedInput :
        new[] { maxHpInput, currentHpInput, acInput }.Any(input => input != null && input.isFocused);
    private void LateUpdate()
    {
        if (shown && !BattlePlayerCharacters.CanViewCurrent(_currentCharacter)) { Hide(); return; }
        if (!shown) return;
        if (sharedRefreshPending)
        {
            if (combatEditPending || HasFocusedInput()) return;
            sharedRefreshPending = false; refreshDerived = false;
            revision++; submittedValues.Clear();
            float position = scrollRect == null ? 1 : scrollRect.verticalNormalizedPosition;
            StopAllCoroutines(); RefreshAll();
            if (scrollRect != null) scrollRect.verticalNormalizedPosition = position;
            if (IsPlayer(_currentCharacter) && structuredView != null) StartCoroutine(LoadPlayerDescriptions(_currentCharacter, revision));
            if (!string.IsNullOrEmpty(feedback) && structuredView?.statusText != null) structuredView.statusText.text = feedback;
            feedback = null;
            return;
        }
        if (!refreshDerived) return;
        refreshDerived = false; CommitEdits();
        float oldPosition = scrollRect == null ? 1 : scrollRect.verticalNormalizedPosition;
        revision++; RefreshAll();
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = oldPosition;
        if (IsPlayer(_currentCharacter) && structuredView != null) StartCoroutine(LoadPlayerDescriptions(_currentCharacter, revision));
    }

    private bool IsPlayer(CharacterData data) => rosterManager != null && rosterManager.GetRoster().Exists(e =>
        e != null && e.isPlayerCharacter && ReferenceEquals(e.characterData, data));
    public void RefreshSharedCharacter(CharacterData character)
    {
        if (!shown || _currentCharacter != character) return;
        if (!BattlePlayerCharacters.CanViewCurrent(character)) { Hide(); return; }
        // Preserve focused text and its displayed baseline until end-edit. The host
        // rejects a stale value rather than allowing a remote refresh to erase typing.
        sharedRefreshPending = true;
    }

    public void CommitEdits()
    {
        structuredView?.CommitFocusedInputs();
        if (structuredView == null) foreach (var input in new[] { maxHpInput, currentHpInput, acInput })
            if (input != null && input.isFocused) input.DeactivateInputField();
    }
    public async void EditCharacter()
    {
        if (!BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter)) return;
        CommitEdits();
        var character = _currentCharacter; var players = Players();
        if (players == null) return;
        try
        {
            await players.FlushCombatEditsAsync(character);
            if (this != null && shown && _currentCharacter == character) players.editor?.Open(character);
        }
        catch (System.Exception error)
        { if (this != null && shown && _currentCharacter == character && structuredView?.statusText != null) structuredView.statusText.text = error.Message; }
    }
    public async void SaveCharacter()
    {
        if (!BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter)) return;
        CommitEdits();
        if (refreshDerived) LateUpdate();
        if (!IsPlayer(_currentCharacter)) return;
        var players = playerCharacters != null ? playerCharacters : FindFirstObjectByType<BattlePlayerCharacters>();
        if (players == null) return;
        var selected = _currentCharacter;
        if (structuredView?.statusText != null) structuredView.statusText.text = "Saving character…";
        string message;
        try { message = await players.SaveAsync(selected); }
        catch (System.Exception error) { message = "Unable to save character: " + error.Message; }
        if (this != null && _currentCharacter == selected && structuredView?.statusText != null) structuredView.statusText.text = message;
    }
    private bool AcceptsPlayerRequest(CharacterData character, int version) => this != null && shown &&
        panelRoot != null && panelRoot.activeSelf && _currentCharacter == character && revision == version && BattlePlayerCharacters.CanViewCurrent(character);
    private IEnumerator LoadPlayerDescriptions(CharacterData character, int version)
    {
        // Add descriptions after the initial sheet without rebuilding its editable inputs.
        // Stale callbacks from a closed/switched sheet cannot change the new character's UI.
        if (playerSpellCatalog != null && character.characterSpells != null && character.characterSpells.Count > 0)
        {
            playerSpellCatalog.LoadIndex();
            while (playerSpellCatalog.IsLoading) { if (!AcceptsPlayerRequest(character, version)) yield break; yield return null; }
            var section = new DetailSection("Spell descriptions");
            foreach (var spell in character.characterSpells.Where(s => s != null).GroupBy(s => s.spellId).Select(g => g.First()))
            {
                if (!AcceptsPlayerRequest(character, version)) yield break;
                if (!playerSpellCatalog.TryGetEntry(spell.spellId, out var entry)) { section.Add(spell.name, "Description unavailable in the current spell catalogue."); continue; }
                bool done = false; string body = null;
                playerSpellCatalog.LoadSpell(entry, record => { body = record.Description; done = true; }, error => { body = "Description unavailable: " + error; done = true; });
                while (!done) { if (!AcceptsPlayerRequest(character, version)) yield break; yield return null; }
                section.Add(spell.name, body);
            }
            if (!AcceptsPlayerRequest(character, version)) yield break;
            structuredView.AppendSection(section);
        }
        if (playerItemCatalog != null && character.inventoryItems != null && character.inventoryItems.Count > 0)
        {
            playerItemCatalog.LoadIndex();
            while (playerItemCatalog.IsLoading) { if (!AcceptsPlayerRequest(character, version)) yield break; yield return null; }
            var section = new DetailSection("Item descriptions");
            foreach (var item in character.inventoryItems.Where(i => i != null).GroupBy(i => i.itemId).Select(g => g.First()))
            {
                if (!AcceptsPlayerRequest(character, version)) yield break;
                if (!playerItemCatalog.TryGetEntry(item.itemId, out var entry)) { section.Add(item.name, "Description unavailable in the current item catalogue."); continue; }
                bool done = false; string body = null;
                playerItemCatalog.LoadItem(entry, record => { body = record.Description; done = true; }, error => { body = "Description unavailable: " + error; done = true; });
                while (!done) { if (!AcceptsPlayerRequest(character, version)) yield break; yield return null; }
                section.Add(item.name, body);
            }
            if (!AcceptsPlayerRequest(character, version)) yield break;
            structuredView.AppendSection(section);
        }
        Canvas.ForceUpdateCanvases();
    }

    // ============================================
    // TARTALOM FRISSÍTÉSE
    // ============================================

    void RefreshAll()
    {
        if (_currentCharacter == null) return;
        if (!BattlePlayerCharacters.CanViewCurrent(_currentCharacter)) { Hide(); return; }
        displayedValues = BattleCharacterAuthority.Clone(_currentCharacter);
        bool player = IsPlayer(_currentCharacter);
        bool canEdit = BattlePlayerCharacters.CanEditCurrent(_currentCharacter);
        if (saveCharacterButton != null) saveCharacterButton.gameObject.SetActive(player && canEdit);
        if (editCharacterButton != null) editCharacterButton.gameObject.SetActive(player && canEdit);
        if (structuredView != null)
        {
            var character = _currentCharacter; int version = revision;
            System.Func<string, int, bool> edit = canEdit ? new System.Func<string, int, bool>((field, value) => EditStructured(character, version, field, value)) : null;
            var document = player ? BattlePlayerDocument.Build(character, edit) : DetailDocuments.Character(character, edit);
            if (!player) document.Subtitle = string.Join(" • ", new[] { "MONSTER / NPC", character.race, character.size, character.alignment,
                string.IsNullOrWhiteSpace(character.challengeRating) ? "" : "CR " + character.challengeRating }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!player && character.isMonster && !string.IsNullOrWhiteSpace(character.bestiaryId))
            {
                var index = FindFirstObjectByType<BestiaryIndex>();
                var loader = FindFirstObjectByType<BestiarySegmentLoader>();
                var entry = index?.GetById(character.bestiaryId);
                if (entry != null && loader != null) DetailDocuments.SupplementCharacter(document, loader.LoadMonsterRecord(entry));
            }
            if (structuredView.statusText != null) structuredView.statusText.text = !canEdit ?
                (player ? "Read only. The owner and DM can edit this character." : "Read only. The DM can edit this NPC.") :
                player ? "Combat values are shared on end-edit. Save character updates the owner's original file." : "Edit maximum HP, current HP and armor class for this combat.";
            structuredView.EditSuccessMessage = Players()?.IsNetworkSession == true ? "Combat value submitted." : "Combat value updated.";
            structuredView.Render(document); return;
        }
        if (maxHpInput != null) maxHpInput.interactable = canEdit;
        if (currentHpInput != null) currentHpInput.interactable = canEdit;
        if (acInput != null) acInput.interactable = canEdit;
        _isEditing = true;

        if (nameText != null) nameText.text = _currentCharacter.characterName;

        if (subtitleText != null)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(_currentCharacter.challengeRating)) parts.Add($"CR {_currentCharacter.challengeRating}");
            if (!string.IsNullOrEmpty(_currentCharacter.race)) parts.Add(_currentCharacter.race);
            if (!string.IsNullOrEmpty(_currentCharacter.size)) parts.Add(_currentCharacter.size);
            if (!string.IsNullOrEmpty(_currentCharacter.alignment)) parts.Add(_currentCharacter.alignment);
            subtitleText.text = string.Join(" | ", parts);
        }

        RefreshAbilityScore(strText, 0, "STR");
        RefreshAbilityScore(dexText, 1, "DEX");
        RefreshAbilityScore(conText, 2, "CON");
        RefreshAbilityScore(intText, 3, "INT");
        RefreshAbilityScore(wisText, 4, "WIS");
        RefreshAbilityScore(chaText, 5, "CHA");

        if (maxHpInput != null) maxHpInput.text = _currentCharacter.hp.ToString();
        if (currentHpInput != null) currentHpInput.text = _currentCharacter.currentHP.ToString();
        if (acInput != null) acInput.text = _currentCharacter.ac.ToString();

        _isEditing = false;

        if (speedText != null)
            speedText.text = !string.IsNullOrEmpty(_currentCharacter.speedText)
                ? _currentCharacter.speedText : $"{_currentCharacter.speed} ft.";
        if (proficiencyText != null)
            proficiencyText.text = $"+{_currentCharacter.proficiencyBonus}";
        if (passivePerceptionText != null)
            passivePerceptionText.text = _currentCharacter.passivePerception.ToString();

        ClearDynamicItems();

        SpawnTraitSection(_currentCharacter.senses);
        SpawnTraitSection(_currentCharacter.languages);
        SpawnTraitSection(_currentCharacter.damageResistances);
        SpawnTraitSection(_currentCharacter.damageImmunities);
        SpawnTraitSection(_currentCharacter.damageVulnerabilities);
        SpawnTraitSection(_currentCharacter.conditionImmunities);
        

        SpawnInlineTraitSection("Saving Throws", _currentCharacter.savingThrows);
        SpawnInlineTraitSection("Skills", _currentCharacter.skills);
        SpawnTraitListSection("Traits", _currentCharacter.traits);
        SpawnTraitSection(_currentCharacter.spellcasting);
        SpawnTraitListSection("Actions", _currentCharacter.actions);
        SpawnTraitListSection("Bonus Actions", _currentCharacter.bonusActions);
        SpawnTraitListSection("Reactions", _currentCharacter.reactions);
        SpawnTraitListSection("Legendary Actions", _currentCharacter.legendaryActions);
    }

    void RefreshAbilityScore(TextMeshProUGUI text, int index, string label)
    {
        if (text == null) return;
        int score = _currentCharacter.abilityScores != null && index < _currentCharacter.abilityScores.Length ? _currentCharacter.abilityScores[index] : 10;
        int mod = Mathf.FloorToInt((score - 10) / 2f);
        string modStr = mod >= 0 ? $"+{mod}" : mod.ToString();
        text.text = $"{label} {score} ({modStr})";
    }

    // ============================================
    // DINAMIKUS SZEKCIÓK
    // ============================================

    void ClearDynamicItems()
    {
        foreach (var item in _dynamicItems)
        {
            if (item != null) { item.SetActive(false); Destroy(item); }
        }
        _dynamicItems.Clear();
    }

    /// <summary>
    /// Csak akkor jelenít meg szekciót, ha
    /// a description tartalommal rendelkezik. Üres vagy whitespace-only
    /// description esetén a szekció teljesen kimarad.
    /// </summary>
    void SpawnTraitSection(TraitEntry entry)
    {
        if (entry == null) return;
        // A szekció csak nem üres leírás esetén jelenik meg.
        // Ha üres vagy csak whitespace, nem jelenítjük meg a szekciót.
        if (string.IsNullOrWhiteSpace(entry.description)) return;
        // A name is legyen érvényes
        if (string.IsNullOrWhiteSpace(entry.name)) return;

        GameObject titleObj = Instantiate(sectionTitlePrefab, content);
        var titleTmp = titleObj.GetComponentInChildren<TextMeshProUGUI>();
        if (titleTmp != null) titleTmp.text = $"<b>── {entry.name} ──</b>";
        _dynamicItems.Add(titleObj);

        GameObject itemObj = Instantiate(traitItemPrefab, content);
        var texts = itemObj.GetComponentsInChildren<TextMeshProUGUI>();
        if (texts.Length >= 2)
        {
            texts[0].text = "";
            texts[0].gameObject.SetActive(false);
            texts[1].text = entry.description;
        }
        else if (texts.Length == 1)
        {
            texts[0].text = entry.description;
        }
        _dynamicItems.Add(itemObj);
    }

    void SpawnTraitListSection(string title, List<TraitEntry> entries)
    {
        if (entries == null || entries.Count == 0) return;

        GameObject titleObj = Instantiate(sectionTitlePrefab, content);
        var titleTmp = titleObj.GetComponentInChildren<TextMeshProUGUI>();
        if (titleTmp != null) titleTmp.text = $"<b>── {title} ──</b>";
        _dynamicItems.Add(titleObj);

        foreach (var entry in entries)
        {
            GameObject itemObj = Instantiate(traitItemPrefab, content);
            var texts = itemObj.GetComponentsInChildren<TextMeshProUGUI>();
            if (texts.Length >= 2)
            {
                texts[0].text = $"<b>{entry.name}</b>";
                texts[1].text = entry.description;
            }
            else if (texts.Length == 1)
            {
                texts[0].text = $"<b>{entry.name}</b>\n{entry.description}";
            }
            _dynamicItems.Add(itemObj);
        }
    }

    // ============================================
    // SZERKESZTÉS
    // ============================================

    void OnMaxHpEndEdit(string value)
    {
        if (_isEditing || !BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter)) return;
        if (int.TryParse(value, out int newMax))
        {
            SubmitCombatValue(_currentCharacter, "hp", newMax);
        }
    }

    void OnCurrentHpEndEdit(string value)
    {
        if (_isEditing || !BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter)) return;
        if (int.TryParse(value, out int newCurrent))
        {
            SubmitCombatValue(_currentCharacter, "currentHP", newCurrent);
        }
    }

    void OnAcEndEdit(string value)
    {
        if (_isEditing || !BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter)) return;
        if (int.TryParse(value, out int newAc))
        {
            SubmitCombatValue(_currentCharacter, "ac", newAc);
        }
    }

    void NotifyQuickPanel()
    {
        var quickPanel = FindFirstObjectByType<QuickInfoPanel>();
        quickPanel?.ForceRefresh();
    }
    void SpawnInlineTraitSection(string title, List<TraitEntry> entries)
{
    if (entries == null || entries.Count == 0) return;
    
    // Cím
    GameObject titleObj = Instantiate(sectionTitlePrefab, content);
    var titleTmp = titleObj.GetComponentInChildren<TextMeshProUGUI>();
    if (titleTmp != null) titleTmp.text = $"<b>── {title} ──</b>";
    _dynamicItems.Add(titleObj);
    
    // Inline szöveg összeállítása
    var parts = new List<string>();
    foreach (var entry in entries)
    {
        // A névből kinyerjük a rövidítést (pl. "Saving Throw (Str)" → "STR")
        string shortName = ExtractShortName(entry.name);
        parts.Add($"{shortName} {entry.description}");
    }
    
    string inlineText = string.Join(", ", parts);
    
    // Egyetlen item prefab a teljes szöveggel
    GameObject itemObj = Instantiate(traitItemPrefab, content);
    var texts = itemObj.GetComponentsInChildren<TextMeshProUGUI>();
    if (texts.Length >= 2)
    {
        texts[0].text = "";
        texts[0].gameObject.SetActive(false);
        texts[1].text = inlineText;
    }
    else if (texts.Length == 1)
    {
        texts[0].text = inlineText;
    }
    _dynamicItems.Add(itemObj);
}

string ExtractShortName(string fullName)
{
    // "Saving Throw (Str)" → "STR"
    // "Skill (Arcana)" → "ARC"
    // Vagy teljes név: "Strength" → "STR"
    
    if (fullName.Contains("(Str)")) return "Strenght";
    if (fullName.Contains("(Dex)")) return "Dexterity";
    if (fullName.Contains("(Con)")) return "Constitution";
    if (fullName.Contains("(Int)")) return "Intelligence";
    if (fullName.Contains("(Wis)")) return "Wisdom";
    if (fullName.Contains("(Cha)")) return "Charisma";
    
    
    // Ha nincs egyezés, adjuk vissza az eredetit
    return fullName;
}
}
