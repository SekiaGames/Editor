using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public sealed class UnitEditController
{
    private readonly MapDocument _document;
    private readonly ViewportPanel _view;
    private readonly List<UnitPlacement> _selection = new();
    private UnitPlacement _selected;
    private Vector3? _pendingPlace;
    private UnitPlacement _dragEntry;
    private UnitTransformEditAction.Pose _dragBefore;
    private bool _dragRotating;
    private bool _dragMoved;

    public UnitEditController(MapDocument document, ViewportPanel view)
    {
        _document = document;
        _view = view;
        _document.History.Changed += OnHistoryChanged;
    }

    public event Action Changed;

    public W3oUnits Units => _document.Units;

    public W3eTerrain Terrain => _document.Terrain;

    public MapDocument Document => _document;

    public MapEditHistory History => _document.History;

    public string PlacementError { get; private set; }

    public bool Placing { get; set; }

    public bool AddMode { get; private set; } = true;

    public string SelectedId { get; private set; } = "hfoo";

    public bool SelectedIsItem { get; private set; }

    public uint Player { get; private set; }

    public const float DefaultAngle = Mathf.Pi * 1.5f;

    public float Angle { get; private set; } = DefaultAngle;

    public UnitPlacement Selected => _selected;

    public IReadOnlyList<UnitPlacement> Selection => _selection;

    public int PlacedCount => Units?.Entries.Count ?? 0;

    public void Detach()
    {
        _document.History.Changed -= OnHistoryChanged;
    }

    public void SelectUnit(string id, bool isItem)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        SelectedId = id;
        SelectedIsItem = isItem;
        Changed?.Invoke();
    }

    public void CancelUnitBrush()
    {
        if (string.IsNullOrEmpty(SelectedId) && !SelectedIsItem)
        {
            return;
        }
        SelectedId = "";
        SelectedIsItem = false;
        PlacementError = null;
        if (_selected != null)
        {
            _selected = null;
            _view?.HideUnitSelection();
        }
        Changed?.Invoke();
    }

    public void SelectItem(string id)
    {
        SelectUnit(id, true);
    }

    public int ItemCount
    {
        get
        {
            int count = 0;
            if (Units != null)
            {
                foreach (UnitPlacement entry in Units.Entries)
                {
                    if (entry.IsItem)
                    {
                        count++;
                    }
                }
            }
            return count;
        }
    }

    public int UnitCount
    {
        get
        {
            int count = 0;
            if (Units != null)
            {
                foreach (UnitPlacement entry in Units.Entries)
                {
                    if (!entry.IsItem)
                    {
                        count++;
                    }
                }
            }
            return count;
        }
    }

    public void SetAddMode(bool add)
    {
        AddMode = add;
        Changed?.Invoke();
    }

    public void SetPlayer(uint player)
    {
        Player = player;
        Changed?.Invoke();
    }

    public void SetAngle(float angle)
    {
        Angle = angle;
        Changed?.Invoke();
    }

    public bool HandleClick(Vector3 world, bool forcePlace)
    {
        if (!Placing || Units == null || Terrain == null)
        {
            return false;
        }

        if (!forcePlace && CheckPlacement(world) == null)
        {
            return PlaceAt(world);
        }

        if (!forcePlace && SelectUnderCursor())
        {
            return true;
        }

        if (!AddMode && !forcePlace)
        {
            return false;
        }

        return PlaceAt(world);
    }

    public bool PressUnit(Vector3 world, bool forcePlace)
    {
        if (!Placing || Units == null || Terrain == null)
        {
            return false;
        }
        if (!forcePlace && CheckPlacement(world) == null)
        {
            _pendingPlace = world;
            return false;
        }
        if (!forcePlace && SelectUnderCursor())
        {
            return true;
        }
        if (!AddMode && !forcePlace)
        {
            return false;
        }
        _pendingPlace = world;
        return false;
    }

    public bool ReleaseUnit()
    {
        if (!_pendingPlace.HasValue)
        {
            return true;
        }
        Vector3 world = _pendingPlace.Value;
        _pendingPlace = null;
        return Placing && PlaceAt(world);
    }

    public void CancelPendingPlace()
    {
        _pendingPlace = null;
    }

    public bool IsDraggingUnit => _dragEntry != null;

    public bool TryBeginUnitDrag(Vector3 world, bool rotate)
    {
        if (Units == null || Terrain == null)
        {
            return false;
        }
        if (!_view.PickUnit(world, out UnitPlacement entry) && !_view.PickUnitUnderMouse(out entry))
        {
            return false;
        }
        if (entry == null || entry.IsItem || entry.Id == "sloc")
        {
            return false;
        }
        SelectEntries(new[] { entry });
        _dragEntry = entry;
        _dragBefore = new UnitTransformEditAction.Pose(entry.X, entry.Y, entry.Z, entry.Angle);
        _dragRotating = rotate;
        _dragMoved = false;
        return true;
    }

    public void DragUnit(Vector3 world)
    {
        if (_dragEntry == null || Terrain == null)
        {
            return;
        }
        if (_dragRotating)
        {
            float nodeX = -( _dragEntry.X - Terrain.OffsetX);
            float nodeZ = _dragEntry.Y - Terrain.OffsetY;
            float dx = world.X - nodeX;
            float dz = world.Z - nodeZ;
            if (dx * dx + dz * dz < 1f)
            {
                return;
            }
            float yaw = Mathf.Atan2(-dx, -dz);
            _dragEntry.Angle = NormalizeAngle(yaw - Mathf.Pi);
        }
        else
        {
            float mapX = Terrain.OffsetX - world.X;
            float mapY = Terrain.OffsetY + world.Z;
            float limitX = Math.Max(0, Terrain.Width - 1) * MapWorldBuilder.CellSize;
            float limitY = Math.Max(0, Terrain.Height - 1) * MapWorldBuilder.CellSize;
            float localX = mapX - Terrain.OffsetX;
            float localY = mapY - Terrain.OffsetY;
            if (localX < 0f || localY < 0f || localX > limitX || localY > limitY)
            {
                return;
            }
            _dragEntry.X = mapX;
            _dragEntry.Y = mapY;
            _dragEntry.Z = world.Y;
        }
        _dragMoved = true;
        _view?.UpdateUnit(_dragEntry);
        _view?.ShowUnitSelections(_selection);
        Changed?.Invoke();
    }

    public void EndUnitDrag()
    {
        if (_dragEntry == null)
        {
            return;
        }
        UnitPlacement entry = _dragEntry;
        _dragEntry = null;
        if (!_dragMoved)
        {
            return;
        }
        var after = new UnitTransformEditAction.Pose(entry.X, entry.Y, entry.Z, entry.Angle);
        if (after.Equals(_dragBefore))
        {
            return;
        }
        History.Push(new UnitTransformEditAction(entry, _dragBefore, after, () =>
        {
            _view?.UpdateUnit(entry);
            _view?.ShowUnitSelections(_selection);
            Changed?.Invoke();
        }));
        Changed?.Invoke();
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle <= -Mathf.Pi)
        {
            angle += Mathf.Pi * 2f;
        }
        while (angle > Mathf.Pi)
        {
            angle -= Mathf.Pi * 2f;
        }
        return angle;
    }

    public bool SelectAtPoint(Vector3 world)
    {
        if (Units == null || Terrain == null)
        {
            return false;
        }

        if (_view.PickUnitUnderMouse(out UnitPlacement hit) || _view.PickUnit(world, out hit, 1.25f))
        {
            SelectEntry(hit);
            return true;
        }

        ClearSelection();
        return false;
    }

    private bool SelectUnderCursor()
    {
        if (Units == null || Terrain == null)
        {
            return false;
        }
        if (_view.PickUnitUnderMouse(out UnitPlacement hit))
        {
            SelectEntry(hit);
            return true;
        }
        ClearSelection();
        return false;
    }

    public bool SelectAt(Vector3 world)
    {
        if (!_view.PickUnit(world, out UnitPlacement entry))
        {
            return false;
        }

        SelectEntry(entry);
        return true;
    }

    private void SelectEntry(UnitPlacement entry)
    {
        if (entry == null)
        {
            return;
        }
        SelectEntries(new[] { entry });
    }

    public void SelectEntries(IReadOnlyList<UnitPlacement> entries)
    {
        _selection.Clear();
        if (entries != null)
        {
            foreach (UnitPlacement entry in entries)
            {
                if (entry != null && !_selection.Contains(entry))
                {
                    _selection.Add(entry);
                }
            }
        }
        _selected = _selection.Count > 0 ? _selection[0] : null;
        _view?.ShowUnitSelections(_selection);
        PlacementError = null;
        Changed?.Invoke();
    }

    public bool SelectInRect(Rect2 screenRect, bool additive)
    {
        if (Units == null || Terrain == null)
        {
            return false;
        }
        List<UnitPlacement> hits = _view.PickUnitsInRect(screenRect);
        if (!additive)
        {
            _selection.Clear();
        }
        foreach (UnitPlacement entry in hits)
        {
            if (!_selection.Contains(entry))
            {
                _selection.Add(entry);
            }
        }
        _selected = _selection.Count > 0 ? _selection[0] : null;
        _view?.ShowUnitSelections(_selection);
        PlacementError = null;
        Changed?.Invoke();
        return hits.Count > 0;
    }

    public void ClearSelection()
    {
        if (_selection.Count == 0 && _selected == null)
        {
            return;
        }

        _selection.Clear();
        _selected = null;
        _view?.HideUnitSelection();
        Changed?.Invoke();
    }

    public string CheckPlacement(Vector3 world)
    {
        if (Units == null || Terrain == null || string.IsNullOrWhiteSpace(SelectedId) || SelectedIsItem)
        {
            return null;
        }
        float mapX = Terrain.OffsetX - world.X;
        float mapY = Terrain.OffsetY + world.Z;
        return PlacementBlock(mapX, mapY, SelectedId);
    }

    public bool PlaceAt(Vector3 world)
    {
        PlacementError = null;
        if (Units == null || Terrain == null || string.IsNullOrWhiteSpace(SelectedId))
        {
            return false;
        }

        W3eTerrain terrain = Terrain;
        float mapX = terrain.OffsetX - world.X;
        float mapY = terrain.OffsetY + world.Z;
        float localX = mapX - terrain.OffsetX;
        float localY = mapY - terrain.OffsetY;
        float limitX = Math.Max(0, terrain.Width - 1) * MapWorldBuilder.CellSize;
        float limitY = Math.Max(0, terrain.Height - 1) * MapWorldBuilder.CellSize;
        if (localX < 0f || localY < 0f || localX > limitX || localY > limitY)
        {
            return false;
        }

        if (!SelectedIsItem)
        {
            PlacementError = PlacementBlock(mapX, mapY, SelectedId);
            if (PlacementError != null)
            {
                return false;
            }
        }

        var entry = new UnitPlacement
        {
            Id = SelectedId,
            IsItem = SelectedIsItem,
            X = mapX,
            Y = mapY,
            Z = world.Y,
            Angle = SelectedIsItem ? 0f : Angle,
            Player = SelectedIsItem ? 0u : Player,
            CreationNumber = NextCreationNumber(),
        };

        int index = Units.Entries.Count;
        Units.Entries.Add(entry);
        _view.AddUnit(entry);
        if (SelectedIsItem)
        {
            _selected = entry;
            _view.ShowUnitSelection(entry);
        }
        History.Push(new UnitPlacementEditAction(Units, entry, index, true, () => SyncEntry(entry)));
        Changed?.Invoke();
        return true;
    }

    private string PlacementBlock(float mapX, float mapY, string id)
    {
        float radius = CollisionRadius(id);
        foreach (UnitPlacement other in Units.Entries)
        {
            if (other.IsItem || (!other.IsItem && other.Id == "sloc"))
            {
                continue;
            }
            float dx = other.X - mapX;
            float dy = other.Y - mapY;
            float limit = radius + CollisionRadius(other.Id);
            if (dx * dx + dy * dy < limit * limit)
            {
                return "与已有单位重叠";
            }
        }

        W3mPathing pathing = _document.Pathing;
        if (pathing == null)
        {
            return null;
        }
        const float cell = MapWorldBuilder.CellSize * 0.25f;
        float px = (mapX - Terrain.OffsetX) / cell;
        float py = (mapY - Terrain.OffsetY) / cell;
        float cells = radius / cell;
        int minX = Mathf.FloorToInt(px - cells);
        int minY = Mathf.FloorToInt(py - cells);
        int maxX = Mathf.CeilToInt(px + cells);
        int maxY = Mathf.CeilToInt(py + cells);
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                if ((pathing.At(x, y) & W3mPathing.Unwalkable) != 0)
                {
                    return "地形或寻路不可走";
                }
            }
        }
        return null;
    }

    private float CollisionRadius(string id)
    {
        string baseId = ResolveBaseId(id);
        SlkTable balance = War3Tables.UnitBalance();
        int row = balance.FindRow("unitBalanceID", baseId);
        if (row < 0)
        {
            return 0f;
        }
        string text = balance.Get(row, "collision");
        return float.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float value) ? Math.Max(0f, value) : 0f;
    }

    private string ResolveBaseId(string id)
    {
        if (_document.ObjectData.TryGetValue(W3xObjectData.UnitFile, out W3xObjectData data))
        {
            return data.ResolveBaseId(id);
        }
        return id;
    }

    public bool DeleteSelected()
    {
        if (Units == null)
        {
            return false;
        }
        if (_selection.Count == 0 && _selected != null)
        {
            _selection.Add(_selected);
        }
        if (_selection.Count == 0)
        {
            return false;
        }

        var actions = new List<IMapEditAction>();
        foreach (UnitPlacement entry in _selection.ToArray())
        {
            int index = Units.Entries.IndexOf(entry);
            if (index < 0)
            {
                continue;
            }
            Units.Entries.RemoveAt(index);
            _view.RemoveUnit(entry);
            actions.Add(new UnitPlacementEditAction(Units, entry, index, false, () => SyncEntry(entry)));
        }
        if (actions.Count == 0)
        {
            return false;
        }

        _selection.Clear();
        _selected = null;
        _view.HideUnitSelection();
        History.Push(actions.Count == 1 ? actions[0] : new CompositeEditAction("删除单位", actions));
        Changed?.Invoke();
        return true;
    }

    public string DisplayName(string unitId)
    {
        SlkTable ui = War3Tables.UnitUI();
        int row = ui.FindRow("unitUIID", unitId);
        if (row < 0)
        {
            return unitId;
        }

        SlkTable unitTable = War3Tables.UnitData();
        int unitRow = unitTable.FindRow("unitID", unitId);
        string race = unitRow >= 0 ? unitTable.Get(unitRow, "race") : null;
        string table = RaceTextTable(race);
        if (War3Texts.TryGet(table, unitId + ".Name", out string name) && !string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        return ui.Get(row, "name") ?? unitId;
    }

    public static string RaceTextTable(string race)
    {
        return race?.ToLowerInvariant() switch
        {
            "human" => "UnitsHumanUnitStrings",
            "orc" => "UnitsOrcUnitStrings",
            "undead" => "UnitsUndeadUnitStrings",
            "nightelf" => "UnitsNightElfUnitStrings",
            "neutral" => "UnitsNeutralUnitStrings",
            _ => "UnitsCampaignUnitStrings",
        };
    }

    private void SyncEntry(UnitPlacement entry)
    {
        if (_selected == entry && (Units == null || !Units.Entries.Contains(entry)))
        {
            _selected = null;
            _view.HideUnitSelection();
        }

        if (Units != null && Units.Entries.Contains(entry))
        {
            _view.AddUnit(entry);
        }
        else
        {
            _view.RemoveUnit(entry);
        }

        Changed?.Invoke();
    }

    private void OnHistoryChanged()
    {
        if (_selected != null && Units != null && !Units.Entries.Contains(_selected))
        {
            _selected = null;
            _view.HideUnitSelection();
        }

        Changed?.Invoke();
    }

    private int NextCreationNumber()
    {
        int max = -1;
        foreach (UnitPlacement entry in Units.Entries)
        {
            max = Math.Max(max, entry.CreationNumber);
        }

        return max < 0 ? 0 : max + 1;
    }
}