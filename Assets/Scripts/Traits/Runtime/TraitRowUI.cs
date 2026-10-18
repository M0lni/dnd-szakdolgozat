using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Traits
{
    public enum TraitAddState { Available, Added, Loading, Unavailable }
    public sealed class TraitRowUI : MonoBehaviour
    {
        public TMP_Text nameText, contextText, expandText, addText;
        public Button expandButton, addButton, detailsButton, removeButton, addAllButton, addUntilButton;
        public TMP_InputField untilInput;
        public GameObject bulkControls;
        public Image background;
        private TraitTreeRow row;
        private Action<TraitTreeGroup> toggle;
        private Action<TraitIndexEntry> add, detail;
        private Action<TraitParent, int?> bulk;
        private Action<CharacterTraitData> ownedDetail, remove;
        private Action<string> message;
        private Action<TraitParent, string> levelChanged;
        private void Awake()
        {
            expandButton.onClick.AddListener(Toggle);
            addButton.onClick.AddListener(Add);
            detailsButton.onClick.AddListener(Details);
            removeButton.onClick.AddListener(Remove);
            addAllButton.onClick.AddListener(AddAll);
            addUntilButton.onClick.AddListener(AddUntil);
            untilInput.onValueChanged.AddListener(LevelChanged);
        }
        public void Bind(TraitTreeRow value, Func<TraitIndexEntry, TraitAddState> state,
            Action<TraitTreeGroup> onToggle, Action<TraitIndexEntry> onAdd, Action<TraitIndexEntry> onDetails,
            Action<TraitParent, int?> onBulk, Action<CharacterTraitData> onOwnedDetails,
            Action<CharacterTraitData> onRemove, Action<string> onMessage, bool busy, string defaultLevel,
            Action<TraitParent, string> onLevelChanged = null)
        {
            row = value; toggle = onToggle; add = onAdd; detail = onDetails; bulk = onBulk;
            ownedDetail = onOwnedDetails; remove = onRemove; message = onMessage;
            levelChanged = onLevelChanged;
            bool group = row.Group != null;
            nameText.richText = false; contextText.richText = false;
            nameText.text = group ? row.Group.Title : row.Owned != null ? row.Owned.name : row.Entry.Name;
            contextText.text = group ? (row.Group.Parent != null ?
                "Profile actions add main traits; choose options separately." : "") : row.Owned != null ?
                (row.Owned.isLegacy ? "Existing trait · preserved from your character" :
                row.Owned.source + (row.Owned.level >= 0 ? " · Level " + row.Owned.level : "")) : row.Entry.Context;
            expandButton.gameObject.SetActive(group);
            expandText.text = row.Expanded ? "−" : "+";
            expandButton.interactable = toggle != null;
            detailsButton.gameObject.SetActive(!group);
            removeButton.gameObject.SetActive(row.Owned != null);
            removeButton.interactable = !busy;
            addButton.gameObject.SetActive(row.Entry != null);
            bulkControls.SetActive(group && row.Group.Parent != null);
            addAllButton.interactable = addUntilButton.interactable = !busy;
            untilInput.interactable = !busy;
            untilInput.SetTextWithoutNotify(defaultLevel);
            if (row.Entry != null)
            {
                var status = state == null ? TraitAddState.Unavailable : state(row.Entry);
                addText.text = status == TraitAddState.Added ? "Added" : status == TraitAddState.Loading ? "Loading…" : "Add";
                addButton.interactable = status == TraitAddState.Available;
            }
            background.color = group ? new Color(0.79f, 0.56f, 0.29f, 1) : new Color(0.91f, 0.86f, 0.72f, 1);
        }
        private void Toggle() { if (row?.Group != null) toggle?.Invoke(row.Group); }
        private void Add() { if (row?.Entry != null) add?.Invoke(row.Entry); }
        private void Details()
        { if (row?.Owned != null) ownedDetail?.Invoke(row.Owned); else if (row?.Entry != null) detail?.Invoke(row.Entry); }
        private void Remove() { if (row?.Owned != null) remove?.Invoke(row.Owned); }
        private void AddAll() { if (row?.Group?.Parent != null) bulk?.Invoke(row.Group.Parent, null); }
        private void AddUntil()
        {
            if (row?.Group?.Parent == null) return;
            if (!TraitData.TryLevel(untilInput.text.Trim(), out int level))
            { message?.Invoke("Enter a whole level from 1 to 20."); return; }
            bulk?.Invoke(row.Group.Parent, level);
        }
        private void LevelChanged(string text) { if (row?.Group?.Parent != null) levelChanged?.Invoke(row.Group.Parent, text); }
        private void OnDestroy()
        {
            expandButton.onClick.RemoveListener(Toggle); addButton.onClick.RemoveListener(Add);
            detailsButton.onClick.RemoveListener(Details); removeButton.onClick.RemoveListener(Remove);
            addAllButton.onClick.RemoveListener(AddAll); addUntilButton.onClick.RemoveListener(AddUntil);
            untilInput.onValueChanged.RemoveListener(LevelChanged);
        }
    }
}
