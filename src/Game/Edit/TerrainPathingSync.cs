using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.Edit;

public sealed class TerrainPathingSync
{
    private const float ShallowWaterDepth = 0.7f;
    private const float DeepWaterDepth = 0.9f;
    private const float BlockingWaterDepth = 1.1f;
    private const byte ManagedBits = 0xCE;
    private const byte CliffBlocked = W3mPathing.Unwalkable | W3mPathing.Unbuildable;
    private const byte BoundaryBlocked = W3mPathing.Unwalkable | W3mPathing.Unflyable | W3mPathing.Unbuildable
        | W3mPathing.Unfloatable | W3mPathing.Unamphibious;

    private readonly W3eTerrain _terrain;
    private readonly TilePathingTable _tilePathing;
    private readonly byte[] _tileMasks;

    public TerrainPathingSync(W3eTerrain terrain, TilePathingTable tilePathing = null)
    {
        _terrain = terrain;
        _tilePathing = tilePathing;
        _tileMasks = new byte[terrain.GroundTextures.Count];
        SlkTable table = War3Tables.Terrain();
        for (int index = 0; index < _tileMasks.Length; index++)
        {
            int row = table.FindRow("tileID", terrain.GroundTextures[index]);
            if (row < 0)
            {
                continue;
            }
            byte mask = 0;
            if (table.GetInt(row, "walkable", 1) == 0)
            {
                mask |= W3mPathing.Unwalkable;
            }
            if (table.GetInt(row, "flyable", 1) == 0)
            {
                mask |= W3mPathing.Unflyable;
            }
            if (table.GetInt(row, "buildable", 1) == 0)
            {
                mask |= W3mPathing.Unbuildable;
            }
            _tileMasks[index] = mask;
        }
    }

    public static bool NeedsSync(TerrainBrushSettings settings)
        => settings.CliffPathing || settings.TilePathing || settings.WaterPathing;

    public static IMapEditAction Commit(MapDocument document, TerrainBrushSettings settings, Rect2I tiles,
        Action refresh, TilePathingTable tilePathing = null)
    {
        TerrainPathingStroke stroke = TerrainPathingStroke.Begin(document, settings, refresh, tilePathing);
        if (stroke == null)
        {
            return null;
        }
        stroke.Write(tiles);
        return stroke.Finish();
    }

    public void Write(W3mPathing pathing, Rect2I tiles, TerrainBrushSettings settings, bool fillBoundary)
    {
        bool cliffPathing = settings.CliffPathing;
        bool tilePathing = settings.TilePathing;
        bool waterPathing = settings.WaterPathing;
        if (!cliffPathing && !tilePathing && !waterPathing)
        {
            return;
        }

        int lastTileX = Math.Min(tiles.Position.X + tiles.Size.X - 1, _terrain.Width - 2);
        int lastTileY = Math.Min(tiles.Position.Y + tiles.Size.Y - 1, _terrain.Height - 2);
        for (int tileY = Math.Max(tiles.Position.Y, 0); tileY <= lastTileY; tileY++)
        {
            for (int tileX = Math.Max(tiles.Position.X, 0); tileX <= lastTileX; tileX++)
            {
                W3eTerrain.Corner bottomLeft = Corner(tileX, tileY);
                W3eTerrain.Corner bottomRight = Corner(tileX + 1, tileY);
                W3eTerrain.Corner topLeft = Corner(tileX, tileY + 1);
                W3eTerrain.Corner topRight = Corner(tileX + 1, tileY + 1);
                bool boundary = IsBoundary(bottomLeft, bottomRight, topLeft, topRight);
                if (boundary && !fillBoundary)
                {
                    continue;
                }
                bool cliff = bottomLeft.LayerHeight != bottomRight.LayerHeight
                    || bottomLeft.LayerHeight != topLeft.LayerHeight
                    || bottomLeft.LayerHeight != topRight.LayerHeight;
                bool rampEntrance = bottomLeft.Ramp && bottomRight.Ramp && topLeft.Ramp && topRight.Ramp
                    && !(bottomLeft.LayerHeight == topRight.LayerHeight
                        && topLeft.LayerHeight == bottomRight.LayerHeight);

                for (int cellY = 0; cellY < 4; cellY++)
                {
                    for (int cellX = 0; cellX < 4; cellX++)
                    {
                        int pathX = tileX * 4 + cellX;
                        int pathY = tileY * 4 + cellY;
                        if (pathX >= pathing.Width || pathY >= pathing.Height)
                        {
                            continue;
                        }

                        W3eTerrain.Corner corner = Corner(tileX + cellX / 2, tileY + cellY / 2);
                        byte mask;
                        if (boundary)
                        {
                            mask = BoundaryBlocked;
                        }
                        else if (cliffPathing && cliff && !rampEntrance)
                        {
                            mask = CliffBlocked;
                            if (IsDry(corner))
                            {
                                mask |= W3mPathing.Unfloatable | W3mPathing.Unamphibious;
                            }
                        }
                        else
                        {
                            mask = 0;
                            if (tilePathing)
                            {
                                mask |= TileMask(corner.GroundTexture);
                            }
                            if (waterPathing)
                            {
                                mask |= WaterMask(corner);
                            }
                        }

                        pathing.SetCell(pathX, pathY, (byte)((pathing.At(pathX, pathY) & ~ManagedBits) | mask));
                    }
                }
            }
        }
    }

