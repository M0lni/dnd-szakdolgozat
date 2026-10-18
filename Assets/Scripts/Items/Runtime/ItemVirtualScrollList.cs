using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Items
{
    public sealed class ItemVirtualScrollList : MonoBehaviour
    {
        public ScrollRect scrollRect;
        public RectTransform content;
        public ItemRowUI rowPrefab;
        [Min(1)] public float itemHeight = 78f;
        [Min(0)] public int bufferCount = 3;
        private readonly List<ItemRowUI> pool = new List<ItemRowUI>();
        private readonly List<int> boundIndices = new List<int>();
        private List<ItemIndexEntry> data = new List<ItemIndexEntry>();
        private float lastViewportHeight = -1f;
        private float lastItemHeight = -1f;
        private int lastBuffer = -1;
        public event Action<int, ItemRowUI, ItemIndexEntry> ItemUpdated;

        private void OnEnable()
        {
            if (scrollRect != null) scrollRect.onValueChanged.AddListener(OnScroll);
            InvalidateRows();
        }

        private void OnDisable()
        {
            if (scrollRect != null) scrollRect.onValueChanged.RemoveListener(OnScroll);
        }

        public void SetData(IReadOnlyList<ItemIndexEntry> entries)
        {
            // Own the list: clearing the view must never clear the caller's list.
            data = entries == null ? new List<ItemIndexEntry>() : new List<ItemIndexEntry>(entries);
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
            Debug.LogError("[ItemVirtualScrollList] Missing ScrollRect, viewport, content or rowPrefab.", this);
            return false;
        }

        private void ConfigureContent()
        {
            itemHeight = Mathf.Max(1f, itemHeight);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, data.Count * itemHeight);
        }

        private void InvalidateRows()
        {
            for (int i = 0; i < boundIndices.Count; i++) boundIndices[i] = -1;
        }

        private void LateUpdate()
        {
            if (scrollRect == null || scrollRect.viewport == null || content == null || rowPrefab == null) return;
            float height = scrollRect.viewport.rect.height;
            if (!Mathf.Approximately(lastViewportHeight, height) || !Mathf.Approximately(lastItemHeight, itemHeight) || lastBuffer != bufferCount)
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
            lastItemHeight = itemHeight;
            lastBuffer = bufferCount;
            int buffer = Mathf.Max(0, bufferCount);
            // Two extra rows cover both partially visible ends of the viewport.
            int required = Mathf.Min(data.Count, Mathf.CeilToInt(viewportHeight / itemHeight) + 2 * buffer + 2);
            while (pool.Count < required)
            {
                ItemRowUI row = Instantiate(rowPrefab, content);
                var rect = (RectTransform)row.transform;
                rect.anchorMin = new Vector2(0, 1);
                rect.anchorMax = new Vector2(1, 1);
                rect.pivot = new Vector2(0.5f, 1);
                rect.sizeDelta = new Vector2(0, itemHeight);
                row.gameObject.SetActive(false);
                pool.Add(row);
                boundIndices.Add(-1);
            }
            float maxScroll = Mathf.Max(0, data.Count * itemHeight - viewportHeight);
            float offset = Mathf.Clamp(content.anchoredPosition.y, 0, maxScroll);
            int first = Mathf.Max(0, Mathf.FloorToInt(offset / itemHeight) - buffer);
            for (int slot = 0; slot < pool.Count; slot++)
            {
                int index = first + slot;
                var row = pool[slot];
                bool visible = slot < required && index < data.Count;
                row.gameObject.SetActive(visible);
                if (!visible) { boundIndices[slot] = -1; continue; }
                var rect = (RectTransform)row.transform;
                rect.sizeDelta = new Vector2(0, itemHeight);
                rect.anchoredPosition = new Vector2(0, -index * itemHeight);
                if (boundIndices[slot] == index) continue;
                boundIndices[slot] = index;
                ItemUpdated?.Invoke(index, row, data[index]);
            }
        }
    }
}
