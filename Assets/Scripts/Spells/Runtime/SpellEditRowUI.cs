using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class SpellEditRowUI : MonoBehaviour
    {
        public TMP_Text nameText;
        public TMP_Text metadataText;
        public TMP_Text castingTimeText;
        public TMP_Text rangeText;
        public TMP_Text durationText;
        public Toggle preparedToggle;
        public Button upButton;
        public Button downButton;
        public Button detailsButton;
        public Button removeButton;
        private CharacterSpellData entry;
        private Action<CharacterSpellData, bool> prepared;
        private Action<CharacterSpellData, int> move;
        private Action<CharacterSpellData> details;
        private Action<CharacterSpellData> remove;

        private void Awake()
        {
            if (preparedToggle != null) preparedToggle.onValueChanged.AddListener(Prepared);
            if (upButton != null) upButton.onClick.AddListener(Up);
            if (downButton != null) downButton.onClick.AddListener(Down);
            if (detailsButton != null) detailsButton.onClick.AddListener(Details);
            if (removeButton != null) removeButton.onClick.AddListener(Remove);
        }

        public void Bind(CharacterSpellData value, bool canUp, bool canDown,
            Action<CharacterSpellData, bool> onPrepared, Action<CharacterSpellData, int> onMove,
            Action<CharacterSpellData> onDetails, Action<CharacterSpellData> onRemove)
        {
            entry = value; prepared = onPrepared; move = onMove; details = onDetails; remove = onRemove;
            Set(nameText, value.name);
            Set(metadataText, value.source + "  |  " + value.school + (value.ritual ? "  |  Ritual" : "") +
                (value.concentration ? "  |  Concentration" : "") +
                (value.level < 0 || value.level > 9 ? "  |  Invalid saved level: " + value.level : ""));
            Set(castingTimeText, value.castingTime); Set(rangeText, value.range); Set(durationText, value.duration);
            if (preparedToggle != null) preparedToggle.SetIsOnWithoutNotify(value.prepared);
            if (upButton != null) upButton.interactable = canUp;
            if (downButton != null) downButton.interactable = canDown;
            if (detailsButton != null) detailsButton.interactable = !string.IsNullOrEmpty(value.spellId);
        }
        private static void Set(TMP_Text label, string value)
        { if (label != null) { label.richText = false; label.text = string.IsNullOrEmpty(value) ? "—" : value; } }
        private void Prepared(bool value) { if (entry != null) prepared?.Invoke(entry, value); }
        private void Up() { if (entry != null) move?.Invoke(entry, -1); }
        private void Down() { if (entry != null) move?.Invoke(entry, 1); }
        private void Details() { if (entry != null) details?.Invoke(entry); }
        private void Remove() { if (entry != null) remove?.Invoke(entry); }
        private void OnDestroy()
        {
            if (preparedToggle != null) preparedToggle.onValueChanged.RemoveListener(Prepared);
            if (upButton != null) upButton.onClick.RemoveListener(Up);
            if (downButton != null) downButton.onClick.RemoveListener(Down);
            if (detailsButton != null) detailsButton.onClick.RemoveListener(Details);
            if (removeButton != null) removeButton.onClick.RemoveListener(Remove);
        }
    }
}