    private static bool IsBoundary(W3eTerrain.Corner bottomLeft, W3eTerrain.Corner bottomRight,
        W3eTerrain.Corner topLeft, W3eTerrain.Corner topRight)
    {
        return IsBoundaryCorner(bottomLeft) || IsBoundaryCorner(bottomRight)
            || IsBoundaryCorner(topLeft) || IsBoundaryCorner(topRight);
    }

    private static bool IsBoundaryCorner(W3eTerrain.Corner corner)
    {
        return corner.Boundary || corner.MapEdge;
    }

    private static bool IsDry(W3eTerrain.Corner corner)
    {
        return !corner.HasWater || WaterDepth(corner) <= 0f;
    }

    private static float WaterDepth(W3eTerrain.Corner corner)
    {
        return corner.WaterWorld - (corner.HeightWorld + corner.LayerHeight - 2f);
    }

    private byte WaterMask(W3eTerrain.Corner corner)
    {
        if (IsDry(corner))
        {
            return W3mPathing.Unfloatable;
        }
        float depth = WaterDepth(corner);
        if (depth <= ShallowWaterDepth)
        {
            return W3mPathing.Unfloatable;
        }
        if (depth <= DeepWaterDepth)
        {
            return W3mPathing.Unfloatable | W3mPathing.Unbuildable;
        }
        if (depth <= BlockingWaterDepth)
        {
            return W3mPathing.Unbuildable;
        }
        return CliffBlocked;
    }

    private byte TileMask(int groundTexture)
    {
        if (_tilePathing != null && groundTexture >= 0 && groundTexture < _terrain.GroundTextures.Count)
        {
            return _tilePathing.Mask(_terrain.GroundTextures[groundTexture]);
        }
        return groundTexture >= 0 && groundTexture < _tileMasks.Length ? _tileMasks[groundTexture] : (byte)0;
    }

    private W3eTerrain.Corner Corner(int x, int y)
    {
        return _terrain.Corners[y * _terrain.Width + x];
    }

    public static Rect2I CellRegion(W3eTerrain terrain, W3mPathing pathing, Rect2I tiles)
    {
        int lastTileX = Math.Max(terrain.Width - 2, 0);
        int lastTileY = Math.Max(terrain.Height - 2, 0);
        int minTileX = Math.Max(tiles.Position.X, 0);
        int minTileY = Math.Max(tiles.Position.Y, 0);
        int maxTileX = Math.Min(tiles.Position.X + tiles.Size.X - 1, lastTileX);
        int maxTileY = Math.Min(tiles.Position.Y + tiles.Size.Y - 1, lastTileY);
        if (maxTileX < minTileX || maxTileY < minTileY)
        {
            return new Rect2I(0, 0, 0, 0);
        }

        int minX = Math.Clamp(minTileX * 4, 0, pathing.Width);
        int minY = Math.Clamp(minTileY * 4, 0, pathing.Height);
        int maxX = Math.Clamp(maxTileX * 4 + 4, 0, pathing.Width);
        int maxY = Math.Clamp(maxTileY * 4 + 4, 0, pathing.Height);
        return new Rect2I(minX, minY, Math.Max(maxX - minX, 0), Math.Max(maxY - minY, 0));
    }
}

public sealed class TerrainPathingStroke
{
    private readonly MapDocument _document;
    private readonly TerrainBrushSettings _settings;
    private readonly TerrainPathingSync _sync;
    private readonly Action _refresh;
    private readonly Dictionary<int, byte> _before = new();

    private W3mPathing _pathing;
    private bool _created;
    private bool _filled;

    private TerrainPathingStroke(MapDocument document, TerrainBrushSettings settings, Action refresh,
        TilePathingTable tilePathing)
    {
        _document = document;
        _settings = settings;
        _sync = new TerrainPathingSync(document.Terrain, tilePathing);
        _refresh = refresh;
    }

