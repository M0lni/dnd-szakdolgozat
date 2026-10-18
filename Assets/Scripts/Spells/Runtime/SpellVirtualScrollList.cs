using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class SpellVirtualScrollList : MonoBehaviour
    {
        public ScrollRect scrollRect;
        public RectTransform content;
        public SpellRowUI rowPrefab;
        [Min(1)] public float spellHeight = 78f;
        [Min(0)] public int bufferCount = 3;
        private readonly List<SpellRowUI> pool = new List<SpellRowUI>();
        private readonly List<int> boundIndices = new List<int>();
        private List<SpellIndexEntry> data = new List<SpellIndexEntry>();
        private float lastViewportHeight = -1f;
        private float lastSpellHeight = -1f;
        private int lastBuffer = -1;
        public event Action<int, SpellRowUI, SpellIndexEntry> SpellUpdated;

        private void OnEnable()
        {
            if (scrollRect != null) scrollRect.onValueChanged.AddListener(OnScroll);
            InvalidateRows();
        }

        private void OnDisable()
        {
            if (scrollRect != null) scrollRect.onValueChanged.RemoveListener(OnScroll);
        }

        public void SetData(IReadOnlyList<SpellIndexEntry> entries)
        {
            // Own the list: clearing the view must never clear the caller's list.
            data = entries == null ? new List<SpellIndexEntry>() : new List<SpellIndexEntry>(entries);
            if (!HasReferences()) return;
            ConfigureContent();
            InvalidateRows();
            scrollRect.StopMovement();
            content.anchoredPosition = Vector2.zero;
            scrollRect.verticalNormalizedPosition = 1f;
            Canvas.ForceUpdateCanvases();
            RefreshVisibleRows();
        }

        public void RefreshBindings()
        {
            InvalidateRows();
            if (isActiveAndEnabled) RefreshVisibleRows();
        }

        public void Clear()
        {
            data.Clear();
            foreach (var row in pool) if (row != null) row.gameObject.SetActive(false);
            InvalidateRows();
            if (content != null) content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0);
        }

        private bool HasReferences()
        {
            if (scrollRect != null && scrollRect.viewport != null && content != null && rowPrefab != null) return true;
            Debug.LogError("[SpellVirtualScrollList] Missing ScrollRect, viewport, content or rowPrefab.", this);
            return false;
        }

        private void ConfigureContent()
        {
            spellHeight = Mathf.Max(1f, spellHeight);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, data.Count * spellHeight);
        }

        private void InvalidateRows()
        {
            for (int i = 0; i < boundIndices.Count; i++) boundIndices[i] = -1;
        }

        private void LateUpdate()
        {
            if (scrollRect == null || scrollRect.viewport == null || content == null || rowPrefab == null) return;
            float height = scrollRect.viewport.rect.height;
            if (!Mathf.Approximately(lastViewportHeight, height) || !Mathf.Approximately(lastSpellHeight, spellHeight) || lastBuffer != bufferCount)
            {
                ConfigureContent();
                InvalidateRows();
                RefreshVisibleRows();
            }
        }

        private void OnScroll(Vector2 _) => RefreshVisibleRows();

        private void RefreshVisibleRows()
        {
            if (!isActiveAndEnabled || !HasReferences()) return;
            float viewportHeight = Mathf.Max(0f, scrollRect.viewport.rect.height);
            lastViewportHeight = viewportHeight;
            lastSpellHeight = spellHeight;
            lastBuffer = bufferCount;
            int buffer = Mathf.Max(0, bufferCount);
            // Two extra rows cover both partially visible ends of the viewport.
            int required = Mathf.Min(data.Count, Mathf.CeilToInt(viewportHeight / spellHeight) + 2 * buffer + 2);
            while (pool.Count < required)
            {
                SpellRowUI row = Instantiate(rowPrefab, content);
                var rect = (RectTransform)row.transform;
                rect.anchorMin = new Vector2(0, 1);
                rect.anchorMax = new Vector2(1, 1);
                rect.pivot = new Vector2(0.5f, 1);
                rect.sizeDelta = new Vector2(0, spellHeight);
                row.gameObject.SetActive(false);
                pool.Add(row);
                boundIndices.Add(-1);
            }
            float maxScroll = Mathf.Max(0, data.Count * spellHeight - viewportHeight);
            float offset = Mathf.Clamp(content.anchoredPosition.y, 0, maxScroll);
            int first = Mathf.Max(0, Mathf.FloorToInt(offset / spellHeight) - buffer);
            for (int slot = 0; slot < pool.Count; slot++)
            {
                int index = first + slot;
                var row = pool[slot];
                bool visible = slot < required && index < data.Count;
                row.gameObject.SetActive(visible);
                if (!visible) { boundIndices[slot] = -1; continue; }
                var rect = (RectTransform)row.transform;
                rect.sizeDelta = new Vector2(0, spellHeight);
                rect.anchoredPosition = new Vector2(0, -index * spellHeight);
                if (boundIndices[slot] == index) continue;
                boundIndices[slot] = index;
                SpellUpdated?.Invoke(index, row, data[index]);
            }
        }
    }
}
