using System;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class DoodadHeightEditAction : IMapEditAction
{
    private readonly DoodadPlacement[] _entries;
    private readonly float[] _before;
    private readonly float[] _after;
    private readonly Action _refresh;

    public DoodadHeightEditAction(DoodadPlacement[] entries, float[] before, float[] after, Action refresh)
    {
        _entries = entries;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name => "装饰物 Z";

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
