using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.Edit;

public sealed class TerrainEditController
{
    private readonly MapDocument _document;
    private readonly ViewportPanel _view;
    private TerrainBrush _stroke;
    private TerrainPathingStroke _pathingStroke;

    public event Action SettingsChanged;
    public event Action HistoryChanged;

    public TerrainBrushSettings Settings { get; } = new();

    public TilePathingTable TilePathing { get; } = new();
    public W3eTerrain Terrain => _document.Terrain;
    public MapEditHistory History => _document.History;

    public TerrainEditController(MapDocument document, ViewportPanel view)
    {
        _document = document;
        _view = view;
        _document.History.Changed += OnHistoryChanged;
        if (Terrain != null)
        {
            if (string.IsNullOrEmpty(Settings.GroundTileId) && Terrain.GroundTextures.Count > 0)
            {
                Settings.GroundTileId = Terrain.GroundTextures[0];
            }
            Settings.CliffIndex = Mathf.Clamp(Settings.CliffIndex, 0, Math.Max(0, Terrain.CliffTextures.Count - 1));
        }
    }

    public void Detach()
    {
        _document.History.Changed -= OnHistoryChanged;
        _stroke = null;
        _pathingStroke = null;
    }

    public void NotifySettingsChanged()
    {
        SettingsChanged?.Invoke();
    }

    public void BeginStroke(Vector2I tile)
    {
        if (Terrain == null)
        {
            return;
        }
        if (_stroke != null)
        {
            EndStroke();
        }
        _pathingStroke = TerrainPathingStroke.Begin(_document, Settings, RefreshPathingOverlay, TilePathing);
        _stroke = new TerrainBrush(Terrain, Settings, tile, RebuildTiles, SyncPathing);
        _stroke.Begin();
    }

    public void DragStroke(Vector2I tile)
    {
        _stroke?.Drag(tile);
    }

    public void EndStroke()
    {
        if (_stroke == null)
        {
            return;
        }
        TerrainEditAction action = _stroke.Finish();
        _stroke = null;
        TerrainPathingStroke pathingStroke = _pathingStroke;
        _pathingStroke = null;
        if (action == null)
        {
            pathingStroke?.Finish()?.Undo();
            return;
        }

        Rect2I tileArea = action.TileArea;
        var actions = new List<IMapEditAction> { action };
        IMapEditAction pathing = pathingStroke?.Finish();
        if (pathing != null)
        {
            actions.Add(pathing);
        }
        if (Settings.UpdateDoodadZ && (Settings.ApplyHeight || Settings.ApplyCliff))
        {
            DoodadHeightEditAction doodads = TerrainDoodadHeights.Commit(Terrain, _document.Doodads, tileArea, RefreshDoodadHeights);
            if (doodads != null)
            {
                actions.Add(doodads);
            }
        }
        if (Settings.ApplyHeight || Settings.ApplyCliff)
        {
            UnitHeightEditAction units = TerrainUnitHeights.Commit(Terrain, _document.Units, tileArea, RefreshUnitHeights);
            if (units != null)
            {
                actions.Add(units);
                RefreshUnitHeights();
            }
        }
        _document.History.Push(actions.Count == 1 ? action : new CompositeEditAction(action.Name, actions));
    }

    public void CancelStroke()
    {
        if (_stroke == null)
        {
            return;
        }
        TerrainEditAction action = _stroke.Finish();
        _stroke = null;
        TerrainPathingStroke pathingStroke = _pathingStroke;
        _pathingStroke = null;
        action?.Undo();
        pathingStroke?.Finish()?.Undo();
    }

    public IMapEditAction Undo()
    {
        return _document.History.Undo();
    }

    public IMapEditAction Redo()
    {
        return _document.History.Redo();
    }

    private void RebuildTiles(Rect2I tiles)
    {
        if (_view != null && GodotObject.IsInstanceValid(_view))
        {
            _view.RebuildRegion(tiles);
        }
    }

    private void SyncPathing(Rect2I tiles)
    {
        _pathingStroke?.Write(tiles);
    }

    private void RefreshPathingOverlay()
    {
        if (_view != null && GodotObject.IsInstanceValid(_view))
        {
            _view.SetPathing(_document.Pathing);
        }
    }

    private void RefreshDoodadHeights()
    {
        if (_view != null && GodotObject.IsInstanceValid(_view))
        {
            _view.RefreshDoodadHeights();
        }
    }

    private void RefreshUnitHeights()
    {
        if (_view != null && GodotObject.IsInstanceValid(_view))
        {
            _view.RefreshUnitHeights();
        }
    }

    private void OnHistoryChanged()
    {
        HistoryChanged?.Invoke();
    }
}
