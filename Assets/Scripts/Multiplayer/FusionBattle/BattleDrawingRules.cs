using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DnD.Multiplayer
{
    public static class BattleDrawingRules
    {
        public const int MaximumRequestPoints = 256, MaximumRemovals = 64;
        public static string Hash(DrawingStroke stroke)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(stroke.width); writer.Write(stroke.color.r); writer.Write(stroke.color.g); writer.Write(stroke.color.b); writer.Write(stroke.color.a);
                writer.Write(stroke.points.Count);
                foreach (var point in stroke.points) { writer.Write(point.x); writer.Write(point.y); }
                return MapImageRules.Hash(stream.ToArray());
            }
        }
        public static DrawingStroke CopyValidated(DrawingStroke stroke, int mapSize, float cellSize)
        {
            float extent = mapSize * cellSize;
            if (stroke == null || stroke.points == null || stroke.points.Count < 1 || stroke.points.Count > MaximumRequestPoints ||
                !MapCoordinates.Finite(stroke.width) || stroke.width < 1 || stroke.width > 20 ||
                !ValidChannel(stroke.color.r) || !ValidChannel(stroke.color.g) || !ValidChannel(stroke.color.b) || !ValidChannel(stroke.color.a))
                throw new FormatException("Invalid shared drawing size, width or color.");
            var copy = new DrawingStroke { width = stroke.width, color = stroke.color, points = new List<Vector2>() };
            foreach (var point in stroke.points)
            {
                if (!MapCoordinates.Finite(point.x) || !MapCoordinates.Finite(point.y) || point.x < 0 || point.x > extent || point.y > 0 || point.y < -extent)
                    throw new FormatException("A drawing point lies outside the current map.");
                copy.points.Add(point);
            }
            MapCoordinates.RecalculateBounds(copy); return copy;
        }
        private static bool ValidChannel(float value) => MapCoordinates.Finite(value) && value >= 0 && value <= 1;
        // Adaptively simplify unusually long freehand gestures, retaining their
        // endpoints. Typical strokes and circle/square geometry pass through intact.
        public static DrawingStroke Prepare(DrawingStroke stroke, int mapSize, float cellSize)
        {
            var source = stroke.points;
            if (source.Count > 2048)
            {
                var sampled = new List<Vector2>(2048);
                for (int i = 0; i < 2048; i++) sampled.Add(source[(int)((long)i * (source.Count - 1) / 2047)]);
                source = sampled;
            }
            var points = source;
            float tolerance = .5f;
            while (points.Count > MaximumRequestPoints)
            {
                points = Simplify(source, tolerance); tolerance *= 2;
                if (!MapCoordinates.Finite(tolerance)) throw new FormatException("Drawing could not be simplified.");
            }
            return CopyValidated(new DrawingStroke { width = stroke.width, color = stroke.color, points = points }, mapSize, cellSize);
        }
        private static List<Vector2> Simplify(List<Vector2> points, float tolerance)
        {
            var keep = new bool[points.Count]; keep[0] = keep[points.Count - 1] = true;
            var segments = new Stack<Vector2Int>(); segments.Push(new Vector2Int(0, points.Count - 1));
            while (segments.Count > 0)
            {
                var segment = segments.Pop(); float maximum = tolerance * tolerance; int furthest = -1;
                for (int i = segment.x + 1; i < segment.y; i++)
                {
                    float distance = MapEraserGeometry.PointSegmentDistanceSquared(points[i], points[segment.x], points[segment.y]);
                    if (distance > maximum) { maximum = distance; furthest = i; }
                }
                if (furthest < 0) continue;
                keep[furthest] = true; segments.Push(new Vector2Int(segment.x, furthest)); segments.Push(new Vector2Int(furthest, segment.y));
            }
            var result = new List<Vector2>(); for (int i = 0; i < points.Count; i++) if (keep[i]) result.Add(points[i]); return result;
        }
        // No incoming cells, images, paths or replacement map are accepted here.
        // Anyone in the room may erase shared drawings, including DM drawings.
        public static MapAction Apply(MapData map, float cellSize, DrawingStroke add, string[] remove)
        {
            if ((add == null) == (remove == null)) throw new FormatException("Submit either a drawing or a drawing eraser request.");
            var before = new List<DrawingStroke>(map.drawingLayer);
            var after = new List<DrawingStroke>(before);
            if (add != null)
            {
                var copy = CopyValidated(add, map.mapSize, cellSize);
                if (before.Sum(s => (long)s.points.Count) + copy.points.Count > MapPersistence.MaximumTotalPoints)
                    throw new FormatException("The map drawing point limit was reached.");
                after.Add(copy);
            }
            else
            {
                if (remove.Length < 1 || remove.Length > MaximumRemovals || remove.Any(h => !BattleMapWire.ValidHash(h)))
                    throw new FormatException("Invalid drawing eraser request.");
                var hashes = new HashSet<string>(remove, StringComparer.Ordinal);
                after.RemoveAll(stroke => hashes.Contains(Hash(stroke)));
            }
            var action = new DrawingLayerAction(before, after); action.ExecuteRedo(map); return action;
        }
        private sealed class DrawingLayerAction : MapAction
        {
            private readonly List<DrawingStroke> before, after;
            public DrawingLayerAction(List<DrawingStroke> original, List<DrawingStroke> replacement) { before = original; after = replacement; }
            public override void ExecuteUndo(MapData map) { map.drawingLayer = new List<DrawingStroke>(before); }
            public override void ExecuteRedo(MapData map) { map.drawingLayer = new List<DrawingStroke>(after); }
        }
    }
}
