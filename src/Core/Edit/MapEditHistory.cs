using System;
using System.Collections.Generic;

namespace WorldEdit.Core.Edit;

public interface IMapEditAction
{
    string Name { get; }
    void Undo();
    void Redo();
}

public sealed class MapEditHistory
{
    private readonly List<IMapEditAction> _undo = new();
    private readonly List<IMapEditAction> _redo = new();

    public event Action Changed;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string UndoName => CanUndo ? _undo[^1].Name : null;
    public string RedoName => CanRedo ? _redo[^1].Name : null;

    public void Push(IMapEditAction action)
    {
        if (action == null)
        {
            return;
        }
        _undo.Add(action);
        _redo.Clear();
        Changed?.Invoke();
    }

    public IMapEditAction Undo()
    {
        if (!CanUndo)
        {
            return null;
        }
        IMapEditAction action = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        action.Undo();
        _redo.Add(action);
        Changed?.Invoke();
        return action;
    }

    public IMapEditAction Redo()
    {
        if (!CanRedo)
        {
            return null;
        }
        IMapEditAction action = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        action.Redo();
        _undo.Add(action);
        Changed?.Invoke();
        return action;
    }

    public void Clear()
    {
        if (_undo.Count == 0 && _redo.Count == 0)
        {
            return;
        }
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }
}