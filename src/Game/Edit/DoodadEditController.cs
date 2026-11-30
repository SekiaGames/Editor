using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public enum DoodadVisibility
{
    InvisibleNonSolid = 0,
    VisibleNonSolid = 1,
    VisibleSolid = 2,
}

public enum DoodadGroupHeight
{
    Minimum,
    Average,
    Maximum,
}

public sealed class DoodadEditController
{
    private const float Pi = MathF.PI;

    private readonly MapDocument _document;
    private readonly ViewportPanel _view;
    private readonly Random _random = new();

    private readonly List<DoodadPlacement> _selection = new();
    private List<(DoodadPlacement Entry, int Index)> _stroke;
    private (int X, int Y)? _strokeKey;

    private bool _dragging;
    private DoodadPlacement[] _dragEntries;
    private DoodadState[] _dragBefore;
    private Vector2 _dragLast;

    private bool _placing;
    private Vector3? _pendingPlace;
    private readonly List<DoodadPlacement> _clipboard = new();

    public DoodadEditController(MapDocument document, ViewportPanel view)
    {
        _document = document;
        _view = view;
        _document.History.Changed += OnHistoryChanged;
    }

    public event Action Changed;
    public event Action SelectionChanged;
    public event Action BrushChanged;

    public W3oDoodads Doodads => _document.Doodads;

    public MapDocument Document => _document;

    public W3eTerrain Terrain => _document.Terrain;

    public MapEditHistory History => _document.History;

    public bool RandomRotation { get; set; } = true;

    public bool RandomScale { get; set; } = true;

    public bool RandomVariation { get; set; } = true;

    public bool LockHeight { get; set; }

    public DoodadVisibility Visibility { get; set; } = DoodadVisibility.VisibleSolid;

    public string SelectedId { get; private set; } = "";

    public DoodadDefinition Definition { get; private set; }

    public DoodadPathingMask Mask { get; private set; }

    public int Variation { get; private set; }

    public float Angle { get; private set; }

    public float UniformScale { get; private set; } = 1f;

    public HashSet<int> EnabledVariations { get; } = new();

