using System.Collections.Generic;

namespace WorldEdit.Core.Edit;

public sealed class CompositeEditAction : IMapEditAction
{
    private readonly List<IMapEditAction> _actions;

    public CompositeEditAction(string name, IEnumerable<IMapEditAction> actions)
    {
        Name = name;
        _actions = new List<IMapEditAction>();
        foreach (IMapEditAction action in actions)
        {
            if (action != null)
            {
                _actions.Add(action);
            }
        }
    }

    public string Name { get; }

    public int Count => _actions.Count;

    public void Undo()
    {
        for (int index = _actions.Count - 1; index >= 0; index--)
        {
            _actions[index].Undo();
        }
    }

    public void Redo()
    {
        for (int index = 0; index < _actions.Count; index++)
        {
            _actions[index].Redo();
        }
    }
}
