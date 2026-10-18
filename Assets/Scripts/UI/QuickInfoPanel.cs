using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DnD.Multiplayer;

public class QuickInfoPanel : MonoBehaviour
{
    [Header("UI references")]
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI infoText;
    public TextMeshProUGUI acText;
    public TMP_InputField currentHpInput;
    public TextMeshProUGUI maxHpText;
    public TextMeshProUGUI hpLabelText;
    public TMP_InputField damageInput;
    public Button applyDamageButton;
    public TextMeshProUGUI damageLabelText;
    public Button showFullButton;
    public GameObject contentContainer;

    [Header("Structured combat layout (optional)")]
    public TextMeshProUGUI speedText;
    public TextMeshProUGUI proficiencyText;
    public TextMeshProUGUI statusText;
    public Image hpFill;
    public GameObject emptyState;
    public DetailsPanel detailsPanel;

    public Button saveCharacterButton;
    public Button editCharacterButton;
    public BattlePlayerCharacters playerCharacters;
    private bool isPlayer;
    private CharacterData _currentCharacter;
    private CharacterSelectionManager selection;
    private RosterManager rosterManager;
    private bool rendering;
    private bool wired;
    private int displayedHp;
    private bool deferredHpRefresh, combatEditPending, damagePending;
    private TextMeshProUGUI emptyStateText;
    private string defaultEmptyStateText;

    private void Awake() => WireUi();
    private void OnEnable() { WireUi(); ForceRefresh(); }
    // The selection manager's Awake may run after this panel's OnEnable.
    private void Start() => ForceRefresh();
    private void OnDisable() => UnbindManagers();
    private void LateUpdate()
    {
        if (_currentCharacter != null && !BattlePlayerCharacters.CanViewCurrent(_currentCharacter)) { ForceRefresh(); return; }
        bool canEdit = BattlePlayerCharacters.CanEditCurrent(_currentCharacter) && !combatEditPending && !damagePending &&
            !(Players()?.CombatEditBusy(_currentCharacter) ?? false);
        // Keep a focused edit available until end-edit; buttons wait for acknowledgement.
        if (currentHpInput != null && !currentHpInput.isFocused) currentHpInput.interactable = canEdit;
        if (applyDamageButton != null) applyDamageButton.interactable = canEdit;
        if (damageInput != null) damageInput.interactable = canEdit;
        if (saveCharacterButton != null) saveCharacterButton.interactable = canEdit;
        if (editCharacterButton != null) editCharacterButton.interactable = canEdit;
        if (deferredHpRefresh && (currentHpInput == null || !currentHpInput.isFocused)) RefreshHpDisplay();
    }

