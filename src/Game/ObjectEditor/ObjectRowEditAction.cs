using System;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.ObjectEditor;

public sealed class ObjectRowEditAction : IMapEditAction
{
    private readonly W3xObjectData _data;
    private readonly string _id;
    private readonly W3xObjectDefinition _before;
    private readonly W3xObjectDefinition _after;
    private readonly Action _refresh;

    public ObjectRowEditAction(W3xObjectData data, string id, W3xObjectDefinition before, W3xObjectDefinition after, Action refresh)
    {
        _data = data;
        _id = id;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name { get; init; } = "对象编辑";

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(W3xObjectDefinition row)
    {
        _data.RemoveRow(_id);
        if (row != null)
        {
            _data.ReplaceRow(row.Clone());
        }
        _refresh?.Invoke();
    }
}