using System;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class UnitHeightEditAction : IMapEditAction
{
    private readonly UnitPlacement[] _entries;
    private readonly float[] _before;
    private readonly float[] _after;
    private readonly Action _refresh;

    public UnitHeightEditAction(UnitPlacement[] entries, float[] before, float[] after, Action refresh)
    {
        _entries = entries;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name => "单位 Z";

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(float[] heights)
    {
        for (int index = 0; index < _entries.Length; index++)
        {
            _entries[index].Z = heights[index];
        }
        _refresh?.Invoke();
    }
}