using System;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class UnitTransformEditAction : IMapEditAction
{
    public readonly record struct Pose(float X, float Y, float Z, float Angle);

    private readonly UnitPlacement _entry;
    private readonly Pose _before;
    private readonly Pose _after;
    private readonly Action _refresh;

    public UnitTransformEditAction(UnitPlacement entry, Pose before, Pose after, Action refresh)
    {
        _entry = entry;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name => "移动单位";

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(Pose pose)
    {
        if (_entry == null)
        {
            return;
        }
        _entry.X = pose.X;
        _entry.Y = pose.Y;
        _entry.Z = pose.Z;
        _entry.Angle = pose.Angle;
        _refresh?.Invoke();
    }
}