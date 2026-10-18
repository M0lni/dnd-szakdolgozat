using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Bestiary
{
    public sealed class BestiaryRowUI : MonoBehaviour
    {
        public GameObject monsterContent;
        public GameObject groupContent;
        public TMP_Text nameText;
        public TMP_Text metadataText;
        public TMP_Text groupText;
        public TMP_Text addCaption;
        public Button detailsButton;
        public Button addButton;
        public Button groupButton;
        private BestiaryListItem item;
        private Action<BestiaryIndexEntry> details;
        private Action<BestiaryIndexEntry> add;
        private Action<string> toggleGroup;
        private bool listenersReady;

        private void Awake() => Initialize();
        private void Initialize()
        {
            if (listenersReady) return;
            listenersReady = true;
            if (detailsButton != null) detailsButton.onClick.AddListener(Details);
            if (addButton != null) addButton.onClick.AddListener(Add);
            if (groupButton != null) groupButton.onClick.AddListener(Toggle);
        }
        public void Bind(BestiaryListItem value, Action<BestiaryIndexEntry> onDetails,
            Action<BestiaryIndexEntry> onAdd, Action<string> onToggle, bool canAdd)
        {
            Initialize(); item = value; details = onDetails; add = onAdd; toggleGroup = onToggle;
            if (monsterContent != null) monsterContent.SetActive(!value.IsHeader);
            if (groupContent != null) groupContent.SetActive(value.IsHeader);
            if (value.IsHeader)
            {
                Set(groupText, (value.Collapsed ? "▸  " : "▾  ") + value.Caption + "  (" + value.Count + ")");
                return;
            }
            Set(nameText, value.Entry.Name); Set(metadataText, BestiaryBrowserData.Metadata(value.Entry));
            if (detailsButton != null) detailsButton.interactable = onDetails != null;
            if (addButton != null) addButton.interactable = canAdd && onAdd != null;
            Set(addCaption, "Add");
        }
        private static void Set(TMP_Text text, string value) { if (text != null) { text.richText = false; text.text = value; } }
        private void Details() { if (item != null && !item.IsHeader) details?.Invoke(item.Entry); }
        private void Add() { if (item != null && !item.IsHeader && addButton != null && addButton.interactable) add?.Invoke(item.Entry); }
        private void Toggle() { if (item != null && item.IsHeader) toggleGroup?.Invoke(item.GroupKey); }
        private void OnDestroy()
        {
            if (detailsButton != null) detailsButton.onClick.RemoveListener(Details);
            if (addButton != null) addButton.onClick.RemoveListener(Add);
            if (groupButton != null) groupButton.onClick.RemoveListener(Toggle);
        }
    }
}
