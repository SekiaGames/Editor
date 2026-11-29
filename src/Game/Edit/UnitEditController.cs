using Godot;
using System;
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
    private UnitPlacement _selected;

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

        if (!forcePlace && SelectAtPoint(world))
        {
            return true;
        }

        if (!AddMode && !forcePlace)
        {
            return false;
        }

        return PlaceAt(world);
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

        _selected = entry;
        _view.ShowUnitSelection(entry);
        PlacementError = null;
        Changed?.Invoke();
    }

    public void ClearSelection()
    {
        if (_selected == null)
        {
            return;
        }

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
        if (_selected == null || Units == null)
        {
            return false;
        }

        int index = Units.Entries.IndexOf(_selected);
        if (index < 0)
        {
            return false;
        }

        UnitPlacement entry = _selected;
        Units.Entries.RemoveAt(index);
        _view.RemoveUnit(entry);
        _selected = null;
        _view.HideUnitSelection();
        History.Push(new UnitPlacementEditAction(Units, entry, index, false, () => SyncEntry(entry)));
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