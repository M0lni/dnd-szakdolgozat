using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Traits
{
    public sealed class TraitVirtualList : MonoBehaviour
    {
        public ScrollRect scrollRect;
        public RectTransform content;
        public TraitRowUI rowPrefab;
        public float groupHeight = 68, traitHeight = 78;
        public int bufferRows = 3;
        private List<TraitTreeRow> rows = new List<TraitTreeRow>();
        private readonly List<TraitRowUI> pool = new List<TraitRowUI>();
        private float[] offsets = new float[1];
        private Action<TraitRowUI, TraitTreeRow> bind;
        private float oldViewportHeight = -1;
        private void Awake() { scrollRect.onValueChanged.AddListener(Scrolled); }
        public void SetRows(List<TraitTreeRow> values, Action<TraitRowUI, TraitTreeRow> binder, bool resetScroll)
        {
            rows = values ?? new List<TraitTreeRow>(); bind = binder;
            offsets = new float[rows.Count + 1];
            for (int i = 0; i < rows.Count; i++) offsets[i + 1] = offsets[i] + (rows[i].Group != null ? groupHeight : traitHeight);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, offsets[rows.Count]);
            if (resetScroll) { scrollRect.StopMovement(); content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0); }
            Canvas.ForceUpdateCanvases(); Refresh();
        }
        private void Scrolled(Vector2 ignored) => Refresh();
        private void LateUpdate()
        {
            if (scrollRect.viewport == null) return;
            float height = scrollRect.viewport.rect.height;
            if (Mathf.Abs(height - oldViewportHeight) > 0.5f) { oldViewportHeight = height; Refresh(); }
        }
        public void Refresh()
        {
            if (content == null || rowPrefab == null || scrollRect.viewport == null) return;
            float top = Mathf.Max(0, content.anchoredPosition.y);
            float bottom = top + Mathf.Max(1, scrollRect.viewport.rect.height);
            int first = Array.BinarySearch(offsets, top);
            first = first >= 0 ? first : ~first - 1;
            first = Mathf.Clamp(first - bufferRows, 0, Mathf.Max(0, rows.Count - 1));
            int end = first;
            while (end < rows.Count && offsets[end] < bottom) end++;
            end = Mathf.Min(rows.Count, end + bufferRows);
            int visible = Mathf.Max(0, end - first);
            while (pool.Count < visible) pool.Add(Instantiate(rowPrefab, content));
            for (int i = 0; i < pool.Count; i++)
            {
                bool active = i < visible; pool[i].gameObject.SetActive(active);
                if (!active) continue;
                int index = first + i;
                var rect = (RectTransform)pool[i].transform;
                rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(1, 1); rect.pivot = new Vector2(0.5f, 1);
                float indent = rows[index].Depth * 18f;
                rect.sizeDelta = new Vector2(-indent - 8, offsets[index + 1] - offsets[index] - 4);
                rect.anchoredPosition = new Vector2(indent / 2, -offsets[index]);
                bind?.Invoke(pool[i], rows[index]);
            }
        }
        private void OnDestroy() { if (scrollRect != null) scrollRect.onValueChanged.RemoveListener(Scrolled); }
    }
}
