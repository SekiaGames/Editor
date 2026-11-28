using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public enum PathingBrushOperation
{
    Replace,
    Add,
    Remove,
}

public enum PathingBrushShape
{
    Circle,
    Square,
    Diamond,
}

public sealed class PathingEditController
{
    private const byte ManagedBits = W3mPathing.Unwalkable | W3mPathing.Unflyable | W3mPathing.Unbuildable;

    private readonly MapDocument _document;
    private readonly ViewportPanel _view;
    private readonly Dictionary<int, byte> _before = new();

    private bool _stroking;
    private int _minX;
    private int _minY;
    private int _maxX;
    private int _maxY;
    private bool _placing;

    public PathingEditController(MapDocument document, ViewportPanel view)
    {
        _document = document;
        _view = view;
    }

    public event Action Changed;

    public W3mPathing Pathing => _document.Pathing;

    public W3eTerrain Terrain => _document.Terrain;

    public PathingBrushOperation Operation { get; set; } = PathingBrushOperation.Replace;

    public bool Unwalkable { get; set; } = true;

    public bool Unflyable { get; set; }

    public bool Unbuildable { get; set; }

    public int Size { get; set; } = 5;

    public PathingBrushShape Shape { get; set; } = PathingBrushShape.Circle;

    public byte Mask
    {
        get
        {
            byte mask = 0;
            if (Unwalkable)
            {
                mask |= W3mPathing.Unwalkable;
            }
            if (Unflyable)
            {
                mask |= W3mPathing.Unflyable;
            }
            if (Unbuildable)
            {
                mask |= W3mPathing.Unbuildable;
            }
            return mask;
        }
    }

    public bool Placing
    {
        get => _placing;
        set
        {
            if (_placing == value)
            {
                return;
            }
            _placing = value;
            if (_placing)
            {
                EnsurePathing();
            }
            PushPreview();
        }
    }

    public void Detach()
    {
        _before.Clear();
        _stroking = false;
        _placing = false;
        if (ValidView)
        {
            _view.HidePathingBrushPreview();
        }
    }

    public void SetKind(bool unwalkable, bool unflyable, bool unbuildable)
    {
        Unwalkable = unwalkable;
        Unflyable = unflyable;
        Unbuildable = unbuildable;
        PushPreview();
        Changed?.Invoke();
    }

    public void SetSize(int size)
    {
        Size = Math.Clamp(size, 1, 64);
        PushPreview();
        Changed?.Invoke();
    }

    public void SetShape(PathingBrushShape shape)
    {
        Shape = shape;
        PushPreview();
        Changed?.Invoke();
    }

    public void SetOperation(PathingBrushOperation operation)
    {
        Operation = operation;
        Changed?.Invoke();
    }

    public void EnsurePathing()
    {
        if (Terrain == null)
        {
            return;
        }
        if (_document.Pathing == null)
        {
            W3mPathing created = W3mPathing.ForTerrain(Terrain);
            _document.SetPathing(created);
            if (ValidView)
            {
                _view.SetPathing(created);
            }
        }
        else if (ValidView)
        {
            _view.SetPathing(_document.Pathing);
        }
    }

    public bool Press(Vector3 world)
    {
        if (!_placing || Terrain == null)
        {
            return false;
        }
        EnsurePathing();
        if (_document.Pathing == null)
        {
            return false;
        }

        if (_stroking)
        {
            Release();
        }
        _stroking = true;
        _before.Clear();
        Paint(world);
        return true;
    }

    public bool Drag(Vector3 world)
    {
        if (!_stroking)
        {
            return false;
        }
        Paint(world);
        return true;
    }

    public void Release()
    {
        if (!_stroking)
        {
            return;
        }
        _stroking = false;
        W3mPathing pathing = _document.Pathing;
        if (pathing == null || _before.Count == 0)
        {
            _before.Clear();
            return;
        }

        var area = new Rect2I(_minX, _minY, _maxX - _minX + 1, _maxY - _minY + 1);
        var before = new byte[area.Size.X * area.Size.Y];
        var after = new byte[before.Length];
        for (int y = 0; y < area.Size.Y; y++)
        {
            for (int x = 0; x < area.Size.X; x++)
            {
                int index = (area.Position.Y + y) * pathing.Width + area.Position.X + x;
                before[y * area.Size.X + x] = _before.TryGetValue(index, out byte previous)
                    ? previous
                    : pathing.Cells[index];
                after[y * area.Size.X + x] = pathing.Cells[index];
            }
        }
        _before.Clear();
        _document.History.Push(new PathingEditAction(pathing, area, before, after, RefreshOverlay) { Name = "寻路笔刷" });
        Changed?.Invoke();
    }

    private void Paint(Vector3 world)
    {
        W3mPathing pathing = _document.Pathing;
        if (pathing == null || Terrain == null)
        {
            return;
        }

        float cellSize = MapWorldBuilder.CellSize * 0.25f;
        float cellX = (Terrain.OffsetX - world.X) / cellSize;
        float cellY = (Terrain.OffsetY + world.Z) / cellSize;
        int centerX = (int)MathF.Floor(cellX + 0.5f);
        int centerY = (int)MathF.Floor(cellY + 0.5f);
        int size = Math.Clamp(Size, 1, 64);
        int half = size / 2;
        byte mask = Mask;
        bool changed = false;

        for (int localY = 0; localY < size; localY++)
        {
            int dy = localY - half;
            for (int localX = 0; localX < size; localX++)
            {
                int dx = localX - half;
                if (!Contains(dx, dy, half))
                {
                    continue;
                }

                int x = centerX + dx;
                int y = centerY + dy;
                if (x < 0 || y < 0 || x >= pathing.Width || y >= pathing.Height)
                {
                    continue;
                }

                int index = y * pathing.Width + x;
                if (!_before.ContainsKey(index))
                {
                    _before[index] = pathing.Cells[index];
                }

                byte cell = pathing.Cells[index];
                switch (Operation)
                {
                    case PathingBrushOperation.Replace:
                        cell = (byte)((cell & ~ManagedBits) | mask);
                        break;
                    case PathingBrushOperation.Add:
                        cell |= mask;
                        break;
                    case PathingBrushOperation.Remove:
                        cell = (byte)(cell & ~mask);
                        break;
                }
                pathing.Cells[index] = cell;
                changed = true;

                if (_before.Count == 1)
                {
                    _minX = x;
                    _maxX = x;
                    _minY = y;
                    _maxY = y;
                }
                else
                {
                    _minX = Math.Min(_minX, x);
                    _minY = Math.Min(_minY, y);
                    _maxX = Math.Max(_maxX, x);
                    _maxY = Math.Max(_maxY, y);
                }
            }
        }

        if (changed)
        {
            RefreshOverlay();
            Changed?.Invoke();
        }
    }

    private bool Contains(int dx, int dy, int half)
    {
        return Shape switch
        {
            PathingBrushShape.Square => true,
            PathingBrushShape.Diamond => Math.Abs(dx) + Math.Abs(dy) <= half,
            _ => dx * dx + dy * dy <= half * half,
        };
    }

    private void RefreshOverlay()
    {
        if (ValidView)
        {
            _view.RefreshPathingTexture();
        }
    }

    private void PushPreview()
    {
        if (ValidView)
        {
            _view.SetPathingBrushPreview(_placing, Size, Shape, Mask);
        }
    }

    private bool ValidView => _view != null && GodotObject.IsInstanceValid(_view);
}