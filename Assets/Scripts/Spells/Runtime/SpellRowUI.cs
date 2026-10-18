using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public enum SpellAddState { Unavailable, Available, Added, Loading }

    public sealed class SpellRowUI : MonoBehaviour
    {
        public TMP_Text nameText;
        public TMP_Text metadataText;
        public TMP_Text addCaption;
        public Button detailsButton;
        public Button addButton;
        private SpellIndexEntry entry;
        private Action<SpellIndexEntry> details;
        private Action<SpellIndexEntry> add;

        private void Awake()
        {
            if (detailsButton != null) detailsButton.onClick.AddListener(Details);
            if (addButton != null) addButton.onClick.AddListener(Add);
        }

        public void Bind(SpellIndexEntry value, Action<SpellIndexEntry> onDetails,
            Action<SpellIndexEntry> onAdd, SpellAddState state)
        {
            entry = value; details = onDetails; add = onAdd;
            if (nameText != null) { nameText.richText = false; nameText.text = value.Name; }
            if (metadataText != null) { metadataText.richText = false; metadataText.text = SpellCatalogData.EntryMetadata(value); }
            if (detailsButton != null) detailsButton.interactable = onDetails != null;
            if (addButton != null) addButton.interactable = onAdd != null && state == SpellAddState.Available;
            if (addCaption != null) addCaption.text = state == SpellAddState.Added ? "Added" : state == SpellAddState.Loading ? "Loading…" : "Add";
        }

        private void Details() { if (entry != null) details?.Invoke(entry); }
        private void Add() { if (entry != null && addButton != null && addButton.interactable) add?.Invoke(entry); }
        private void OnDestroy()
        {
            if (detailsButton != null) detailsButton.onClick.RemoveListener(Details);
            if (addButton != null) addButton.onClick.RemoveListener(Add);
        }
    }
}
