using System;
using System.Collections.Generic;
using UnityEngine;

public abstract class MapAction
{
    public abstract void ExecuteUndo(MapData data);
    public abstract void ExecuteRedo(MapData data);
}

public class GroundAction : MapAction
{
    private readonly int x, y;
    private readonly byte oldValue, newValue;
    public GroundAction(int x, int y, byte oldVal, byte newVal)
    { this.x = x; this.y = y; oldValue = oldVal; newValue = newVal; }
    public override void ExecuteUndo(MapData data) { Check(data); data.groundLayer[x, y] = oldValue; }
    public override void ExecuteRedo(MapData data) { Check(data); data.groundLayer[x, y] = newValue; }
    private void Check(MapData data) { if (!data.ContainsCell(x, y)) throw new InvalidOperationException("Undo cell is outside this map."); }
    public int X => x;
    public int Y => y;
}

public class ObjectAction : MapAction
{
    private readonly int x, y;
    private readonly int oldValue, newValue;
    public ObjectAction(int x, int y, int oldVal, int newVal)
    { this.x = x; this.y = y; oldValue = oldVal; newValue = newVal; }
    public override void ExecuteUndo(MapData data) { Check(data); data.objectLayer[x, y] = oldValue; }
    public override void ExecuteRedo(MapData data) { Check(data); data.objectLayer[x, y] = newValue; }
    private void Check(MapData data) { if (!data.ContainsCell(x, y)) throw new InvalidOperationException("Undo cell is outside this map."); }
    public int X => x;
    public int Y => y;
}

public class DrawingAction : MapAction
{
    private readonly DrawingStroke stroke;
    private readonly int position;
    public DrawingAction(DrawingStroke stroke, int position = int.MaxValue)
    { this.stroke = stroke ?? throw new ArgumentNullException(nameof(stroke)); this.position = position; }
    public override void ExecuteUndo(MapData data) { data.drawingLayer.Remove(stroke); }
    public override void ExecuteRedo(MapData data)
    {
        if (!data.drawingLayer.Contains(stroke))
            data.drawingLayer.Insert(Math.Min(position, data.drawingLayer.Count), stroke);
    }
}

public enum MapPaintLayer { Terrain, Object, Texture }

// One complete pointer gesture, regardless of the number of visited/changed cells.
public sealed class CellPaintAction : MapAction
{
    private struct Change { public Vector2Int Cell; public int Before, After; }
    private readonly List<Change> changes = new List<Change>();
    private readonly Dictionary<Vector2Int, int> positions = new Dictionary<Vector2Int, int>();
    public MapPaintLayer Layer { get; }
    public int Count => changes.Count;
    public CellPaintAction(MapPaintLayer layer) { Layer = layer; }
    public bool Paint(MapData data, Vector2Int cell, int value)
    {
        if (!data.ContainsCell(cell.x, cell.y)) return false;
        if (Layer == MapPaintLayer.Terrain ? !MapTerrainRules.IsValid(value) : !MapObjectRules.IsValid(value))
            throw new ArgumentOutOfRangeException(nameof(value));
        int previous = Layer == MapPaintLayer.Terrain ? data.groundLayer[cell.x, cell.y] :
            Layer == MapPaintLayer.Texture ? data.textureLayer[cell.x, cell.y] : data.objectLayer[cell.x, cell.y];
        if (previous == value) return false;
        if (positions.TryGetValue(cell, out int index))
        {
            Change change = changes[index]; change.After = value; changes[index] = change;
        }
        else
        {
            positions.Add(cell, changes.Count);
            changes.Add(new Change { Cell = cell, Before = previous, After = value });
        }
        Write(data, cell, value); return true;
    }
    public override void ExecuteUndo(MapData data) { Apply(data, false); }
    public override void ExecuteRedo(MapData data) { Apply(data, true); }
    private void Apply(MapData data, bool redo)
    {
        foreach (var change in changes)
        {
            if (!data.ContainsCell(change.Cell.x, change.Cell.y)) throw new InvalidOperationException("Paint history belongs to a different map size.");
            Write(data, change.Cell, redo ? change.After : change.Before);
        }
    }
    private void Write(MapData data, Vector2Int cell, int value)
    {
        if (Layer == MapPaintLayer.Terrain) data.groundLayer[cell.x, cell.y] = (byte)value;
        else if (Layer == MapPaintLayer.Texture) data.textureLayer[cell.x, cell.y] = value;
        else data.objectLayer[cell.x, cell.y] = value;
    }
}
