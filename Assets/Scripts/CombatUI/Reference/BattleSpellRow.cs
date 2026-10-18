using System;
using DnD.Spells;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Reference
{
    public sealed class BattleSpellRow : MonoBehaviour
    {
        public TMP_Text nameText, metadataText;
        public Button button;
        public Image background;
        private SpellReferenceItem item;
        private Action<SpellIndexEntry> open;
        private Action<string> toggle;
        private bool wired;
        private void Awake() => Wire();
        private void Wire() { if (wired) return; wired = true; if (button != null) button.onClick.AddListener(Click); }
        public void Bind(SpellReferenceItem value, Action<SpellIndexEntry> onOpen, Action<string> onToggle)
        {
            Wire(); item = value; open = onOpen; toggle = onToggle;
            if (nameText != null) { nameText.richText = false; nameText.text = value.IsHeader ? (value.Collapsed ? "▸  " : "▾  ") + value.Caption + "  (" + value.Count + ")" : value.Entry.Name; }
            if (metadataText != null) { metadataText.gameObject.SetActive(!value.IsHeader); metadataText.richText = false; metadataText.text = value.IsHeader ? "" : SpellCatalogData.EntryMetadata(value.Entry); }
            if (background != null) background.color = value.IsHeader ? new Color(.84f,.74f,.57f,1) : new Color(.97f,.95f,.89f,1);
        }
        private void Click()
        {
            if (!isActiveAndEnabled || item == null) return;
            if (item.IsHeader) toggle?.Invoke(item.GroupKey); else open?.Invoke(item.Entry);
        }
        private void OnDestroy() { if (button != null) button.onClick.RemoveListener(Click); }
    }
}