    public static TerrainPathingStroke Begin(MapDocument document, TerrainBrushSettings settings, Action refresh,
        TilePathingTable tilePathing = null)
    {
        if (document?.Terrain == null || !TerrainPathingSync.NeedsSync(settings))
        {
            return null;
        }
        return new TerrainPathingStroke(document, settings, refresh, tilePathing);
    }

    public void Write(Rect2I tiles)
    {
        W3mPathing pathing = EnsurePathing();
        bool fillAll = _created && !_filled;
        Rect2I region = fillAll
            ? new Rect2I(0, 0, pathing.Width, pathing.Height)
            : TerrainPathingSync.CellRegion(_document.Terrain, pathing, tiles);
        if (region.Size.X <= 0 || region.Size.Y <= 0)
        {
            return;
        }

        Record(pathing, region);
        _sync.Write(pathing,
            fillAll ? new Rect2I(0, 0, _document.Terrain.Width - 1, _document.Terrain.Height - 1) : tiles,
            _settings, fillAll);
        _filled = true;
        _refresh?.Invoke();
    }

    public IMapEditAction Finish()
    {
        if (_pathing == null || _before.Count == 0)
        {
            return null;
        }

        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        foreach (int index in _before.Keys)
        {
            int x = index % _pathing.Width;
            int y = index / _pathing.Width;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        var area = new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1);
        var before = new byte[area.Size.X * area.Size.Y];
        var after = new byte[before.Length];
        bool changed = false;
        for (int y = 0; y < area.Size.Y; y++)
        {
            for (int x = 0; x < area.Size.X; x++)
            {
                int index = (area.Position.Y + y) * _pathing.Width + area.Position.X + x;
                byte previous = _before.TryGetValue(index, out byte recorded) ? recorded : _pathing.Cells[index];
                byte current = _pathing.Cells[index];
                int target = y * area.Size.X + x;
                before[target] = previous;
                after[target] = current;
                if (previous != current)
                {
                    changed = true;
                }
            }
        }

        if (!changed)
        {
            if (_created)
            {
                _document.SetPathing(null);
                _refresh?.Invoke();
            }
            return null;
        }

        return new TerrainPathingEditAction(_document, _pathing, area, before, after, _refresh, _created);
    }

    private W3mPathing EnsurePathing()
    {
        if (_pathing != null)
        {
            return _pathing;
        }
        _pathing = _document.Pathing;
        if (_pathing == null)
        {
            _pathing = W3mPathing.ForTerrain(_document.Terrain);
            _document.SetPathing(_pathing);
            _created = true;
        }
        return _pathing;
    }

    private void Record(W3mPathing pathing, Rect2I region)
    {
        for (int y = 0; y < region.Size.Y; y++)
        {
            int row = (region.Position.Y + y) * pathing.Width;
            for (int x = 0; x < region.Size.X; x++)
            {
                int index = row + region.Position.X + x;
                if (!_before.ContainsKey(index))
                {
                    _before[index] = pathing.Cells[index];
                }
            }
        }
    }
}

public sealed class TerrainPathingEditAction : IMapEditAction
{
    private readonly MapDocument _document;
    private readonly W3mPathing _pathing;
    private readonly Rect2I _cells;
    private readonly byte[] _before;
    private readonly byte[] _after;
    private readonly Action _refresh;
    private readonly bool _createdByStroke;

    public TerrainPathingEditAction(MapDocument document, W3mPathing pathing, Rect2I cells, byte[] before,
        byte[] after, Action refresh, bool createdByStroke)
    {
        _document = document;
        _pathing = pathing;
        _cells = cells;
        _before = before;
        _after = after;
        _refresh = refresh;
        _createdByStroke = createdByStroke;
    }

    public string Name { get; init; } = "寻路同步";

    public void Undo()
    {
        Apply(_before);
        if (_createdByStroke)
        {
            _document.SetPathing(null);
            _refresh?.Invoke();
        }
    }

    public void Redo()
    {
        if (_createdByStroke)
        {
            _document.SetPathing(_pathing);
        }
        Apply(_after);
    }

    private void Apply(byte[] cells)
    {
        for (int y = 0; y < _cells.Size.Y; y++)
        {
            for (int x = 0; x < _cells.Size.X; x++)
            {
                _pathing.SetCell(_cells.Position.X + x, _cells.Position.Y + y, cells[y * _cells.Size.X + x]);
            }
        }
        _refresh?.Invoke();
    }
}
