using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.Edit;

public sealed class RegionEditController
{
    private static readonly byte[][] PresetColors =
    {
        new byte[] { 84, 84, 177, 255 },
        new byte[] { 86, 122, 185, 255 },
        new byte[] { 84, 157, 181, 255 },
        new byte[] { 90, 158, 122, 255 },
        new byte[] { 146, 158, 84, 255 },
        new byte[] { 168, 122, 84, 255 },
        new byte[] { 168, 98, 122, 255 },
        new byte[] { 146, 92, 164, 255 },
        new byte[] { 124, 100, 180, 255 },
        new byte[] { 138, 122, 110, 255 },
    };

    private readonly MapDocument _document;
    private readonly ViewportPanel _view;
    private W3rRegion _pending;
    private float _startMapX;
    private float _startMapY;
    private bool _dragging;

    public RegionEditController(MapDocument document, ViewportPanel view)
    {
        _document = document;
        _view = view;
        _document.EnsureRegions();
        Refresh();
    }

    public event Action Changed;
    public event Action SelectionChanged;

    public MapDocument Document => _document;

    public W3rRegions Regions => _document.Regions;

    public W3rRegion Selected { get; private set; }

    public bool Placing { get; set; } = true;

    public void Detach()
    {
        _pending = null;
        _dragging = false;
        Selected = null;
    }

    public void Refresh()
    {
        ResolveSelection();
        _view?.SetRegions(_document.Regions, Selected);
        Changed?.Invoke();
    }

    public void Select(W3rRegion region)
    {
        Selected = region;
        _view?.SetRegions(_document.Regions, Selected);
        SelectionChanged?.Invoke();
    }

    public void Press(Vector3 world)
    {
        if (!Placing || _document.Terrain == null)
        {
            return;
        }
        (_startMapX, _startMapY) = ToAbsolute(world);
        _pending = new W3rRegion
        {
            Name = _document.Regions.NextName(),
            CreationNumber = _document.Regions.NextCreationNumber(),
            ColorBgra = (byte[])PresetColors[_document.Regions.Regions.Count % PresetColors.Length].Clone(),
        };
        UpdatePending(_startMapX, _startMapY);
        _dragging = true;
        _view?.SetRegionPreview(_pending);
    }

    public void Drag(Vector3 world)
    {
        if (!_dragging || _pending == null)
        {
            return;
        }
        (float x, float y) = ToAbsolute(world);
        UpdatePending(x, y);
        _view?.SetRegionPreview(_pending);
    }

    public void Release()
    {
        if (!_dragging)
        {
            return;
        }
        _dragging = false;
        _view?.SetRegionPreview(null);
        W3rRegion region = _pending;
        _pending = null;
        if (region == null)
        {
            return;
        }
        region.Normalize();
        if (region.Right - region.Left < 32f || region.Top - region.Bottom < 32f)
        {
            return;
        }
        List<W3rRegion> before = Snapshot();
        _document.Regions.Regions.Add(region);
        List<W3rRegion> after = Snapshot();
        Push("新建区域", before, after);
        Selected = region;
        Refresh();
        SelectionChanged?.Invoke();
    }

    public void CancelPlace()
    {
        _pending = null;
        _dragging = false;
        _view?.SetRegionPreview(null);
    }

    public bool DeleteSelected()
    {
        if (Selected == null)
        {
            return false;
        }
        List<W3rRegion> before = Snapshot();
        if (!_document.Regions.Regions.Remove(Selected))
        {
            return false;
        }
        List<W3rRegion> after = Snapshot();
        Selected = null;
        Push("删除区域", before, after);
        Refresh();
        SelectionChanged?.Invoke();
        return true;
    }

    public void SetName(W3rRegion region, string name)
    {
        if (region == null || region.Name == name)
        {
            return;
        }
        List<W3rRegion> before = Snapshot();
        region.Name = name ?? "";
        Push("重命名区域", before, Snapshot());
        Refresh();
    }

    public void SetBounds(W3rRegion region, float left, float bottom, float right, float top)
    {
        if (region == null)
        {
            return;
        }
        List<W3rRegion> before = Snapshot();
        region.Left = left;
        region.Bottom = bottom;
        region.Right = right;
        region.Top = top;
        region.Normalize();
        Push("调整区域范围", before, Snapshot());
        Refresh();
    }

    public void SetColor(W3rRegion region, byte[] bgra)
    {
        if (region == null || bgra == null || bgra.Length < 4)
        {
            return;
        }
        if (region.ColorBgra.Length >= 4
            && region.ColorBgra[0] == bgra[0] && region.ColorBgra[1] == bgra[1]
            && region.ColorBgra[2] == bgra[2])
        {
            return;
        }
        List<W3rRegion> before = Snapshot();
        region.ColorBgra = (byte[])bgra.Clone();
        Push("修改区域颜色", before, Snapshot());
        Refresh();
    }

    public void SetBlockCamera(W3rRegion region, bool block)
    {
        if (region == null || (region.BlockCamera != 0) == block)
        {
            return;
        }
        List<W3rRegion> before = Snapshot();
        region.BlockCamera = block ? 1u : 0u;
        Push("修改区域相机", before, Snapshot());
        Refresh();
    }

    private void UpdatePending(float x, float y)
    {
        _pending.Left = Math.Min(_startMapX, x);
        _pending.Right = Math.Max(_startMapX, x);
        _pending.Bottom = Math.Min(_startMapY, y);
        _pending.Top = Math.Max(_startMapY, y);
    }

    private (float X, float Y) ToAbsolute(Vector3 world)
    {
        W3eTerrain terrain = _document.Terrain;
        return (terrain.OffsetX - world.X, terrain.OffsetY + world.Z);
    }

    private List<W3rRegion> Snapshot()
    {
        var copy = new List<W3rRegion>(_document.Regions.Regions.Count);
        foreach (W3rRegion region in _document.Regions.Regions)
        {
            copy.Add(region.Clone());
        }
        return copy;
    }

    private void Push(string name, List<W3rRegion> before, List<W3rRegion> after)
    {
        _document.History.Push(new RegionEditAction(_document.Regions, before, after, Refresh) { Name = name });
    }

    private void ResolveSelection()
    {
        if (Selected == null)
        {
            return;
        }
        foreach (W3rRegion region in _document.Regions.Regions)
        {
            if (ReferenceEquals(region, Selected))
            {
                return;
            }
        }
        foreach (W3rRegion region in _document.Regions.Regions)
        {
            if (region.CreationNumber == Selected.CreationNumber)
            {
                Selected = region;
                return;
            }
        }
        Selected = null;
    }
}