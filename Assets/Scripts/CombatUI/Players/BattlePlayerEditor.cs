using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class BattlePlayerEditor : MonoBehaviour
{
    public BattlePlayerCharacters players;
    public CharacterSheetUI sheet;
    public GameObject editorRoot;
    public Button saveButton, closeButton;
    public TMP_InputField currentHpInput;
    public TMP_Text statusText;
    public DetailsPanel details;
    private CharacterSelectionManager selection;
    private CharacterData live, draft;
    private string originalId;
    private int openedRevision;
    private bool networkSaving;
    private CanvasGroup savingGroup;
    private bool previousInteractable;
    private bool wired, returnToDetails, previousMapSuspend, previousShortcutsSuspend;
    public bool IsOpen => editorRoot != null && editorRoot.activeSelf;
    private void Awake() => PrepareEmbeddedUI();
    private void Start() => Wire();
    private void PrepareEmbeddedUI()
    {
        if (editorRoot == null) return;
        // The embedded creator shares BattleScene's existing EventSystem and input module.
        foreach (var events in editorRoot.GetComponentsInChildren<EventSystem>(true))
        {
            foreach (var input in events.GetComponents<BaseInputModule>()) input.enabled = false;
            events.enabled = false;
        }
        var characterCanvas = sheet != null ? sheet.GetComponentInParent<Canvas>(true) : null;
        if (characterCanvas == null) return;
        foreach (var spells in editorRoot.GetComponentsInChildren<DnD.Spells.CharacterSpellsUI>(true))
        {
            if (spells.editorRoot == null) continue;
            var modalCanvas = spells.editorRoot.GetComponentInParent<Canvas>(true);
            if (modalCanvas == null || modalCanvas == characterCanvas) continue;
            // Sibling order alone cannot raise a modal above an overriding sibling canvas.
            modalCanvas.overrideSorting = true;
            modalCanvas.sortingLayerID = characterCanvas.sortingLayerID;
            modalCanvas.sortingOrder = Mathf.Max(modalCanvas.sortingOrder, characterCanvas.sortingOrder + 1);
        }
    }
    private void Wire()
    {
        if (wired || sheet == null) return;
        wired = true; sheet.BattleSaveRequested = SaveDraft;
        saveButton?.onClick.AddListener(Save); closeButton?.onClick.AddListener(Close);
    }
    public void Open(CharacterData character)
    {
        Wire();
        if (players == null || !players.IsPlayer(character) || !players.CanEdit(character) || sheet == null || editorRoot == null) return;
        if (IsOpen) return;
        PrepareEmbeddedUI();
        if (selection != CharacterSelectionManager.Instance)
        {
            if (selection != null) selection.OnSelectionChanged -= Selected;
            selection = CharacterSelectionManager.Instance;
            if (selection != null) selection.OnSelectionChanged += Selected;
        }
        details?.CommitEdits();
        returnToDetails = details != null && details.panelRoot != null && details.panelRoot.activeSelf;
        details?.Hide();
        live = character; originalId = character.id; openedRevision = players.Revision(character);
        draft = JsonUtility.FromJson<CharacterData>(JsonUtility.ToJson(character));
        if (players.tokenManager != null)
        {
            previousMapSuspend = players.tokenManager.suspendMapInteractions;
            previousShortcutsSuspend = players.tokenManager.suspendSelectionShortcuts;
            players.tokenManager.suspendMapInteractions = players.tokenManager.suspendSelectionShortcuts = true;
        }
        players.tokenManager?.SetPendingRosterPlacement(null);
        players.tokenManager?.mapManager?.EnterSelectMode();
        editorRoot.SetActive(true);
        sheet.LoadCharacterIntoSheet(draft);
        currentHpInput.SetTextWithoutNotify(draft.currentHP.ToString(CultureInfo.InvariantCulture));
        Message("Edit the character. Apply inventory/spell/trait edits, then Save character. Close discards edits since the last save.");
    }
    private void Selected(string id)
    { if (IsOpen && id != originalId) { returnToDetails = false; Close(); } }
    public void Save()
    {
        if (!IsOpen || live == null) return;
        // End-edit calculations finish before the creator collects all base fields.
        foreach (var input in editorRoot.GetComponentsInChildren<TMP_InputField>(true))
            if (input.isFocused) input.DeactivateInputField();
        sheet.RequestBattleSave();
    }
    private bool SaveDraft(CharacterData edited, string portrait, string icon)
    {
        if (edited == null) { Message(portrait); return false; }
        if (networkSaving) { Message("A save is already in progress."); return false; }
        try
        {
            if (!IsOpen || edited != draft || !players.IsPlayer(live) || live.id != originalId || edited.id != originalId)
                throw new InvalidOperationException("The selected roster character changed. Reopen the editor.");
            if (!int.TryParse(currentHpInput.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp))
                throw new FormatException("Enter a whole number for current HP.");
            edited.currentHP = hp;
            if (players.IsNetworkSession)
            {
                _ = SaveSharedDraft(edited, portrait, icon);
                return false; // Keep image selections until the asynchronous owner save is confirmed.
            }
            players.Store.SaveCharacter(edited, portrait, icon);
            // Preserve the roster object identity and existing token/initiative references.
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(edited), live);
            players.RefreshViews(live);
            Message("Saved the complete character to the original file: " + live.characterName + ".");
            return true;
        }
        catch (Exception error) { Message("Unable to save character: " + error.Message); return false; }
    }
    private async System.Threading.Tasks.Task SaveSharedDraft(CharacterData edited, string portrait, string icon)
    {
        networkSaving = true;
        var selectedLive = live; var selectedDraft = draft;
        savingGroup = editorRoot.GetComponent<CanvasGroup>();
        if (savingGroup == null) savingGroup = editorRoot.AddComponent<CanvasGroup>();
        previousInteractable = savingGroup.interactable; savingGroup.interactable = false;
        Message("Sharing changes and saving the owner's original character…");
        try
        {
            string result = await players.SaveDraftAsync(selectedLive, edited, portrait, icon, openedRevision);
            if (this != null && IsOpen && live == selectedLive && draft == selectedDraft)
            {
                draft = DnD.Multiplayer.BattleCharacterAuthority.Clone(live);
                openedRevision = players.Revision(live);
                sheet.LoadCharacterIntoSheet(draft);
                currentHpInput.SetTextWithoutNotify(draft.currentHP.ToString(CultureInfo.InvariantCulture));
                Message(result);
            }
        }
        catch (Exception error)
        {
            if (this != null && IsOpen && live == selectedLive && draft == selectedDraft)
                Message("Unable to save character: " + error.Message);
        }
        finally
        {
            networkSaving = false;
            if (savingGroup != null) savingGroup.interactable = previousInteractable;
        }
    }
    public void Close()
    {
        bool wasOpen = IsOpen;
        editorRoot?.SetActive(false); // Existing module OnDisable cancels unfinished nested drafts.
        if (wasOpen && players != null && players.tokenManager != null)
        {
            players.tokenManager.suspendMapInteractions = previousMapSuspend;
            players.tokenManager.suspendSelectionShortcuts = previousShortcutsSuspend;
        }
        var character = live; bool showDetails = returnToDetails;
        live = draft = null; originalId = null; returnToDetails = false;
        if (showDetails && character != null) details?.Show(character);
    }
    private void Message(string value) { if (statusText != null) { statusText.richText = false; statusText.text = value; } }
    private void OnDisable()
    { if (IsOpen) { returnToDetails = false; Close(); } }
    private void OnDestroy()
    {
        if (IsOpen) { returnToDetails = false; Close(); }
        if (selection != null) selection.OnSelectionChanged -= Selected;
        if (sheet != null) sheet.BattleSaveRequested = null;
        saveButton?.onClick.RemoveListener(Save); closeButton?.onClick.RemoveListener(Close);
    }
}
