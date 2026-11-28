using Godot;
using System;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class PathingEditAction : IMapEditAction
{
    private readonly W3mPathing _pathing;
    private readonly int _originX;
    private readonly int _originY;
    private readonly int _width;
    private readonly int _height;
    private readonly byte[] _before;
    private readonly byte[] _after;
    private readonly Action _refresh;

    public PathingEditAction(W3mPathing pathing, Rect2I cells, byte[] before, byte[] after, Action refresh)
    {
        _pathing = pathing;
        _originX = cells.Position.X;
        _originY = cells.Position.Y;
        _width = cells.Size.X;
        _height = cells.Size.Y;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name { get; init; } = "寻路同步";

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(byte[] cells)
    {
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                _pathing.SetCell(_originX + x, _originY + y, cells[y * _width + x]);
            }
        }
        _refresh?.Invoke();
    }
}