    private void WireUi()
    {
        if (wired) return;
        wired = true;
        if (currentHpInput != null)
        {
            currentHpInput.onValueChanged.AddListener(OnCurrentHpChanged);
            currentHpInput.onEndEdit.AddListener(OnCurrentHpEndEdit);
        }
        if (applyDamageButton != null) applyDamageButton.onClick.AddListener(OnApplyDamageClicked);
        if (showFullButton != null) showFullButton.onClick.AddListener(OnShowFullClicked);
        saveCharacterButton?.onClick.AddListener(SaveCharacter);
        editCharacterButton?.onClick.AddListener(EditCharacter);
    }
    private void BindManagers()
    {
        var currentSelection = CharacterSelectionManager.Instance;
        if (selection != currentSelection)
        {
            if (selection != null) selection.OnSelectionChanged -= OnSelectionChanged;
            selection = currentSelection;
            if (selection != null) selection.OnSelectionChanged += OnSelectionChanged;
        }
        if (rosterManager == null)
        {
            rosterManager = FindFirstObjectByType<RosterManager>();
            if (rosterManager != null) rosterManager.OnRosterChanged += OnRosterChanged;
        }
    }
    private void UnbindManagers()
    {
        if (selection != null) selection.OnSelectionChanged -= OnSelectionChanged;
        if (rosterManager != null) rosterManager.OnRosterChanged -= OnRosterChanged;
        selection = null; rosterManager = null;
    }
    private void OnRosterChanged() => ForceRefresh();
    public void ForceRefresh()
    {
        if (!isActiveAndEnabled) return;
        WireUi(); BindManagers();
        OnSelectionChanged(selection == null ? null : selection.SelectedCharacterId);
    }
    private void OnSelectionChanged(string characterId)
    {
        // Combat edits use the roster's live instance; no saved character is loaded or written here.
        var selected = string.IsNullOrEmpty(characterId) || rosterManager == null ? null : rosterManager.GetCharacterData(characterId);
        var next = BattlePlayerCharacters.CanViewCurrent(selected) ? selected : null;
        bool changed = !ReferenceEquals(next, _currentCharacter);
        if (changed && currentHpInput != null && currentHpInput.isFocused) currentHpInput.DeactivateInputField();
        _currentCharacter = next;
        isPlayer = next != null && rosterManager.GetRoster().Exists(e => ReferenceEquals(e.characterData, next) && e.isPlayerCharacter);
        bool canEdit = BattlePlayerCharacters.CanEditCurrent(next);
        if (currentHpInput != null) currentHpInput.interactable = canEdit;
        if (damageInput != null) damageInput.interactable = canEdit;
        if (applyDamageButton != null) applyDamageButton.interactable = canEdit;
        if (showFullButton != null) showFullButton.gameObject.SetActive(next != null);
        if (saveCharacterButton != null) saveCharacterButton.gameObject.SetActive(isPlayer && canEdit);
        if (editCharacterButton != null) editCharacterButton.gameObject.SetActive(isPlayer && canEdit);
        rendering = true;
        try
        {
            if (changed && damageInput != null) damageInput.SetTextWithoutNotify("");
            ShowMessage("");
            if (contentContainer != null && contentContainer != gameObject) contentContainer.SetActive(next != null);
            if (emptyState != null) emptyState.SetActive(next == null);
            if (emptyStateText == null && emptyState != null)
            {
                emptyStateText = emptyState.GetComponentInChildren<TextMeshProUGUI>(true);
                if (emptyStateText != null) defaultEmptyStateText = emptyStateText.text;
            }
            if (emptyStateText != null) emptyStateText.text = selected != null && next == null ? "Character stats are private." : defaultEmptyStateText;
            if (next == null) { ClearText(); RefreshHealthBarHidden(); return; }
            RefreshPanel();
        }
        finally { rendering = false; }
    }
    private void RefreshPanel()
    {
        Set(nameText, _currentCharacter.characterName);
        var identity = new List<string> { isPlayer ? "PLAYER CHARACTER" : "MONSTER / NPC" };
        if (!isPlayer && !string.IsNullOrWhiteSpace(_currentCharacter.challengeRating)) identity.Add("CR " + _currentCharacter.challengeRating);
        if (!string.IsNullOrWhiteSpace(_currentCharacter.race)) identity.Add(_currentCharacter.race);
        if (isPlayer && !string.IsNullOrWhiteSpace(_currentCharacter.characterClass))
            identity.Add(_currentCharacter.characterClass + " · Level " + _currentCharacter.level);
        if (!isPlayer && !string.IsNullOrWhiteSpace(_currentCharacter.size)) identity.Add(_currentCharacter.size);
        string speed = string.IsNullOrWhiteSpace(_currentCharacter.speedText) ? _currentCharacter.speed + " ft." : _currentCharacter.speedText;
        string proficiency = Signed(_currentCharacter.proficiencyBonus);
        // Older scenes can continue using the original combined info label.
        if (speedText == null) identity.Add(speed);
        if (proficiencyText == null) identity.Add("Prof: " + proficiency);
        Set(infoText, string.Join(" · ", identity));
        Set(speedText, speed); Set(proficiencyText, proficiency);
        Set(acText, proficiencyText == null ? "AC: " + _currentCharacter.ac : _currentCharacter.ac.ToString(CultureInfo.InvariantCulture));
        RefreshHpDisplay();
        if (contentContainer != null && contentContainer.transform is RectTransform rect) LayoutRebuilder.MarkLayoutForRebuild(rect);
    }
    private void RefreshHpDisplay()
    {
        if (_currentCharacter == null) return;
        bool focused = currentHpInput != null && currentHpInput.isFocused;
        deferredHpRefresh = focused;
        if (!focused)
        {
            displayedHp = _currentCharacter.currentHP;
            if (currentHpInput != null) currentHpInput.SetTextWithoutNotify(displayedHp.ToString(CultureInfo.InvariantCulture));
        }
        Set(maxHpText, "/ " + _currentCharacter.hp.ToString(CultureInfo.InvariantCulture));
        RefreshHealthBar();
    }
    private void RefreshHealthBar()
    {
        if (hpFill == null || _currentCharacter == null) return;
        float ratio = _currentCharacter.hp <= 0 ? 0 : Mathf.Clamp((float)_currentCharacter.currentHP / _currentCharacter.hp, 0, 1);
        var rect = (RectTransform)hpFill.transform;
        rect.anchorMax = new Vector2(ratio, 1); rect.offsetMax = Vector2.zero;
        hpFill.color = ratio <= 0.25f ? new Color(0.72f, 0.28f, 0.23f, 1)
            : ratio <= 0.5f ? new Color(0.79f, 0.56f, 0.29f, 1) : new Color(0.30f, 0.65f, 0.38f, 1);
    }
    private void ClearText()
    {
        Set(nameText, ""); Set(infoText, ""); Set(acText, ""); Set(maxHpText, ""); Set(speedText, ""); Set(proficiencyText, "");
        if (currentHpInput != null) currentHpInput.SetTextWithoutNotify("");
        if (damageInput != null) damageInput.SetTextWithoutNotify("");
    }
    private void RefreshHealthBarHidden()
    {
        if (hpFill == null) return;
        var rect = (RectTransform)hpFill.transform;
        rect.anchorMax = new Vector2(0, 1); rect.offsetMax = Vector2.zero;
    }
    private static bool Integer(string value, out int result) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
    private static string Signed(int value) => value >= 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);
    private static void Set(TextMeshProUGUI text, string value) { if (text != null) { text.richText = false; text.text = value ?? ""; } }
    private void ShowMessage(string value) => Set(statusText, value);

    private BattlePlayerCharacters Players() => playerCharacters != null ? playerCharacters :
        (playerCharacters = FindFirstObjectByType<BattlePlayerCharacters>());
    private void OnCurrentHpChanged(string value)
    {
        // A partially typed number must not mutate the live object or reach the host.
    }
    private async void OnCurrentHpEndEdit(string value)
    {
        var character = _currentCharacter;
        if (rendering || !BattlePlayerCharacters.CanViewCurrent(character) || !BattlePlayerCharacters.CanEditCurrent(character)) return;
        if (!Integer(value, out int hp))
        { ShowMessage("Enter a whole number for current HP."); ResetHpInput(); return; }
        if (hp == displayedHp) { ResetHpInput(); return; }
        if (combatEditPending) { ShowMessage("Wait for the previous combat value update."); ResetHpInput(); return; }
        var players = Players();
        if (players == null) { ShowMessage("Combat value controls are unavailable."); ResetHpInput(); return; }
        combatEditPending = true;
        ShowMessage("Sharing current HP…");
        try
        {
            string message = await players.ChangeCombatValueAsync(character, "currentHP", hp, displayedHp);
            if (this != null && _currentCharacter == character) ShowMessage(message);
        }
        catch (Exception error) { if (this != null && _currentCharacter == character) ShowMessage(error.Message); }
        finally
        {
            combatEditPending = false;
            if (this != null && _currentCharacter == character) ResetHpInput();
        }
    }
    private void ResetHpInput()
    {
        if (_currentCharacter == null) return;
        displayedHp = _currentCharacter.currentHP; deferredHpRefresh = false;
        if (currentHpInput != null) currentHpInput.SetTextWithoutNotify(displayedHp.ToString(CultureInfo.InvariantCulture));
        RefreshHealthBar();
    }
    private async void OnApplyDamageClicked()
    {
        var character = _currentCharacter;
        if (damagePending || !BattlePlayerCharacters.CanViewCurrent(character) || !BattlePlayerCharacters.CanEditCurrent(character) || damageInput == null) return;
        string value = damageInput.text.Trim();
        if (value.Length == 0) return;
        if (!Integer(value, out int damage)) { ShowMessage("Enter a whole number for damage."); return; }
        var players = Players();
        if (players == null) { ShowMessage("Combat value controls are unavailable."); return; }
        damagePending = true;
        ShowMessage("Applying damage…");
        try
        {
            // Flush an HP edit committed by clicking this button before applying the delta.
            await players.FlushCombatEditsAsync(character);
            await players.ChangeCombatValueAsync(character, "currentHP", damage, 0, true);
            if (this != null && _currentCharacter == character)
            {
                if (damageInput.text.Trim() == value) damageInput.SetTextWithoutNotify("");
                ResetHpInput();
                ShowMessage(damage < 0 ? "Restored " + (-(long)damage) + " HP." : "Applied " + damage + " damage.");
            }
        }
        catch (Exception error) { if (this != null && _currentCharacter == character) ShowMessage(error.Message); }
        finally { damagePending = false; }
    }
    private void OnShowFullClicked()
    {
        if (!BattlePlayerCharacters.CanViewCurrent(_currentCharacter)) return;
        var details = detailsPanel != null ? detailsPanel : FindFirstObjectByType<DetailsPanel>();
        if (details != null) details.Show(_currentCharacter);
        else ShowMessage("The full character sheet is unavailable.");
    }
    public async void EditCharacter()
    {
        if (!BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter)) return;
        if (currentHpInput != null && currentHpInput.isFocused) currentHpInput.DeactivateInputField();
        var character = _currentCharacter; var players = Players();
        if (players == null) return;
        try
        {
            await players.FlushCombatEditsAsync(character);
            if (this != null && _currentCharacter == character) players.editor?.Open(character);
        }
        catch (Exception error) { if (this != null && _currentCharacter == character) ShowMessage(error.Message); }
    }
    public async void SaveCharacter()
    {
        if (!BattlePlayerCharacters.CanViewCurrent(_currentCharacter) || !BattlePlayerCharacters.CanEditCurrent(_currentCharacter) || !isPlayer) return;
        if (currentHpInput != null && currentHpInput.isFocused) currentHpInput.DeactivateInputField();
        detailsPanel?.CommitEdits();
        var players = playerCharacters != null ? playerCharacters : FindFirstObjectByType<BattlePlayerCharacters>();
        if (players == null) { ShowMessage("Player character saving is unavailable."); return; }
        var selected = _currentCharacter;
        ShowMessage("Saving character…");
        try
        {
            string message = await players.SaveAsync(selected);
            if (this != null && _currentCharacter == selected) ShowMessage(message);
        }
        catch (Exception error) { if (this != null && _currentCharacter == selected) ShowMessage("Unable to save character: " + error.Message); }
    }
    private void OnDestroy()
    {
        UnbindManagers();
        if (!wired) return;
        saveCharacterButton?.onClick.RemoveListener(SaveCharacter);
        editCharacterButton?.onClick.RemoveListener(EditCharacter);
        if (currentHpInput != null)
        {
            currentHpInput.onValueChanged.RemoveListener(OnCurrentHpChanged);
            currentHpInput.onEndEdit.RemoveListener(OnCurrentHpEndEdit);
        }
        if (applyDamageButton != null) applyDamageButton.onClick.RemoveListener(OnApplyDamageClicked);
        if (showFullButton != null) showFullButton.onClick.RemoveListener(OnShowFullClicked);
    }
}
