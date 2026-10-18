using UnityEngine;
using UnityEngine.UI;

// A bounded chunk of a stroke: at most 2048 points, safely below the UI vertex limit.
[RequireComponent(typeof(RectTransform), typeof(CanvasRenderer))]
public class MapStrokeGraphic : MaskableGraphic
{
    public const int PointsPerChunk = 2048;
    private DrawingStroke stroke;
    private int first, last;
    private float zoom;
    private Vector2 origin;
    public void Bind(DrawingStroke value, int start, int end, float scale)
    {
        stroke = value; first = start; last = end; zoom = scale; raycastTarget = false;
        Rect bounds = MapCoordinates.StrokeBounds(stroke);
        origin = new Vector2(bounds.xMin, bounds.yMax);
        rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 1); rectTransform.pivot = new Vector2(0, 1);
        rectTransform.anchoredPosition = origin * zoom;
        rectTransform.sizeDelta = new Vector2(Mathf.Max(bounds.width * zoom, 0.01f), Mathf.Max(bounds.height * zoom, 0.01f));
        color = stroke.color; SetVerticesDirty();
    }
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (stroke == null || stroke.points == null || stroke.points.Count == 0) return;
        int end = Mathf.Min(last, stroke.points.Count - 1);
        float radius = stroke.width * zoom * 0.5f;
        for (int i = first; i <= end; i++)
        {
            Vector2 point = (stroke.points[i] - origin) * zoom;
            Circle(vh, point, radius, color);
            if (i >= end) continue;
            Vector2 next = (stroke.points[i + 1] - origin) * zoom;
            Vector2 dir = next - point;
            if (dir.sqrMagnitude < 0.000001f) continue;
            Vector2 normal = new Vector2(-dir.y, dir.x).normalized * radius;
            Quad(vh, point + normal, next + normal, next - normal, point - normal, color);
        }
    }
    private static void Circle(VertexHelper vh, Vector2 center, float radius, Color color)
    {
        int start = vh.currentVertCount; vh.AddVert(center, color, Vector2.zero);
        const int segments = 8;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments;
            vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, color, Vector2.zero);
        }
        for (int i = 0; i < segments; i++) vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % segments);
    }
    internal static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        int start = vh.currentVertCount;
        vh.AddVert(a, color, Vector2.zero); vh.AddVert(b, color, Vector2.zero);
        vh.AddVert(c, color, Vector2.zero); vh.AddVert(d, color, Vector2.zero);
        vh.AddTriangle(start, start + 1, start + 2); vh.AddTriangle(start + 2, start + 3, start);
    }
}
