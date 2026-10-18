using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class CharacterSpellsUI : MonoBehaviour
    {
        public CharacterSheetUI characterSheet;
        public SpellCatalog catalog;
        public SpellBrowser browser;
        public SpellDetailsPanel detailsPanel;
        public Button openButton;
        public Button closeButton;
        public Button cancelButton;
        public Button applyButton;
        public Button addSpellsButton;
        public GameObject editorRoot;
        public RectTransform groupsContent;
        public SpellLevelGroupUI groupPrefab;
        public TMP_InputField attackBonusInput;
        public TMP_InputField saveDCInput;
        public TMP_Text statusText;
        private CharacterData current;
        private SpellEditSession session;
        private readonly List<SpellLevelGroupUI> groups = new List<SpellLevelGroupUI>();
        private readonly HashSet<string> pendingAdds = new HashSet<string>();
        private int contextVersion;
        private bool ready;
        public bool IsEditing => session != null;

        private void Awake()
        {
            ready = catalog != null && browser != null && detailsPanel != null && editorRoot != null &&
                groupsContent != null && groupPrefab != null && attackBonusInput != null && saveDCInput != null && openButton != null;
            if (!ready) { Debug.LogError("[CharacterSpellsUI] Missing spell UI references.", this); enabled = false; return; }
            openButton.onClick.AddListener(OpenEdit);
            if (closeButton != null) closeButton.onClick.AddListener(CancelEdit);
            if (cancelButton != null) cancelButton.onClick.AddListener(CancelEdit);
            if (applyButton != null) applyButton.onClick.AddListener(ApplyEdit);
            if (addSpellsButton != null) addSpellsButton.onClick.AddListener(OpenBrowser);
            editorRoot.SetActive(false);
        }
        private void OnEnable()
        {
            if (!ready) return;
            browser.AddRequested += AddRequested;
            browser.SetAvailability(AddState);
            if (characterSheet != null)
            {
                characterSheet.CurrentCharacterChanged += BindCharacter;
                characterSheet.CanSaveRequested += CanSaveCharacter;
                BindCharacter(characterSheet.CurrentCharacter);
            }
            else BindCharacter(current);
        }

        // Future combat adapters can bind the roster's live character here.
        public void BindCharacter(CharacterData character)
        {
            CancelEdit(); current = character;
            if (current != null) CharacterSpellRules.EnsureInitialized(current);
            UpdateButtons();
        }
        public void OpenEdit()
        {
            if (!ready || !isActiveAndEnabled || current == null || session != null) return;
            contextVersion++;
            session = new SpellEditSession(current);
            attackBonusInput.SetTextWithoutNotify(session.InitialAttackBonus.ToString(CultureInfo.InvariantCulture));
            saveDCInput.SetTextWithoutNotify(session.InitialSaveDC.ToString(CultureInfo.InvariantCulture));
            editorRoot.SetActive(true); editorRoot.transform.SetAsLastSibling();
            RefreshGroups(true);
            Message("Filled circles are used slots. Apply changes, then Save on the character sheet.");
            UpdateButtons();
        }
        public void ApplyEdit()
        {
            if (session == null || pendingAdds.Count > 0) return;
            if (!session.TryApply(current, attackBonusInput.text, saveDCInput.text, SlotTexts(), out string error))
            { Message(error); return; }
            CancelEdit();
            Debug.Log("Spells updated. Use Save on the character sheet to keep the changes.", this);
        }
        public void CancelEdit()
        {
            contextVersion++;
            session = null; pendingAdds.Clear(); StopAllCoroutines();
            if (editorRoot != null) editorRoot.SetActive(false);
            if (browser != null) { browser.Hide(); browser.RefreshAddStates(); }
            if (detailsPanel != null) detailsPanel.Hide();
            UpdateButtons();
        }
        private void OpenBrowser()
        {
            if (session != null && CommitSlotInputs()) browser.Show();
        }
        private SpellAddState AddState(SpellIndexEntry entry)
        {
            if (session == null || current == null || !isActiveAndEnabled) return SpellAddState.Unavailable;
            if (CharacterSpellRules.Contains(session.Spells, entry.Id)) return SpellAddState.Added;
            return pendingAdds.Contains(entry.Id) ? SpellAddState.Loading : SpellAddState.Available;
        }
        private void AddRequested(SpellIndexEntry entry)
        {
            if (!ready || entry == null || AddState(entry) != SpellAddState.Available) return;
            var target = current; var draft = session; int version = contextVersion;
            pendingAdds.Add(entry.Id); UpdateButtons();
            browser.ShowMessage("Loading " + entry.Name + "…");
            catalog.LoadSpell(entry, record =>
            {
                if (!CanFinish(target, draft, version)) return;
                pendingAdds.Remove(entry.Id);
                if (CharacterSpellRules.TryAdd(draft.Spells, entry, record, out string error))
                { RefreshGroups(false); Message("Added " + record.Name + ". Use Apply to keep this edit."); }
                else Message(error);
                browser.ShowMessage(statusText == null ? "Spell selection updated." : statusText.text);
                UpdateButtons();
            }, error =>
            {
                if (!CanFinish(target, draft, version)) return;
                pendingAdds.Remove(entry.Id);
                Message("Unable to add spell. " + error); browser.ShowMessage("Unable to add spell. " + error);
                UpdateButtons();
            });
        }
        private bool CanFinish(CharacterData target, SpellEditSession draft, int version) => this != null &&
            isActiveAndEnabled && version == contextVersion && ReferenceEquals(current, target) && ReferenceEquals(session, draft);

        private void RefreshGroups(bool resetCountText)
        {
            if (session == null) return;
            while (groups.Count < 10) groups.Add(Instantiate(groupPrefab, groupsContent));
            for (int level = 0; level <= 9; level++)
            {
                int currentLevel = level;
                var spells = session.Spells.Where(value => value.level == currentLevel ||
                    (currentLevel == 0 && (value.level < 0 || value.level > 9))).ToList();
                groups[level].gameObject.SetActive(true);
                groups[level].Bind(level, spells, level == 0 ? null : session.Slots[level - 1], resetCountText,
                    ChangeCount, ToggleSlot, SetPrepared, Move, OpenDetails, Remove);
            }
            Canvas.ForceUpdateCanvases();
        }
        private List<string> SlotTexts() => groups.Count < 10 ? null : groups.Skip(1).Select(group => group.slotCountInput.text).ToList();
        private bool CommitSlotInputs()
        {
            if (session == null) return false;
            if (!SpellEditSession.TrySlotCounts(SlotTexts(), out var numbers, out string error))
            { Message(error); return false; }
            for (int i = 0; i < 9; i++) CharacterSpellRules.SetTotal(session.Slots[i], numbers[i]);
            return true;
        }
        private void ChangeCount(int level, string text)
        {
            if (session == null || level < 1 || level > 9) return;
            if (!CharacterSpellRules.TryNumber(text, false, CharacterSpellRules.MaximumSlotsPerLevel, out int total))
            { Message("Slots must be a whole number from 0 to " + CharacterSpellRules.MaximumSlotsPerLevel + "."); return; }
            CharacterSpellRules.SetTotal(session.Slots[level - 1], total);
            RefreshGroups(false);
            Message("Slot count updated. Reducing the count removes circles at the end of the row.");
        }
        private void ToggleSlot(int level, int position)
        {
            if (!CommitSlotInputs()) return;
            var slots = session.Slots[level - 1];
            if (position < 0 || position >= slots.total) return;
            slots.used[position] = !slots.used[position]; RefreshGroups(false);
            Message("Slot usage updated. Use Apply to keep this edit.");
        }
        private void SetPrepared(CharacterSpellData entry, bool value)
        { if (session != null && session.Spells.Contains(entry)) entry.prepared = value; }
        private void Move(CharacterSpellData entry, int direction)
        {
            if (!CommitSlotInputs()) return;
            if (CharacterSpellRules.MoveWithinLevel(session.Spells, entry.spellId, direction)) RefreshGroups(false);
        }
        private void Remove(CharacterSpellData entry)
        {
            if (!CommitSlotInputs()) return;
            session.Spells.Remove(entry); detailsPanel.Hide(); RefreshGroups(false); UpdateButtons();
        }

        private void OpenDetails(CharacterSpellData entry)
        {
            if (session == null || !session.Spells.Contains(entry)) return;
            int token = detailsPanel.ShowLoading(entry.name);
            StartCoroutine(LoadOwnedDetails(entry, session, contextVersion, token));
        }
        private IEnumerator LoadOwnedDetails(CharacterSpellData entry, SpellEditSession draft, int version, int token)
        {
            if (!catalog.IsLoaded) catalog.LoadIndex();
            while (catalog.IsLoading) yield return null;
            if (session != draft || contextVersion != version || !detailsPanel.Accepts(token)) yield break;
            if (!catalog.IsLoaded || !catalog.TryGetEntry(entry.spellId, out var index) || index.Source != entry.source)
            { detailsPanel.ShowError(catalog.LastError ?? "This saved spell is not available in the current catalogue.", token); yield break; }
            catalog.LoadSpell(index, record =>
            {
                if (this != null && isActiveAndEnabled && session == draft && contextVersion == version) detailsPanel.Show(record, token);
            }, error =>
            {
                if (this != null && isActiveAndEnabled && session == draft && contextVersion == version) detailsPanel.ShowError(error, token);
            });
        }
        private bool CanSaveCharacter()
        {
            if (session == null) return true;
            Message(pendingAdds.Count > 0 ? "Spells are still loading. Wait, then Apply or Cancel before saving." :
                "Apply or cancel the spell edit before saving the character.");
            return false;
        }
        private void Message(string value) { if (statusText != null) { statusText.richText = false; statusText.text = value; } }
        private void UpdateButtons()
        {
            if (openButton != null) openButton.interactable = current != null && session == null;
            if (applyButton != null) applyButton.interactable = session != null && pendingAdds.Count == 0;
            if (addSpellsButton != null) addSpellsButton.interactable = session != null;
            if (browser != null) browser.RefreshAddStates();
        }
        private void OnDisable()
        {
            if (browser != null) { browser.AddRequested -= AddRequested; browser.SetAvailability(null); }
            if (characterSheet != null)
            { characterSheet.CurrentCharacterChanged -= BindCharacter; characterSheet.CanSaveRequested -= CanSaveCharacter; }
            CancelEdit();
        }
        private void OnDestroy()
        {
            if (openButton != null) openButton.onClick.RemoveListener(OpenEdit);
            if (closeButton != null) closeButton.onClick.RemoveListener(CancelEdit);
            if (cancelButton != null) cancelButton.onClick.RemoveListener(CancelEdit);
            if (applyButton != null) applyButton.onClick.RemoveListener(ApplyEdit);
            if (addSpellsButton != null) addSpellsButton.onClick.RemoveListener(OpenBrowser);
        }
    }
}
