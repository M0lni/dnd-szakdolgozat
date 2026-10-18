using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(RectTransform), typeof(CanvasRenderer))]
public class MapGridGraphic : MaskableGraphic
{
    private int minX, minY, maxX = -1, maxY = -1;
    private float cellSize, width;
    public void Bind(int left, int top, int right, int bottom, float cell, float lineWidth, Color tint)
    {
        minX = left; minY = top; maxX = right; maxY = bottom;
        cellSize = cell; width = Mathf.Clamp(lineWidth, 0.5f, cell * 0.25f);
        color = tint; raycastTarget = false; SetVerticesDirty();
    }
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear(); if (maxX < minX || maxY < minY || cellSize <= 0) return;
        float half = width * 0.5f;
        float x0 = minX * cellSize, x1 = (maxX + 1) * cellSize;
        float y0 = -minY * cellSize, y1 = -(maxY + 1) * cellSize;
        for (int x = minX; x <= maxX + 1; x++)
        {
            float px = x * cellSize;
            MapStrokeGraphic.Quad(vh, new Vector2(px - half, y0), new Vector2(px + half, y0),
                new Vector2(px + half, y1), new Vector2(px - half, y1), color);
        }
        for (int y = minY; y <= maxY + 1; y++)
        {
            float py = -y * cellSize;
            MapStrokeGraphic.Quad(vh, new Vector2(x0, py - half), new Vector2(x1, py - half),
                new Vector2(x1, py + half), new Vector2(x0, py + half), color);
        }
    }
}
