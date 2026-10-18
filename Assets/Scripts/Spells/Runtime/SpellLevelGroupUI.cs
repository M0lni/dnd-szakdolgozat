using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class SpellLevelGroupUI : MonoBehaviour
    {
        public TMP_Text titleText;
        public TMP_Text usedCountText;
        public TMP_Text emptyText;
        public GameObject slotControls;
        public TMP_InputField slotCountInput;
        public RectTransform circlesContent;
        public GridLayoutGroup circlesGrid;
        public LayoutElement circlesLayout;
        public SpellSlotButton circlePrefab;
        public RectTransform rowsContent;
        public SpellEditRowUI rowPrefab;
        private readonly List<SpellEditRowUI> rows = new List<SpellEditRowUI>();
        private readonly List<SpellSlotButton> circles = new List<SpellSlotButton>();
        private int level;
        private int circleCount;
        private int lastColumns;
        private Action<int, string> changeCount;

        private void Awake() { if (slotCountInput != null) slotCountInput.onEndEdit.AddListener(CountChanged); }
        public void Bind(int spellLevel, IReadOnlyList<CharacterSpellData> entries, SpellSlotData slots, bool resetCountText,
            Action<int, string> onCount, Action<int, int> onSlot, Action<CharacterSpellData, bool> onPrepared,
            Action<CharacterSpellData, int> onMove, Action<CharacterSpellData> onDetails, Action<CharacterSpellData> onRemove)
        {
            level = spellLevel; changeCount = onCount;
            if (titleText != null) titleText.text = SpellCatalogData.LevelLabel(level);
            if (slotControls != null) slotControls.SetActive(level > 0);
            if (slots != null && slotCountInput != null && resetCountText)
                slotCountInput.SetTextWithoutNotify(slots.total.ToString(CultureInfo.InvariantCulture));
            if (usedCountText != null) usedCountText.text = slots == null ? "" : "Used " + slots.used.Count(x => x) + " / " + slots.total;
            circleCount = slots == null ? 0 : slots.total;
            circlesContent.gameObject.SetActive(circleCount > 0);
            while (circles.Count < circleCount) circles.Add(Instantiate(circlePrefab, circlesContent));
            for (int i = 0; i < circles.Count; i++)
            {
                circles[i].gameObject.SetActive(i < circleCount);
                if (i < circleCount) { int position = i; circles[i].Bind(slots.used[i], () => onSlot?.Invoke(level, position)); }
            }
            ResizeCircles();
            while (rows.Count < entries.Count) rows.Add(Instantiate(rowPrefab, rowsContent));
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].gameObject.SetActive(i < entries.Count);
                if (i < entries.Count) rows[i].Bind(entries[i], i > 0, i + 1 < entries.Count, onPrepared, onMove, onDetails, onRemove);
            }
            if (emptyText != null)
            {
                emptyText.text = level == 0 ? "No cantrips added." : "No spells added at this level.";
                emptyText.gameObject.SetActive(entries.Count == 0);
            }
        }

        private void CountChanged(string text) => changeCount?.Invoke(level, text);
        private void LateUpdate() => ResizeCircles();
        private void ResizeCircles()
        {
            if (circlesContent == null || circlesGrid == null || circlesLayout == null) return;
            int columns = Math.Max(1, Mathf.FloorToInt(circlesContent.rect.width / 32f));
            if (columns != lastColumns) { circlesGrid.constraintCount = columns; lastColumns = columns; }
            circlesLayout.preferredHeight = circleCount == 0 ? 0 : Mathf.CeilToInt((float)circleCount / columns) * 32;
        }
        private void OnDestroy() { if (slotCountInput != null) slotCountInput.onEndEdit.RemoveListener(CountChanged); }
    }
}
