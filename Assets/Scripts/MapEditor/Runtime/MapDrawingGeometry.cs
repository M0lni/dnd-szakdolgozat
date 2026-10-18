using System.Collections.Generic;
using UnityEngine;

public enum MapDrawingTool { Freehand = 0, Circle = 1, Square = 2 }

// Shapes remain ordinary closed strokes: existing save, erase and undo need no new schema.
public static class MapDrawingGeometry
{
    public static bool Build(List<Vector2> points, MapDrawingTool tool, Vector2 start, Vector2 end, float extent)
    {
        points.Clear();
        if (tool == MapDrawingTool.Freehand || !MapCoordinates.Finite(extent) || extent <= 0 ||
            !MapCoordinates.Finite(start.x) || !MapCoordinates.Finite(start.y) ||
            !MapCoordinates.Finite(end.x) || !MapCoordinates.Finite(end.y)) return false;
        start = Clamp(start, extent); end = Clamp(end, extent);
        float dx = end.x - start.x, dy = end.y - start.y;
        float sx = dx < 0 ? -1 : 1, sy = dy > 0 ? 1 : -1;
        float availableX = sx > 0 ? extent - start.x : start.x;
        float availableY = sy > 0 ? -start.y : extent + start.y;
        float side = Mathf.Min(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)), Mathf.Min(availableX, availableY));
        if (side < 1) return false; // A click alone must not leave an accidental shape/dot.
        var opposite = start + new Vector2(sx * side, sy * side);
        if (tool == MapDrawingTool.Square)
        {
            points.Add(start); points.Add(new Vector2(opposite.x, start.y));
            points.Add(opposite); points.Add(new Vector2(start.x, opposite.y)); points.Add(start);
        }
        else if (tool == MapDrawingTool.Circle)
        {
            Vector2 center = (start + opposite) * 0.5f;
            float radius = side * 0.5f;
            // Adaptive tessellation, bounded even on the largest supported map.
            int segments = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(radius) * 8), 32, 512);
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                points.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
            points.Add(points[0]);
        }
        return points.Count > 0;
    }
    public static Vector2 Clamp(Vector2 point, float extent) =>
        new Vector2(Mathf.Clamp(point.x, 0, extent), Mathf.Clamp(point.y, -extent, 0));
}
