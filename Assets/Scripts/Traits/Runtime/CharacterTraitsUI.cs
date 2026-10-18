using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Traits
{
    public sealed class CharacterTraitsUI : MonoBehaviour
    {
        public CharacterSheetUI characterSheet;
        public TraitCatalog catalog;
        public TraitBrowser browser;
        public TraitDetailsPanel detailsPanel;
        public TraitVirtualList ownedList;
        public GameObject editorRoot;
        public Button editButton, closeButton, cancelButton, applyButton, addTraitsButton;
        public TMP_Text previewText, statusText;
        private CharacterData current;
        private TraitEditSession session;
        private int version;
        private bool busy;
        private readonly HashSet<string> pendingIds = new HashSet<string>();
        private readonly HashSet<string> expanded = new HashSet<string>();
        public bool IsEditing => session != null;
        private void Awake()
        {
            editButton.onClick.AddListener(OpenEdit); closeButton.onClick.AddListener(CancelEdit);
            cancelButton.onClick.AddListener(CancelEdit); applyButton.onClick.AddListener(ApplyEdit);
            addTraitsButton.onClick.AddListener(OpenBrowser); editorRoot.SetActive(false);
        }
        private void OnEnable()
        {
            browser.AddRequested += Add; browser.BulkRequested += Bulk;
            browser.Configure(AddState, () => session == null || busy);
            characterSheet.CurrentCharacterChanged += BindCharacter;
            characterSheet.CanSaveRequested += CanSave;
            BindCharacter(characterSheet.CurrentCharacter);
        }
        public void BindCharacter(CharacterData character)
        { CancelEdit(); current = character; RefreshPreview(); UpdateButtons(); }
        public void OpenEdit()
        {
            if (current == null || session != null || !isActiveAndEnabled) return;
            version++; session = new TraitEditSession(current); expanded.Clear();
            foreach (var group in session.Traits.Select(t => t.GroupKey)) expanded.Add(group);
            editorRoot.SetActive(true); editorRoot.transform.SetAsLastSibling();
            RefreshOwned(true); Message(session.Traits.Count == 0 ? "No traits yet. Use Add traits to open the catalogue." :
                "Apply changes, then use Save on the character sheet."); UpdateButtons();
        }
        private void OpenBrowser() { if (session != null) browser.Show(); }
        public void CancelEdit()
        {
            version++; StopAllCoroutines(); session = null; busy = false; pendingIds.Clear();
            if (editorRoot != null) editorRoot.SetActive(false);
            browser?.Hide(); detailsPanel?.Hide(); UpdateButtons();
        }
        public void ApplyEdit()
        {
            if (session == null || busy) return;
            if (!session.TryApply(current, out string error)) { Message(error); return; }
            CancelEdit(); RefreshPreview();
            Debug.Log("Traits updated. Use Save on the character sheet to keep the changes.", this);
        }
        private TraitAddState AddState(TraitIndexEntry entry)
        {
            if (session == null) return TraitAddState.Unavailable;
            if (session.Contains(entry.Id)) return TraitAddState.Added;
            if (pendingIds.Contains(entry.Id)) return TraitAddState.Loading;
            return busy ? TraitAddState.Unavailable : TraitAddState.Available;
        }
        private void Add(TraitIndexEntry entry)
        { if (AddState(entry) == TraitAddState.Available) StartAdd(new List<TraitIndexEntry> { entry }); }
        private void Bulk(TraitParent parent, int? limit)
        {
            if (session == null || busy) return;
            var entries = TraitData.BulkEntries(parent, catalog.ById, limit);
            StartAdd(entries);
        }
        private void StartAdd(List<TraitIndexEntry> entries)
        {
            var missing = entries.Where(t => !session.Contains(t.Id)).GroupBy(t => t.Id).Select(g => g.First()).ToList();
            if (missing.Count == 0) { Message("All main traits in this selection are already added."); browser.ShowMessage("All main traits in this selection are already added."); return; }
            busy = true; foreach (var entry in missing) pendingIds.Add(entry.Id);
            UpdateButtons(); RefreshOwned(false);
            StartCoroutine(AddRoutine(missing, session, current, version));
        }
        private IEnumerator AddRoutine(List<TraitIndexEntry> entries, TraitEditSession draft, CharacterData target, int token)
        {
            var records = new List<TraitRecord>();
            // Load by source to avoid repeatedly evicting books from the bounded catalogue cache.
            foreach (var entry in entries.OrderBy(t => t.Source))
            {
                bool finished = false; string error = null; TraitRecord loaded = null;
                string progress = "Loading traits " + (records.Count + 1) + "/" + entries.Count + "…";
                Message(progress); browser.ShowMessage(progress);
                catalog.LoadTrait(entry, record => { loaded = record; finished = true; }, failure => { error = failure; finished = true; });
                while (!finished) yield return null;
                if (!CanFinish(draft, target, token)) yield break;
                if (error != null)
                {
                    busy = false; pendingIds.Clear();
                    Message("No traits were added. " + error); browser.ShowMessage("No traits were added. " + error);
                    RefreshOwned(false); UpdateButtons(); yield break;
                }
                records.Add(loaded);
                if (records.Count % 20 == 0) yield return null;
            }
            if (!CanFinish(draft, target, token)) yield break;
            int count = draft.AddRecords(records); busy = false; pendingIds.Clear();
            foreach (var record in records) expanded.Add(CharacterTraitData.FromRecord(record).GroupKey);
            RefreshOwned(false); UpdateButtons();
            string message = "Added " + count + " traits. Use Apply to keep this edit. Choices remain separate.";
            Message(message); browser.ShowMessage(message);
        }
        private bool CanFinish(TraitEditSession draft, CharacterData target, int token) => this != null &&
            isActiveAndEnabled && token == version && ReferenceEquals(session, draft) && ReferenceEquals(current, target);
        private void RefreshOwned(bool reset)
        {
            if (session == null) return;
            var rows = new List<TraitTreeRow>();
            foreach (var group in OrderedGroups(session.Traits))
            {
                var header = new TraitTreeGroup { Id = group.Key, Title = group.First().GroupTitle };
                bool open = expanded.Contains(group.Key);
                rows.Add(new TraitTreeRow { Group = header, Expanded = open });
                if (open) foreach (var entry in group.OrderBy(t => t.level).ThenBy(t => t.name, StringComparer.OrdinalIgnoreCase))
                    rows.Add(new TraitTreeRow { Owned = entry, Depth = 1 });
            }
            ownedList.SetRows(rows, (ui, row) => ui.Bind(row, null, ToggleOwned, null, null, null,
                OwnedDetails, Remove, Message, busy, "1"), reset);
        }
        private static IEnumerable<IGrouping<string, CharacterTraitData>> OrderedGroups(IEnumerable<CharacterTraitData> traits) =>
            traits.GroupBy(t => t.GroupKey).OrderBy(g => g.First().isLegacy ? 5 : g.First().kind == "classFeature" ? 0 :
                g.First().kind == "subclassFeature" ? 1 : g.First().kind == "racialTrait" ? 2 : g.First().kind == "feat" ? 3 : 4)
                .ThenBy(g => g.First().GroupTitle, StringComparer.OrdinalIgnoreCase);
        private void ToggleOwned(TraitTreeGroup group)
        { if (!expanded.Add(group.Id)) expanded.Remove(group.Id); RefreshOwned(false); }
        private void Remove(CharacterTraitData entry)
        {
            if (session == null || busy) return;
            session.Traits.Remove(entry); detailsPanel.Hide(); RefreshOwned(false); UpdateButtons();
            Message("Removed " + entry.name + ". Use Apply to keep this edit.");
        }
        private void OwnedDetails(CharacterTraitData entry)
        { if (session != null) detailsPanel.ShowText(entry.name + (entry.source != "" ? " [" + entry.source + "]" : ""), entry.description); }
        private void RefreshPreview()
        {
            previewText.richText = false;
            if (current == null) { previewText.text = "No character selected."; return; }
            var text = new StringBuilder();
            foreach (var group in OrderedGroups(TraitEditSession.ReadTraits(current)))
            {
                text.AppendLine(group.First().GroupTitle);
                foreach (var entry in group.OrderBy(t => t.level).ThenBy(t => t.name, StringComparer.OrdinalIgnoreCase))
                    text.Append("• ").Append(entry.name).Append(entry.level >= 0 ? " (Lv " + entry.level + ")" : "").AppendLine();
                text.AppendLine();
            }
            previewText.text = text.Length == 0 ? "No traits added. Click Edit to add traits." : text.ToString();
        }
        private bool CanSave()
        {
            if (session == null) return true;
            Message(busy ? "Traits are still loading. Wait, then Apply or Cancel before saving." :
                "Apply or cancel the trait edit before saving the character.");
            return false;
        }
        private void UpdateButtons()
        {
            if (editButton != null) editButton.interactable = current != null && session == null;
            if (applyButton != null) applyButton.interactable = session != null && !busy;
            if (addTraitsButton != null) addTraitsButton.interactable = session != null && !busy;
            browser?.RefreshStates();
        }
        private void Message(string value) { statusText.richText = false; statusText.text = value; }
        private void OnDisable()
        {
            if (characterSheet != null)
            { characterSheet.CurrentCharacterChanged -= BindCharacter; characterSheet.CanSaveRequested -= CanSave; }
            if (browser != null) { browser.AddRequested -= Add; browser.BulkRequested -= Bulk; }
            CancelEdit();
        }
        private void OnDestroy()
        {
            editButton.onClick.RemoveListener(OpenEdit); closeButton.onClick.RemoveListener(CancelEdit);
            cancelButton.onClick.RemoveListener(CancelEdit); applyButton.onClick.RemoveListener(ApplyEdit);
            addTraitsButton.onClick.RemoveListener(OpenBrowser);
        }
    }
}
