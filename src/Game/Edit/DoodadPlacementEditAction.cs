using System;
using System.Collections.Generic;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public readonly record struct DoodadState(
    float X,
    float Y,
    float Z,
    float Angle,
    float ScaleX,
    float ScaleY,
    float ScaleZ,
    byte Flags)
{
    public static DoodadState Capture(DoodadPlacement entry)
    {
        return new DoodadState(
            entry.X, entry.Y, entry.Z, entry.Angle,
            entry.ScaleX, entry.ScaleY, entry.ScaleZ, entry.Flags);
    }

    public void Apply(DoodadPlacement entry)
    {
        entry.X = X;
        entry.Y = Y;
        entry.Z = Z;
        entry.Angle = Angle;
        entry.ScaleX = ScaleX;
        entry.ScaleY = ScaleY;
        entry.ScaleZ = ScaleZ;
        entry.Flags = Flags;
    }
}

public sealed class DoodadPlacementEditAction : IMapEditAction
{
    private readonly W3oDoodads _doodads;
    private readonly List<(DoodadPlacement Entry, int Index)> _entries;
    private readonly bool _isAdd;
    private readonly Action _refresh;

    public DoodadPlacementEditAction(W3oDoodads doodads, List<(DoodadPlacement Entry, int Index)> entries, bool isAdd, Action refresh)
    {
        _doodads = doodads;
        _entries = entries;
        _isAdd = isAdd;
        _refresh = refresh;
    }

    public string Name => _isAdd ? "放置装饰物" : "删除装饰物";

    public void Undo()
    {
        Apply(!_isAdd);
    }

    public void Redo()
    {
        Apply(_isAdd);
    }

    private void Apply(bool add)
    {
        if (_doodads == null)
        {
            return;
        }

        foreach ((DoodadPlacement entry, int index) in _entries)
        {
            bool present = _doodads.Entries.Contains(entry);
            if (add && !present)
            {
                _doodads.Entries.Insert(Math.Clamp(index, 0, _doodads.Entries.Count), entry);
            }
            else if (!add && present)
            {
                _doodads.Entries.Remove(entry);
            }
        }

        _refresh?.Invoke();
    }
}

public sealed class DoodadStateEditAction : IMapEditAction
{
    private readonly DoodadPlacement[] _entries;
    private readonly DoodadState[] _before;
    private readonly DoodadState[] _after;
    private readonly Action _refresh;

    public DoodadStateEditAction(DoodadPlacement[] entries, DoodadState[] before, DoodadState[] after, Action refresh)
    {
        _entries = entries;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name { get; init; } = "装饰物变换";

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(DoodadState[] states)
    {
        for (int index = 0; index < _entries.Length && index < states.Length; index++)
        {
            states[index].Apply(_entries[index]);
        }
        _refresh?.Invoke();
    }
}