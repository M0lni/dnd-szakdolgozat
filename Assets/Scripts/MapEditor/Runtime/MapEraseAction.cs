using System;
using System.Collections.Generic;
using UnityEngine;

public enum MapEraseTarget { Tiles = 0, Objects = 1, Drawings = 2, All = 3 }

// A whole eraser gesture is a single action, including all affected layers.
public sealed class MapEraseAction : MapAction
{
    private readonly CellPaintAction tiles = new CellPaintAction(MapPaintLayer.Texture);
    private readonly CellPaintAction objects = new CellPaintAction(MapPaintLayer.Object);
    private struct RemovedStroke { public DrawingStroke Stroke; public int Index; }
    private readonly Dictionary<DrawingStroke, int> originalOrder = new Dictionary<DrawingStroke, int>();
    private readonly List<RemovedStroke> removed = new List<RemovedStroke>();
    private readonly int mapSize;
    public MapEraseTarget Target { get; }
    public int CellCount => tiles.Count + objects.Count;
    public int StrokeCount => removed.Count;
    public int Count => CellCount + StrokeCount;

    public MapEraseAction(MapData data, MapEraseTarget target)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if ((int)target < 0 || (int)target > 3) throw new ArgumentOutOfRangeException(nameof(target));
        Target = target; mapSize = data.mapSize;
        if (target == MapEraseTarget.Drawings || target == MapEraseTarget.All)
            for (int i = 0; i < data.drawingLayer.Count; i++) originalOrder[data.drawingLayer[i]] = i;
    }

    public bool EraseCell(MapData data, Vector2Int cell, Vector2Int maximumFootprint, Func<int, Vector2Int> footprint)
    {
        Check(data); if (!data.ContainsCell(cell.x, cell.y)) return false;
        bool changed = false;
        if (Target == MapEraseTarget.Tiles || Target == MapEraseTarget.All)
            changed |= tiles.Paint(data, cell, 0);
        if (Target == MapEraseTarget.Objects || Target == MapEraseTarget.All)
        {
            // An object can occupy multiple cells. Hit any occupied cell, not just its anchor.
            int minX = Math.Max(0, cell.x - Mathf.Clamp(maximumFootprint.x, 1, 16) + 1);
            int minY = Math.Max(0, cell.y - Mathf.Clamp(maximumFootprint.y, 1, 16) + 1);
            for (int x = minX; x <= cell.x; x++)
                for (int y = minY; y <= cell.y; y++)
                {
                    int id = data.objectLayer[x, y]; if (id == 0) continue;
                    Vector2Int size = footprint == null ? Vector2Int.one : footprint(id);
                    if (cell.x < x + Mathf.Clamp(size.x, 1, 16) && cell.y < y + Mathf.Clamp(size.y, 1, 16))
                        changed |= objects.Paint(data, new Vector2Int(x, y), 0);
                }
        }
        return changed;
    }

    public bool EraseDrawings(MapData data, Vector2 from, Vector2 to, float radius)
    {
        Check(data);
        if (Target != MapEraseTarget.Drawings && Target != MapEraseTarget.All) return false;
        bool changed = false;
        for (int i = data.drawingLayer.Count - 1; i >= 0; i--)
        {
            DrawingStroke stroke = data.drawingLayer[i];
            if (!MapEraserGeometry.HitsStroke(stroke, from, to, radius)) continue;
            if (!originalOrder.TryGetValue(stroke, out int index))
                throw new InvalidOperationException("Drawing layer changed during an eraser gesture.");
            removed.Add(new RemovedStroke { Stroke = stroke, Index = index });
            data.drawingLayer.RemoveAt(i); changed = true;
        }
        return changed;
    }

    public override void ExecuteUndo(MapData data)
    {
        Check(data); tiles.ExecuteUndo(data); objects.ExecuteUndo(data);
        // Sort by the indices before the gesture, not removal order or live indices.
        removed.Sort((a, b) => a.Index.CompareTo(b.Index));
        foreach (var item in removed)
            if (!data.drawingLayer.Contains(item.Stroke))
                data.drawingLayer.Insert(Math.Min(item.Index, data.drawingLayer.Count), item.Stroke);
    }
    public override void ExecuteRedo(MapData data)
    {
        Check(data); tiles.ExecuteRedo(data); objects.ExecuteRedo(data);
        foreach (var item in removed) data.drawingLayer.Remove(item.Stroke);
    }
    private void Check(MapData data)
    { if (data == null || data.mapSize != mapSize) throw new InvalidOperationException("Eraser history belongs to a different map size."); }
}

public static class MapEraserGeometry
{
    // A swept circular eraser: no skipped strokes between distant pointer events.
    // Contact removes the entire original Pencil stroke; it does not split lines.
    public static bool HitsStroke(DrawingStroke stroke, Vector2 from, Vector2 to, float radius)
    {
        if (stroke == null || stroke.points == null || stroke.points.Count == 0 || !MapCoordinates.Finite(radius) || radius < 0 ||
            !MapCoordinates.Finite(from.x) || !MapCoordinates.Finite(from.y) || !MapCoordinates.Finite(to.x) || !MapCoordinates.Finite(to.y)) return false;
        float reach = radius + stroke.width * 0.5f;
        Rect bounds = MapCoordinates.StrokeBounds(stroke);
        if (Mathf.Max(from.x, to.x) + radius < bounds.xMin || Mathf.Min(from.x, to.x) - radius > bounds.xMax ||
            Mathf.Max(from.y, to.y) + radius < bounds.yMin || Mathf.Min(from.y, to.y) - radius > bounds.yMax) return false;
        float threshold = reach * reach;
        if (stroke.points.Count == 1) return PointSegmentDistanceSquared(stroke.points[0], from, to) <= threshold;
        for (int i = 1; i < stroke.points.Count; i++)
            if (SegmentDistanceSquared(from, to, stroke.points[i - 1], stroke.points[i]) <= threshold) return true;
        return false;
    }

    public static float PointSegmentDistanceSquared(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 delta = b - a; float length = delta.sqrMagnitude;
        if (length == 0) return (point - a).sqrMagnitude;
        float t = Mathf.Clamp01(Vector2.Dot(point - a, delta) / length);
        return (point - (a + delta * t)).sqrMagnitude;
    }
    public static float SegmentDistanceSquared(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        double first = Cross(b - a, c - a), second = Cross(b - a, d - a);
        double third = Cross(d - c, a - c), fourth = Cross(d - c, b - c);
        bool opposite1 = first <= 0 && second >= 0 || first >= 0 && second <= 0;
        bool opposite2 = third <= 0 && fourth >= 0 || third >= 0 && fourth <= 0;
        bool overlap = Mathf.Max(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)) <= Mathf.Min(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)) &&
            Mathf.Max(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) <= Mathf.Min(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y));
        if (opposite1 && opposite2 && overlap) return 0;
        return Mathf.Min(Mathf.Min(PointSegmentDistanceSquared(a, c, d), PointSegmentDistanceSquared(b, c, d)),
            Mathf.Min(PointSegmentDistanceSquared(c, a, b), PointSegmentDistanceSquared(d, a, b)));
    }
    private static double Cross(Vector2 a, Vector2 b) => (double)a.x * b.y - (double)a.y * b.x;
}
