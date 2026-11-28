using Godot;
using System;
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
    private readonly byte[] _tileMasks;

    public TerrainPathingSync(W3eTerrain terrain)
    {
        _terrain = terrain;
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

    public static PathingEditAction Commit(MapDocument document, TerrainBrushSettings settings, Rect2I tiles,
        Action refresh)
    {
        if (!NeedsSync(settings))
        {
            return null;
        }

        W3eTerrain terrain = document.Terrain;
        W3mPathing pathing = document.Pathing;
        bool generated = pathing == null;
        if (generated)
        {
            pathing = W3mPathing.ForTerrain(terrain);
            document.SetPathing(pathing);
        }

        Rect2I cells = generated
            ? new Rect2I(0, 0, pathing.Width, pathing.Height)
            : CellArea(terrain, pathing, tiles);
        if (cells.Size.X <= 0 || cells.Size.Y <= 0)
        {
            return null;
        }

        byte[] before = Capture(pathing, cells);
        var sync = new TerrainPathingSync(terrain);
        sync.Write(pathing, generated ? new Rect2I(0, 0, terrain.Width - 1, terrain.Height - 1) : tiles, settings,
            generated);
        byte[] after = Capture(pathing, cells);
        if (Matches(before, after))
        {
            return null;
        }
        return new PathingEditAction(pathing, cells, before, after, refresh);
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
        return groundTexture >= 0 && groundTexture < _tileMasks.Length ? _tileMasks[groundTexture] : (byte)0;
    }

    private W3eTerrain.Corner Corner(int x, int y)
    {
        return _terrain.Corners[y * _terrain.Width + x];
    }

    public static Rect2I CellArea(W3eTerrain terrain, W3mPathing pathing, Rect2I tiles)
    {
        int lastTileX = Math.Max(terrain.Width - 2, 0);
        int lastTileY = Math.Max(terrain.Height - 2, 0);
        int minTileX = Math.Clamp(tiles.Position.X, 0, lastTileX);
        int minTileY = Math.Clamp(tiles.Position.Y, 0, lastTileY);
        int maxTileX = Math.Clamp(tiles.Position.X + tiles.Size.X - 1, 0, lastTileX);
        int maxTileY = Math.Clamp(tiles.Position.Y + tiles.Size.Y - 1, 0, lastTileY);

        int minX = Math.Clamp(minTileX * 4, 0, pathing.Width);
        int minY = Math.Clamp(minTileY * 4, 0, pathing.Height);
        int maxX = Math.Clamp(maxTileX * 4 + 4, 0, pathing.Width);
        int maxY = Math.Clamp(maxTileY * 4 + 4, 0, pathing.Height);
        return new Rect2I(minX, minY, Math.Max(maxX - minX, 0), Math.Max(maxY - minY, 0));
    }

    private static byte[] Capture(W3mPathing pathing, Rect2I cells)
    {
        var result = new byte[cells.Size.X * cells.Size.Y];
        for (int y = 0; y < cells.Size.Y; y++)
        {
            for (int x = 0; x < cells.Size.X; x++)
            {
                result[y * cells.Size.X + x] = pathing.At(cells.Position.X + x, cells.Position.Y + y);
            }
        }
        return result;
    }

    private static bool Matches(byte[] before, byte[] after)
    {
        for (int index = 0; index < before.Length; index++)
        {
            if (before[index] != after[index])
            {
                return false;
            }
        }
        return true;
    }
}
