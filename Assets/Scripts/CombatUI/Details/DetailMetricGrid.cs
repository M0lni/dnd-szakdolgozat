using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Details
{
    [RequireComponent(typeof(GridLayoutGroup), typeof(LayoutElement))]
    public sealed class DetailMetricGrid : MonoBehaviour
    {
        public int maximumColumns = 6;
        public float minimumCellWidth = 128;
        public float cellHeight = 100;
        private int columns = -1, count = -1;
        private float lastWidth = -1;
        private void OnEnable() => Reflow();
        private void LateUpdate() => Reflow();
        public void Reflow()
        {
            var rect = transform as RectTransform;
            var grid = GetComponent<GridLayoutGroup>(); var size = GetComponent<LayoutElement>();
            if (rect == null || grid == null || size == null) return;
            float width = Mathf.Max(1, rect.rect.width);
            int cols = Mathf.Clamp(Mathf.FloorToInt((width + 10) / (minimumCellWidth + 10)), 1, maximumColumns);
            int children = transform.childCount;
            if (columns == cols && count == children && Mathf.Approximately(lastWidth, width)) return;
            columns = cols; count = children; lastWidth = width;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = cols;
            grid.spacing = new Vector2(10, 10); grid.cellSize = new Vector2(Mathf.Max(1, (width - 10 * (cols - 1)) / cols), cellHeight);
            size.minHeight = size.preferredHeight = ((children + cols - 1) / cols) * (cellHeight + 10) - (children > 0 ? 10 : 0);
            LayoutRebuilder.MarkLayoutForRebuild(rect);
        }
    }
}
