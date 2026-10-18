using System;
using UnityEngine;

public static class MapCoordinates
{
    public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    public static bool TryCell(Vector2 logicalPoint, int size, float cellSize, out Vector2Int cell)
    {
        cell = default;
        if (size < 1 || !Finite(cellSize) || cellSize <= 0 || !Finite(logicalPoint.x) || !Finite(logicalPoint.y)) return false;
        float extent = size * cellSize;
        if (logicalPoint.x < 0 || logicalPoint.y > 0 || logicalPoint.x >= extent || logicalPoint.y <= -extent) return false;
        cell = new Vector2Int(Mathf.FloorToInt(logicalPoint.x / cellSize), Mathf.FloorToInt(-logicalPoint.y / cellSize));
        return cell.x >= 0 && cell.x < size && cell.y >= 0 && cell.y < size;
    }
    public static bool TryVisibleRange(Rect view, int size, float cellSize, int buffer,
        out int minX, out int minY, out int maxX, out int maxY)
    {
        minX = minY = 0; maxX = maxY = -1;
        float extent = size * cellSize;
        if (size < 1 || !Finite(cellSize) || cellSize <= 0 || !Finite(view.x) || !Finite(view.y) || !Finite(view.width) || !Finite(view.height) ||
            view.width <= 0 || view.height <= 0 || view.xMax <= 0 || view.xMin >= extent ||
            view.yMax <= -extent || view.yMin >= 0) return false;
        minX = Mathf.Clamp(Mathf.FloorToInt(view.xMin / cellSize) - buffer, 0, size - 1);
        maxX = Mathf.Clamp(Mathf.CeilToInt(view.xMax / cellSize) - 1 + buffer, 0, size - 1);
        minY = Mathf.Clamp(Mathf.FloorToInt(-view.yMax / cellSize) - buffer, 0, size - 1);
        maxY = Mathf.Clamp(Mathf.CeilToInt(-view.yMin / cellSize) - 1 + buffer, 0, size - 1);
        return minX <= maxX && minY <= maxY;
    }
    // Supercover traversal: visit intermediate cells even when mouse events are far apart.
    // Exact corner crossings include both touching neighbors, preventing diagonal gaps.
    public static bool VisitLineCells(Vector2 from, Vector2 to, int size, float cellSize, Action<Vector2Int> visit)
    {
        if (!TryCell(from, size, cellSize, out var start) || !TryCell(to, size, cellSize, out var end)) return false;
        int x = start.x, y = start.y;
        visit(start); if (start == end) return true;
        double sx = (double)from.x / cellSize, sy = -(double)from.y / cellSize;
        double dx = (double)to.x / cellSize - sx, dy = -(double)to.y / cellSize - sy;
        int stepX = Math.Sign(dx), stepY = Math.Sign(dy);
        double deltaX = stepX == 0 ? double.PositiveInfinity : 1 / Math.Abs(dx);
        double deltaY = stepY == 0 ? double.PositiveInfinity : 1 / Math.Abs(dy);
        double crossX = stepX > 0 ? (x + 1 - sx) / dx : stepX < 0 ? (sx - x) / -dx : double.PositiveInfinity;
        double crossY = stepY > 0 ? (y + 1 - sy) / dy : stepY < 0 ? (sy - y) / -dy : double.PositiveInfinity;
        for (int guard = 0; guard < size * 2 + 4 && (x != end.x || y != end.y); guard++)
        {
            // An endpoint on a grid line belongs to its floor-indexed cell.
            // Do not step past an axis already at that cell, especially for
            // mixed-direction corner endpoints (right + up, or left + down).
            double nextX = x == end.x ? double.PositiveInfinity : crossX;
            double nextY = y == end.y ? double.PositiveInfinity : crossY;
            if (Math.Abs(nextX - nextY) < 0.000000001)
            {
                VisitInside(x + stepX, y, size, visit); VisitInside(x, y + stepY, size, visit);
                x += stepX; y += stepY; crossX += deltaX; crossY += deltaY;
            }
            else if (nextX < nextY) { x += stepX; crossX += deltaX; }
            else { y += stepY; crossY += deltaY; }
            VisitInside(x, y, size, visit);
        }
        return x == end.x && y == end.y;
    }
    private static void VisitInside(int x, int y, int size, Action<Vector2Int> visit)
    { if (x >= 0 && y >= 0 && x < size && y < size) visit(new Vector2Int(x, y)); }
    public static void RecalculateBounds(DrawingStroke stroke)
    {
        if (stroke.points.Count == 0) { stroke.minX = stroke.maxX = stroke.minY = stroke.maxY = 0; return; }
        stroke.minX = stroke.maxX = stroke.points[0].x; stroke.minY = stroke.maxY = stroke.points[0].y;
        foreach (var point in stroke.points) IncludePoint(stroke, point);
    }
    public static void IncludePoint(DrawingStroke stroke, Vector2 point)
    {
        stroke.minX = Mathf.Min(stroke.minX, point.x); stroke.maxX = Mathf.Max(stroke.maxX, point.x);
        stroke.minY = Mathf.Min(stroke.minY, point.y); stroke.maxY = Mathf.Max(stroke.maxY, point.y);
    }
    public static Rect StrokeBounds(DrawingStroke stroke)
    {
        float pad = stroke.width * 0.5f;
        return Rect.MinMaxRect(stroke.minX - pad, stroke.minY - pad, stroke.maxX + pad, stroke.maxY + pad);
    }
}
