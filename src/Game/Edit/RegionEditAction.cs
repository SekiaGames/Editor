using System;
using System.Collections.Generic;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class RegionEditAction : IMapEditAction
{
    private readonly W3rRegions _regions;
    private readonly List<W3rRegion> _before;
    private readonly List<W3rRegion> _after;
    private readonly Action _refresh;

    public RegionEditAction(W3rRegions regions, List<W3rRegion> before, List<W3rRegion> after, Action refresh)
    {
        _regions = regions;
        _before = before;
        _after = after;
        _refresh = refresh;
    }

    public string Name { get; set; } = "编辑区域";

    public void Undo()
    {
        Apply(_before);
    }

    public void Redo()
    {
        Apply(_after);
    }

    private void Apply(List<W3rRegion> state)
    {
        _regions.Regions.Clear();
        foreach (W3rRegion region in state)
        {
            _regions.Regions.Add(region.Clone());
        }
        _refresh?.Invoke();
    }
}