using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.CombatUI.Reference
{
    public sealed class BattleItemList : MonoBehaviour
    {
        public ScrollRect scrollRect;
        public RectTransform content;
        public BattleItemRow rowPrefab;
        [Min(1)] public float itemHeight = 96;
        [Min(1)] public float headerHeight = 50;
        [Min(0)] public int bufferCount = 3;
        public event Action<BattleItemRow, ItemReferenceItem> BindRow;
        private readonly List<BattleItemRow> pool = new List<BattleItemRow>();
        private readonly List<int> bound = new List<int>();
        private List<ItemReferenceItem> data = new List<ItemReferenceItem>();
        private float[] positions = new float[1];
        private float viewportHeight = -1;
        private float previousItemHeight = -1;
        private float previousHeaderHeight = -1;
        private int previousBuffer = -1;
        private bool refreshing;
        private bool HasReferences => scrollRect != null && scrollRect.viewport != null && content != null && rowPrefab != null;

        private void OnEnable() { if (scrollRect != null) scrollRect.onValueChanged.AddListener(OnScroll); Invalidate(); }
        private void OnDisable() { if (scrollRect != null) scrollRect.onValueChanged.RemoveListener(OnScroll); }
        private void OnScroll(Vector2 _) => Refresh();
        private void LateUpdate()
        {
            if (!HasReferences) return;
            if (!Mathf.Approximately(scrollRect.viewport.rect.height, viewportHeight)
                || !Mathf.Approximately(itemHeight, previousItemHeight) || !Mathf.Approximately(headerHeight, previousHeaderHeight)
                || bufferCount != previousBuffer)
            { Configure(); Invalidate(); Refresh(); }
        }
        public void SetData(IReadOnlyList<ItemReferenceItem> entries, bool resetScroll = true)
        {
            data = entries == null ? new List<ItemReferenceItem>() : new List<ItemReferenceItem>(entries);
            if (!HasReferences) return;
            float offset = content.anchoredPosition.y;
            Configure(); Invalidate(); scrollRect.StopMovement();
            Canvas.ForceUpdateCanvases();
            content.anchoredPosition = new Vector2(0, resetScroll ? 0 : Mathf.Clamp(offset, 0, Mathf.Max(0, positions[data.Count] - scrollRect.viewport.rect.height)));
            Refresh();
        }
        public void Clear()
        {
            data.Clear(); positions = new float[1];
            foreach (var row in pool) if (row != null) row.gameObject.SetActive(false);
            Invalidate();
            if (content != null) content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0);
            if (scrollRect != null) scrollRect.StopMovement();
        }
        public void RefreshBindings() { Invalidate(); Refresh(); }
        private void Invalidate() { for (int i = 0; i < bound.Count; i++) bound[i] = -1; }
        private void Configure()
        {
            itemHeight = Mathf.Max(1, itemHeight); headerHeight = Mathf.Max(1, headerHeight);
            positions = new float[data.Count + 1];
            for (int i = 0; i < data.Count; i++) positions[i + 1] = positions[i] + (data[i].IsHeader ? headerHeight : itemHeight);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, positions[data.Count]);
        }
        private int AtOffset(float offset)
        {
            int low = 0, high = data.Count;
            while (low < high) { int middle = (low + high) / 2; if (positions[middle + 1] <= offset) low = middle + 1; else high = middle; }
            return Mathf.Min(low, Mathf.Max(0, data.Count - 1));
        }
        private void Refresh()
        {
            if (refreshing || !isActiveAndEnabled || !HasReferences) return;
            refreshing = true;
            try
            {
                viewportHeight = Mathf.Max(0, scrollRect.viewport.rect.height);
                previousItemHeight = itemHeight; previousHeaderHeight = headerHeight; previousBuffer = bufferCount;
                float offset = Mathf.Clamp(content.anchoredPosition.y, 0, Mathf.Max(0, positions[data.Count] - viewportHeight));
                int buffer = Mathf.Max(0, bufferCount);
                int first = Mathf.Max(0, AtOffset(offset) - buffer);
                int last = Mathf.Min(data.Count - 1, AtOffset(offset + viewportHeight) + buffer + 1);
                int required = data.Count == 0 ? 0 : Mathf.Max(0, last - first + 1);
                while (pool.Count < required)
                {
                    var row = Instantiate(rowPrefab, content); row.gameObject.SetActive(false);
                    var rect = (RectTransform)row.transform;
                    rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one; rect.pivot = new Vector2(0.5f, 1);
                    pool.Add(row); bound.Add(-1);
                }
                for (int slot = 0; slot < pool.Count; slot++)
                {
                    var row = pool[slot]; bool visible = slot < required;
                    row.gameObject.SetActive(visible);
                    if (!visible) { bound[slot] = -1; continue; }
                    int index = first + slot; var rect = (RectTransform)row.transform;
                    rect.sizeDelta = new Vector2(0, positions[index + 1] - positions[index]);
                    rect.anchoredPosition = new Vector2(0, -positions[index]);
                    if (bound[slot] == index) continue;
                    bound[slot] = index; BindRow?.Invoke(row, data[index]);
                }
            }
            finally { refreshing = false; }
        }
    }
}
