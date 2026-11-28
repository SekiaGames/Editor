using System;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Edit;

namespace WorldEdit.Edit;

public sealed class UnitPlacementEditAction : IMapEditAction
{
    private readonly W3oUnits _units;
    private readonly UnitPlacement _entry;
    private readonly int _index;
    private readonly bool _isAdd;
    private readonly Action _refresh;

    public UnitPlacementEditAction(W3oUnits units, UnitPlacement entry, int index, bool isAdd, Action refresh)
    {
        _units = units;
        _entry = entry;
        _index = index;
        _isAdd = isAdd;
        _refresh = refresh;
    }

    public string Name => _isAdd ? "放置单位" : "删除单位";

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
        if (_units == null)
        {
            return;
        }

        bool present = _units.Entries.Contains(_entry);
        if (add && !present)
        {
            _units.Entries.Insert(Math.Clamp(_index, 0, _units.Entries.Count), _entry);
        }
        else if (!add && present)
        {
            _units.Entries.Remove(_entry);
        }

        _refresh?.Invoke();
    }
}