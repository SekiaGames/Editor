using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class TerrainEditAction : IMapEditAction
{
    private readonly W3eTerrain _terrain;
    private readonly int _originX;
    private readonly int _originY;
    private readonly int _width;
    private readonly int _height;
    private readonly W3eTerrain.Corner[] _before;
    private readonly W3eTerrain.Corner[] _after;
    private readonly Rect2I _tileArea;
    private readonly Action<Rect2I> _refresh;

    public string Name { get; }

    public Rect2I TileArea => _tileArea;

    public TerrainEditAction(W3eTerrain terrain, IReadOnlyDictionary<int, W3eTerrain.Corner> beforeCorners,
        string name, Action<Rect2I> refresh)
    {
        _terrain = terrain;
        Name = name;
        _refresh = refresh;

        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        foreach (int index in beforeCorners.Keys)
        {
            int x = index % terrain.Width;
            int y = index / terrain.Width;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        _originX = minX;
        _originY = minY;
        _width = maxX - minX + 1;
        _height = maxY - minY + 1;
        _before = new W3eTerrain.Corner[_width * _height];
        _after = new W3eTerrain.Corner[_width * _height];

        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                int index = (_originY + y) * terrain.Width + _originX + x;
                _before[y * _width + x] = beforeCorners.TryGetValue(index, out W3eTerrain.Corner corner)
                    ? corner
                    : terrain.Corners[index];
                _after[y * _width + x] = terrain.Corners[index];
            }
        }

        _tileArea = new Rect2I(_originX - 1, _originY - 1, _width + 1, _height + 1);
    }

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(W3eTerrain.Corner[] corners)
    {
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                _terrain.SetCorner(_originX + x, _originY + y, corners[y * _width + x]);
            }
        }
        _refresh?.Invoke(_tileArea);
    }
}