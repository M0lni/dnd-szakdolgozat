using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Items
{
    public sealed class ItemRowUI : MonoBehaviour
    {
        public TMP_Text nameText;
        public TMP_Text metadataText;
        public Button detailsButton;
        public Button addButton;
        private ItemIndexEntry entry;
        private Action<ItemIndexEntry> details;
        private Action<ItemIndexEntry> add;

        private void Awake()
        {
            if (detailsButton != null) detailsButton.onClick.AddListener(OnDetails);
            if (addButton != null) addButton.onClick.AddListener(OnAdd);
        }

        public void Bind(ItemIndexEntry value, Action<ItemIndexEntry> onDetails, Action<ItemIndexEntry> onAdd, bool canAdd)
        {
            entry = value;
            details = onDetails;
            add = onAdd;
            if (nameText != null) { nameText.richText = false; nameText.text = value.Name; }
            if (metadataText != null)
            {
                metadataText.richText = false;
                metadataText.text = value.Source + "  |  " + ItemCatalogData.RarityLabel(value.Rarity) + "  |  " + value.Type;
            }
            if (detailsButton != null) detailsButton.interactable = onDetails != null;
            if (addButton != null) addButton.interactable = canAdd && onAdd != null;
        }

        private void OnDetails() { if (entry != null) details?.Invoke(entry); }
        private void OnAdd() { if (entry != null && addButton != null && addButton.interactable) add?.Invoke(entry); }

        private void OnDestroy()
        {
            if (detailsButton != null) detailsButton.onClick.RemoveListener(OnDetails);
            if (addButton != null) addButton.onClick.RemoveListener(OnAdd);
        }
    }
}