    public IReadOnlyList<DoodadPlacement> Selection => _selection;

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
                PushBrushPreview();
            }
            else
            {
                _view.HideDoodadBrushPreview();
                ClearSelection();
            }
        }
    }

    public void Detach()
    {
        _document.History.Changed -= OnHistoryChanged;
        _view.HideDoodadBrushPreview();
        _selection.Clear();
        _stroke = null;
    }

    private bool Usable => Doodads != null && Terrain != null;

    private Vector2 MapPoint(Vector3 world)
    {
        return new Vector2(-world.X, world.Z);
    }

    private Vector2 MapTiles(Vector3 world)
    {
        return MapPoint(world) / MapWorldBuilder.CellSize;
    }

    private Vector3 WorldPoint(Vector2 map)
    {
        return new Vector3(-map.X, 0f, map.Y);
    }

    private float GroundHeight(Vector2 map)
    {
        Vector3 world = WorldPoint(map);
        return MapWorldBuilder.HeightAt(Terrain, world.X, world.Z);
    }

    private float GroundHeightTiles(Vector2 tiles)
    {
        return GroundHeight(tiles * MapWorldBuilder.CellSize);
    }

    private void PushBrushPreview()
    {
        if (_placing && Definition != null)
        {
            _view.SetDoodadBrushPreview(Definition, Mask, Angle);
            _view.SetDoodadBrushModel(SelectedId, (uint)Variation, Angle, UniformScale);
        }
        else
        {
            _view.HideDoodadBrushPreview();
        }
    }

    public void Deselect()
    {
        SelectedId = "";
        Definition = null;
        Mask = null;
        CancelPendingPlace();
        _view?.HideDoodadBrushPreview();
        Changed?.Invoke();
    }

    public void SelectDoodad(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        DoodadDefinition definition = DoodadMeshLibrary.Describe(id);
        if (definition == null)
        {
            GD.PushWarning($"[DOODAD] 调色板找不到 {id}");
            return;
        }

        SelectedId = id;
        Definition = definition;
        Mask = DoodadPathingMasks.For(definition);
        EnabledVariations.Clear();
        for (int variation = 0; variation < Math.Max(1, definition.Variations); variation++)
        {
            EnabledVariations.Add(variation);
        }
        Variation = PickVariation();
        Angle = DoodadFootprintRules.AcceptableAngle(definition, Mask, 0f);
        if (RandomRotation)
        {
            Angle = DoodadFootprintRules.RandomAngle(definition, Mask, _random);
        }
        UniformScale = DoodadFootprintRules.ClampScale(definition, 1f);
        if (RandomScale)
        {
            UniformScale = DoodadFootprintRules.RandomScale(definition, _random);
        }
        ClearSelection();
        PushBrushPreview();
        BrushChanged?.Invoke();
    }

    public void SetVariationEnabled(int variation, bool enabled)
    {
        if (enabled)
        {
            EnabledVariations.Add(variation);
        }
        else
        {
            EnabledVariations.Remove(variation);
        }
        if (!EnabledVariations.Contains(Variation))
        {
            Variation = PickVariation();
        }
        BrushChanged?.Invoke();
    }

    public void SetRandomRotation(bool value)
    {
        RandomRotation = value;
        if (value)
        {
            Angle = DoodadFootprintRules.RandomAngle(Definition, Mask, _random);
        }
        PushBrushPreview();
        BrushChanged?.Invoke();
    }

    public void SetRandomScale(bool value)
    {
        RandomScale = value;
        if (value)
        {
            UniformScale = DoodadFootprintRules.RandomScale(Definition, _random);
        }
        else
        {
            UniformScale = DoodadFootprintRules.ClampScale(Definition, UniformScale);
        }
        BrushChanged?.Invoke();
    }

    public void SetRandomVariation(bool value)
    {
        RandomVariation = value;
        if (value)
        {
            Variation = PickVariation();
        }
        BrushChanged?.Invoke();
    }

    public void SetLockHeight(bool value)
    {
        LockHeight = value;
        BrushChanged?.Invoke();
    }

    public void SetVisibility(DoodadVisibility visibility)
    {
        Visibility = visibility;
        BrushChanged?.Invoke();
    }

    private int PickVariation()
    {
        int count = Math.Max(1, Definition?.Variations ?? 1);
        if (EnabledVariations.Count == 0)
        {
            return 0;
        }

        var enabled = new List<int>(EnabledVariations.Count);
        foreach (int variation in EnabledVariations)
        {
            if (variation >= 0 && variation < count)
            {
                enabled.Add(variation);
            }
        }
        return enabled.Count == 0 ? 0 : enabled[_random.Next(enabled.Count)];
    }

    public bool IsDraggingSelection => _dragging;

    public void ApplyRectSelection(IReadOnlyList<DoodadPlacement> entries, bool additive)
    {
        if (!Usable)
        {
            return;
        }
        if (!additive)
        {
            _selection.Clear();
        }
        if (entries != null)
        {
            foreach (DoodadPlacement entry in entries)
            {
                if (entry != null && !_selection.Contains(entry))
                {
                    _selection.Add(entry);
                }
            }
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
        Changed?.Invoke();
    }

    public void ApplySelection(DoodadPlacement entry, bool toggle, bool beginDrag, Vector3 world)
    {
        if (entry == null || !Usable)
        {
            return;
        }
        if (toggle)
        {
            ToggleSelection(entry);
            return;
        }
        if (!_selection.Contains(entry))
        {
            _selection.Clear();
            _selection.Add(entry);
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
        Changed?.Invoke();
        if (beginDrag)
        {
            BeginDrag(MapTiles(world));
        }
    }

    public bool Press(Vector3 world, bool shift, bool ctrl, Vector2? screenPick = null)
    {
        if (!_placing || !Usable)
        {
            return false;
        }

        if (Definition == null && SelectionPress(world, shift, ctrl, screenPick))
        {
            return true;
        }

        _pendingPlace = world;
        return false;
    }

    public void CancelPendingPlace()
    {
        _pendingPlace = null;
    }

    public bool SelectInRect(Rect2 screenRect, bool additive)
    {
        if (!Usable)
        {
            return false;
        }
        var hits = _view.PickDoodadsInRect(screenRect);
        if (!additive)
        {
            _selection.Clear();
        }
        foreach (DoodadPlacement entry in hits)
        {
            if (!_selection.Contains(entry))
            {
                _selection.Add(entry);
            }
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
        Changed?.Invoke();
        return hits.Count > 0;
    }

    public bool Drag(Vector3 world, bool shift, bool ctrl)
    {
        if (!Usable)
        {
            return false;
        }

        if (_stroke != null)
        {
            PlaceOne(world);
            return true;
        }

        if (_dragging)
        {
            if (ctrl)
            {
                RotateSelection(world);
            }
            else
            {
                MoveSelection(world);
            }
            return true;
        }

        return false;
    }

    public void Release()
    {
        if (_stroke != null)
        {
            EndStroke();
        }
        if (_dragging)
        {
            EndDrag();
        }
        if (_pendingPlace.HasValue && _placing)
        {
            Vector3 world = _pendingPlace.Value;
            _pendingPlace = null;
            if (!Input.IsKeyPressed(Key.Shift))
            {
                ClearSelection();
            }
            BeginStroke();
            PlaceOne(world);
            EndStroke();
        }
        _pendingPlace = null;
    }

    private void BeginStroke()
    {
        _stroke = new List<(DoodadPlacement, int)>();
        _strokeKey = null;
    }

    private void EndStroke()
    {
        List<(DoodadPlacement Entry, int Index)> stroke = _stroke;
        _stroke = null;
        _strokeKey = null;
        if (stroke != null && stroke.Count > 0)
        {
            History.Push(new DoodadPlacementEditAction(Doodads, stroke, true, RefreshNodes));
        }
        Changed?.Invoke();
    }

    private void PlaceOne(Vector3 world)
    {
        if (Definition == null || Terrain == null)
        {
            return;
        }

        Vector2 tiles = MapTiles(world);
        Vector2 snapped = DoodadFootprintRules.AcceptablePosition(tiles, Mask, Angle);
        float angle = DoodadFootprintRules.AcceptableAngle(Definition, Mask, Angle);
        snapped = DoodadFootprintRules.AcceptablePosition(snapped, Mask, angle);

        (int X, int Y) key = ((int)MathF.Round(snapped.X * 2f), (int)MathF.Round(snapped.Y * 2f));
        if (_strokeKey.HasValue && _strokeKey.Value == key)
        {
            return;
        }

        float limitX = Math.Max(0, Terrain.Width - 1);
        float limitY = Math.Max(0, Terrain.Height - 1);
        if (snapped.X < 0f || snapped.Y < 0f || snapped.X > limitX || snapped.Y > limitY)
        {
            return;
        }

        Vector2 map = snapped * MapWorldBuilder.CellSize;

        W3oDoodads doodads = _document.EnsureDoodads();
        if (doodads == null)
        {
            return;
        }

        float scale = DoodadFootprintRules.ClampScale(Definition, UniformScale);
        var entry = new DoodadPlacement
        {
            Id = SelectedId,
            Variation = (uint)Variation,
            X = map.X + Terrain.OffsetX,
            Y = map.Y + Terrain.OffsetY,
            Z = GroundHeight(map),
            Angle = angle,
            ScaleX = scale,
            ScaleY = scale,
            ScaleZ = scale,
            Flags = (byte)Visibility,
            Life = 100,
            ItemTablePointer = -1,
            ItemSetCount = 0,
            CreationNumber = NextCreationNumber(doodads),
        };

        int index = doodads.Entries.Count;
        doodads.Entries.Add(entry);
        _view.AddDoodad(entry);
        _stroke.Add((entry, index));
        _strokeKey = key;

        if (RandomVariation)
        {
            Variation = PickVariation();
        }
        if (RandomRotation)
        {
            Angle = DoodadFootprintRules.RandomAngle(Definition, Mask, _random);
        }
        if (RandomScale)
        {
            UniformScale = DoodadFootprintRules.RandomScale(Definition, _random);
        }

        PushBrushPreview();
        BrushChanged?.Invoke();
        Changed?.Invoke();
    }

    private bool SelectionPress(Vector3 world, bool shift, bool ctrl, Vector2? screenPick)
    {
        bool toggle = shift || ctrl;
        bool hit = screenPick.HasValue
            ? _view.PickDoodad(screenPick.Value, out DoodadPlacement entry)
            : _view.PickDoodadUnderMouse(out entry);
        if (!hit)
        {
            if (!toggle)
            {
                ClearSelection();
            }
            return false;
        }

        if (toggle)
        {
            ToggleSelection(entry);
            return true;
        }

        if (!_selection.Contains(entry))
        {
            _selection.Clear();
            _selection.Add(entry);
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
        BeginDrag(MapTiles(world));
        return true;
    }

    private void BeginDrag(Vector2 map)
    {
        _dragging = true;
        _dragEntries = _selection.ToArray();
        _dragBefore = new DoodadState[_dragEntries.Length];
        for (int index = 0; index < _dragEntries.Length; index++)
        {
            _dragBefore[index] = DoodadState.Capture(_dragEntries[index]);
        }
        _dragLast = map;
    }

    private void MoveSelection(Vector3 world)
    {
        if (_selection.Count == 0)
        {
            return;
        }

        Vector2 map = MapTiles(world);
        bool free = true;
        foreach (DoodadPlacement entry in _selection)
        {
            if (MaskOf(entry) != null)
            {
                free = false;
                break;
            }
        }

        Vector2 delta = free ? map - _dragLast : SnapCentered(map) - SnapCentered(_dragLast);
        if (!free && MathF.Abs(delta.X) < 0.0001f && MathF.Abs(delta.Y) < 0.0001f)
        {
            return;
        }
        _dragLast = map;

        float cell = MapWorldBuilder.CellSize;
        foreach (DoodadPlacement entry in _selection)
        {
            entry.X += delta.X * cell;
            entry.Y += delta.Y * cell;
            if (!LockHeight)
            {
                entry.Z = GroundHeight(new Vector2(entry.X - Terrain.OffsetX, entry.Y - Terrain.OffsetY));
            }
            _view.UpdateDoodad(entry);
        }
        Changed?.Invoke();
        SelectionChanged?.Invoke();
    }

    private void RotateSelection(Vector3 world)
    {
        if (_selection.Count == 0)
        {
            return;
        }

        Vector2 map = MapTiles(world);
        float cell = MapWorldBuilder.CellSize;
        foreach (DoodadPlacement entry in _selection)
        {
            Vector2 entryTiles = new((entry.X - Terrain.OffsetX) / cell, (entry.Y - Terrain.OffsetY) / cell);
            float target = MathF.Atan2(map.Y - entryTiles.Y, map.X - entryTiles.X);
            if (target < 0f)
            {
                target += Pi * 2f;
            }
            DoodadDefinition definition = DoodadMeshLibrary.Describe(entry.Id);
            DoodadPathingMask mask = MaskOf(entry);
            entry.Angle = DoodadFootprintRules.AcceptableAngle(definition, mask, target);
            Vector2 position = DoodadFootprintRules.AcceptablePosition(entryTiles, mask, entry.Angle);
            entry.X = position.X * cell + Terrain.OffsetX;
            entry.Y = position.Y * cell + Terrain.OffsetY;
            if (!LockHeight)
            {
                entry.Z = GroundHeightTiles(position);
            }
            _view.UpdateDoodad(entry);
        }
        Changed?.Invoke();
        SelectionChanged?.Invoke();
    }

    private void EndDrag()
    {
        _dragging = false;
        DoodadPlacement[] entries = _dragEntries;
        DoodadState[] before = _dragBefore;
        _dragEntries = null;
        _dragBefore = null;
        if (entries == null || entries.Length == 0)
        {
            return;
        }

        var after = new DoodadState[entries.Length];
        bool changed = false;
        for (int index = 0; index < entries.Length; index++)
        {
            after[index] = DoodadState.Capture(entries[index]);
            changed |= !after[index].Equals(before[index]);
        }
        if (!changed)
        {
            return;
        }

        History.Push(new DoodadStateEditAction(entries, before, after, RefreshNodes) { Name = "装饰物变换" });
    }

    private static Vector2 SnapCentered(Vector2 point)
    {
        return new Vector2(
            RoundHalf(point.X * 2f + 0.5f) * 0.5f - 0.25f,
            RoundHalf(point.Y * 2f + 0.5f) * 0.5f - 0.25f);
    }

    private static float RoundHalf(float value)
    {
        return value >= 0f ? MathF.Floor(value + 0.5f) : MathF.Ceiling(value - 0.5f);
    }

    private DoodadPathingMask MaskOf(DoodadPlacement entry)
    {
        return DoodadPathingMasks.For(DoodadMeshLibrary.Describe(entry.Id));
    }

    private static int NextCreationNumber(W3oDoodads doodads)
    {
        int max = 0;
        foreach (DoodadPlacement entry in doodads.Entries)
        {
            max = Math.Max(max, entry.CreationNumber);
        }
        return max + 1;
    }

    public bool RotateSelectionByDegrees(float degrees)
    {
        if (_selection.Count == 0 || Terrain == null)
        {
            return false;
        }

        float cell = MapWorldBuilder.CellSize;
        DoodadPlacement[] entries = _selection.ToArray();
        var before = new DoodadState[entries.Length];
        for (int index = 0; index < entries.Length; index++)
        {
            before[index] = DoodadState.Capture(entries[index]);
        }

        foreach (DoodadPlacement entry in entries)
        {
            Vector2 entryTiles = new((entry.X - Terrain.OffsetX) / cell, (entry.Y - Terrain.OffsetY) / cell);
            DoodadDefinition definition = DoodadMeshLibrary.Describe(entry.Id);
            DoodadPathingMask mask = MaskOf(entry);
            float from = entry.Angle;
            entry.Angle = DoodadFootprintRules.AcceptableAngle(definition, mask, from + Mathf.DegToRad(degrees));
            if (Mathf.Abs(entry.Angle - from) < 0.0001f)
            {
                float quarter = MathF.Sign(degrees) * MathF.PI * 0.5f;
                entry.Angle = DoodadFootprintRules.AcceptableAngle(definition, mask, from + quarter);
            }
            Vector2 position = DoodadFootprintRules.AcceptablePosition(entryTiles, mask, entry.Angle);
            entry.X = position.X * cell + Terrain.OffsetX;
            entry.Y = position.Y * cell + Terrain.OffsetY;
            if (!LockHeight)
            {
                entry.Z = GroundHeightTiles(position);
            }
            _view.UpdateDoodad(entry);
        }

        var after = new DoodadState[entries.Length];
        for (int index = 0; index < entries.Length; index++)
        {
            after[index] = DoodadState.Capture(entries[index]);
        }

        History.Push(new DoodadStateEditAction(entries, before, after, RefreshNodes) { Name = "旋转装饰物" });
        Changed?.Invoke();
        SelectionChanged?.Invoke();
        return true;
    }

    public int CopySelection()
    {
        _clipboard.Clear();
        foreach (DoodadPlacement entry in _selection)
        {
            _clipboard.Add(entry.Clone());
        }
        return _clipboard.Count;
    }

    public int ClipboardCount => _clipboard.Count;

    public bool PasteClipboard()
    {
        if (_clipboard.Count == 0)
        {
            return false;
        }
        W3oDoodads doodads = _document.EnsureDoodads();
        if (doodads == null)
        {
            return false;
        }

        float offset = MapWorldBuilder.CellSize;
        var added = new List<(DoodadPlacement Entry, int Index)>(_clipboard.Count);
        var pasted = new List<DoodadPlacement>(_clipboard.Count);
        foreach (DoodadPlacement source in _clipboard)
        {
            DoodadPlacement entry = source.Clone();
            entry.X += offset;
            entry.Y += offset;
            entry.CreationNumber = NextCreationNumber(doodads);
            int index = doodads.Entries.Count;
            doodads.Entries.Add(entry);
            _view.AddDoodad(entry);
            added.Add((entry, index));
            pasted.Add(entry);
        }

        _selection.Clear();
        _selection.AddRange(pasted);
        UpdateSelectionRings();
        History.Push(new DoodadPlacementEditAction(doodads, added, true, RefreshNodes));
        SelectionChanged?.Invoke();
        Changed?.Invoke();
        return true;
    }

    private void ToggleSelection(DoodadPlacement entry)
    {
        if (!_selection.Remove(entry))
        {
            _selection.Add(entry);
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
    }

    public void ClearSelection()
    {
        if (_selection.Count == 0)
        {
            return;
        }
        _selection.Clear();
        _view.HideDoodadSelection();
        SelectionChanged?.Invoke();
    }

    public void SelectOnly(IEnumerable<DoodadPlacement> entries)
    {
        _selection.Clear();
        if (entries != null)
        {
            foreach (DoodadPlacement entry in entries)
            {
                if (entry != null)
                {
                    _selection.Add(entry);
                }
            }
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
    }

    public void SelectAll()
    {
        if (Doodads == null)
        {
            return;
        }
        _selection.Clear();
        foreach (DoodadPlacement entry in Doodads.Entries)
        {
            _selection.Add(entry);
        }
        UpdateSelectionRings();
        SelectionChanged?.Invoke();
    }

    private void UpdateSelectionRings()
    {
        _view.ShowDoodadSelection(_selection);
    }

    public bool DeleteSelection()
    {
        if (_selection.Count == 0 || Doodads == null)
        {
            return false;
        }

        var removed = new List<(DoodadPlacement Entry, int Index)>(_selection.Count);
        foreach (DoodadPlacement entry in _selection)
        {
            int index = Doodads.Entries.IndexOf(entry);
            if (index < 0)
            {
                continue;
            }
            removed.Add((entry, index));
            Doodads.Entries.RemoveAt(index);
            _view.RemoveDoodad(entry);
        }

        _selection.Clear();
        _view.HideDoodadSelection();
        SelectionChanged?.Invoke();
        Changed?.Invoke();
        if (removed.Count > 0)
        {
            History.Push(new DoodadPlacementEditAction(Doodads, removed, false, RefreshNodes));
            return true;
        }
        return false;
    }

    public void SetSelectionScaleComponent(int component, float value)
    {
        RunState("装饰物缩放", entry =>
        {
            DoodadDefinition definition = DoodadMeshLibrary.Describe(entry.Id);
            float scale = DoodadFootprintRules.ClampScale(definition, value);
            if (definition != null && definition.IsDestructable)
            {
                entry.ScaleX = scale;
                entry.ScaleY = scale;
                entry.ScaleZ = scale;
                return;
            }
            switch (component)
            {
                case 0:
                    entry.ScaleX = scale;
                    break;
                case 1:
                    entry.ScaleY = scale;
                    break;
                default:
                    entry.ScaleZ = scale;
                    break;
            }
        });
    }

    public void SetSelectionAngleDegrees(float degrees)
    {
        RunState("装饰物旋转", entry =>
        {
            DoodadDefinition definition = DoodadMeshLibrary.Describe(entry.Id);
            DoodadPathingMask mask = MaskOf(entry);
            entry.Angle = DoodadFootprintRules.AcceptableAngle(definition, mask, degrees * Pi / 180f);
            Vector2 tiles = new(entry.X / MapWorldBuilder.CellSize, entry.Y / MapWorldBuilder.CellSize);
            Vector2 position = DoodadFootprintRules.AcceptablePosition(tiles, mask, entry.Angle);
            entry.X = position.X * MapWorldBuilder.CellSize;
            entry.Y = position.Y * MapWorldBuilder.CellSize;
        });
    }

    public void SetSelectionAbsoluteHeight(float height)
    {
        RunState("装饰物高度", entry => entry.Z = height);
    }

    public void SetSelectionRelativeHeight(float height)
    {
        RunState("装饰物高度", entry => entry.Z = GroundHeight(new Vector2(entry.X - Terrain.OffsetX, entry.Y - Terrain.OffsetY)) + height);
    }

    public void SetGroupHeight(DoodadGroupHeight mode)
    {
        if (_selection.Count == 0)
        {
            return;
        }

        float value = mode switch
        {
            DoodadGroupHeight.Minimum => SelectionHeight(true),
            DoodadGroupHeight.Maximum => SelectionHeight(false),
            _ => SelectionHeightAverage(),
        };
        SetSelectionAbsoluteHeight(value);
    }

    private float SelectionHeight(bool minimum)
    {
        float result = minimum ? float.MaxValue : float.MinValue;
        foreach (DoodadPlacement entry in _selection)
        {
            result = minimum ? MathF.Min(result, entry.Z) : MathF.Max(result, entry.Z);
        }
        return result;
    }

    private float SelectionHeightAverage()
    {
        float total = 0f;
        foreach (DoodadPlacement entry in _selection)
        {
            total += entry.Z;
        }
        return total / _selection.Count;
    }

    public void NudgeSelectionScaleZ(float delta)
    {
        if (_selection.Count == 0)
        {
            return;
        }
        float baseValue = _selection[0].ScaleZ;
        SetSelectionScaleComponent(2, baseValue + delta);
    }

    public void NudgeSelectionHeight(float delta)
    {
        RunState("装饰物高度", entry => entry.Z += delta);
    }

    private void RunState(string name, Action<DoodadPlacement> mutate)
    {
        if (_selection.Count == 0)
        {
            return;
        }

        DoodadPlacement[] entries = _selection.ToArray();
        var before = new DoodadState[entries.Length];
        for (int index = 0; index < entries.Length; index++)
        {
            before[index] = DoodadState.Capture(entries[index]);
        }

        foreach (DoodadPlacement entry in entries)
        {
            mutate(entry);
            _view.UpdateDoodad(entry);
        }

        var after = new DoodadState[entries.Length];
        for (int index = 0; index < entries.Length; index++)
        {
            after[index] = DoodadState.Capture(entries[index]);
        }

        History.Push(new DoodadStateEditAction(entries, before, after, RefreshNodes) { Name = name });
        Changed?.Invoke();
        SelectionChanged?.Invoke();
    }

    public float SelectionRelativeHeight()
    {
        if (_selection.Count == 0)
        {
            return 0f;
        }
        DoodadPlacement entry = _selection[0];
        return entry.Z - GroundHeight(new Vector2(entry.X - Terrain.OffsetX, entry.Y - Terrain.OffsetY));
    }

    public string SelectionName()
    {
        if (_selection.Count == 0)
        {
            return "";
        }
        if (_selection.Count > 1)
        {
            return "多种";
        }
        return DoodadMeshLibrary.Describe(_selection[0].Id)?.Name ?? _selection[0].Id;
    }

    public DoodadPlacement FirstSelection => _selection.Count > 0 ? _selection[0] : null;

    private void RefreshNodes()
    {
        if (Doodads == null)
        {
            return;
        }

        var live = new HashSet<DoodadPlacement>(Doodads.Entries);
        var stale = new List<DoodadPlacement>();
        foreach (DoodadPlacement entry in _view.DoodadEntries)
        {
            if (!live.Contains(entry))
            {
                stale.Add(entry);
            }
        }
        foreach (DoodadPlacement entry in stale)
        {
            _view.RemoveDoodad(entry);
        }
        foreach (DoodadPlacement entry in Doodads.Entries)
        {
            _view.AddDoodad(entry);
            _view.UpdateDoodad(entry);
        }

        UpdateSelectionRings();
        Changed?.Invoke();
        SelectionChanged?.Invoke();
    }

    private void OnHistoryChanged()
    {
        bool removed = false;
        for (int index = _selection.Count - 1; index >= 0; index--)
        {
            if (Doodads == null || !Doodads.Entries.Contains(_selection[index]))
            {
                _selection.RemoveAt(index);
                removed = true;
            }
        }
        if (removed)
        {
            UpdateSelectionRings();
            SelectionChanged?.Invoke();
        }
        Changed?.Invoke();
    }
}