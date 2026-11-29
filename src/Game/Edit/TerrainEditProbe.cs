using Godot;
using System;
using System.IO;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class TerrainEditProbe
{
    public static void Run(string path)
    {
        MapDocument document = MapDocument.Load(path);
        W3eTerrain terrain = document.Terrain;
        if (terrain == null)
        {
            GD.Print("[TERRAIN-TEST] FAIL 地图没有地形");
            return;
        }

        GD.Print($"[TERRAIN-TEST] 地图 {path} 尺寸 {terrain.Width}x{terrain.Height} 地表纹理 {terrain.GroundTextures.Count} 悬崖纹理 {terrain.CliffTextures.Count}");
        Vector2I center = new(terrain.Width / 2, terrain.Height / 2);
        var height = new TerrainBrushSettings
        {
            ApplyTexture = false,
            ApplyHeight = true,
            ApplyCliff = false,
            HeightMode = TerrainHeightMode.Raise,
            Size = 5,
        };
        RunCase(document, height, center, "高度抬升", (before, after) => HasHeightChange(before, after));

        var texture = new TerrainBrushSettings
        {
            ApplyTexture = true,
            ApplyHeight = false,
            ApplyCliff = false,
            Size = 5,
            GroundTileId = terrain.GroundTextures.Count > 0 ? terrain.GroundTextures[0] : null,
        };
        RunCase(document, texture, center, "地表纹理", (before, after) => HasTextureChange(before, after, 0));

        Vector2I low = FindLowLayer(terrain);
        var cliff = new TerrainBrushSettings
        {
            ApplyTexture = false,
            ApplyHeight = false,
            ApplyCliff = true,
            CliffMode = TerrainCliffMode.RaiseOne,
            Size = 5,
            CliffIndex = 0,
        };
        RunCase(document, cliff, low, "悬崖上升", (before, after) => HasLayerChange(before, after));

        var water = new TerrainBrushSettings
        {
            ApplyTexture = false,
            ApplyHeight = false,
            ApplyCliff = true,
            CliffMode = TerrainCliffMode.DeepWater,
            Size = 5,
            CliffIndex = 0,
        };
        RunCase(document, water, low, "深水悬崖", (before, after) => HasWaterChange(before, after));
        RunShadowPersistence(document);
        RunSaveRoundtrip(document);
    }

    private static void RunShadowPersistence(MapDocument document)
    {
        W3eTerrain terrain = document.Terrain;
        byte[] baked = document.BakedShadow;
        if (terrain == null || baked == null)
        {
            GD.Print("[TERRAIN-TEST] SKIP 阴影落盘 地图没有 war3map.shd");
            return;
        }

        int columns = Math.Max(1, (terrain.Width - 1) * 4);
        int rows = Math.Max(1, (terrain.Height - 1) * 4);
        Vector2I tile = FindShadowTile(baked, terrain, columns, rows);
        if (tile.X < 0)
        {
            GD.Print("[TERRAIN-TEST] SKIP 阴影落盘 war3map.shd 没有非零像素");
            return;
        }

        var area = new Rect2I(tile.X, tile.Y, 1, 1);
        int before = CountShadow(baked, columns, rows, area);
        var shadowMap = new TerrainShadowMap(terrain, null, Array.Empty<DoodadShadow>(), null, baked);
        shadowMap.ClearBakedRegion(area);

        string target = Path.Combine(Path.GetTempPath(), "terrain-shadow-probe.gmap");
        document.Save(target);
        MapDocument reloaded = MapDocument.Load(target);
        int after = CountShadow(reloaded.BakedShadow, columns, rows, area);
        bool pass = before > 0 && after == 0;
        GD.Print($"[TERRAIN-TEST] {(pass ? "PASS" : "FAIL")} 阴影落盘 格({tile.X},{tile.Y}) "
            + $"清理前 {before} 像素 重新打开后 {after} 像素");
        reloaded.Release();
        File.Delete(target);
    }

    private static Vector2I FindShadowTile(byte[] data, W3eTerrain terrain, int columns, int rows)
    {
        for (int y = 2; y < terrain.Height - 3; y += 2)
        {
            for (int x = 2; x < terrain.Width - 3; x += 2)
            {
                if (CountShadow(data, columns, rows, new Rect2I(x, y, 1, 1)) > 0)
                {
                    return new Vector2I(x, y);
                }
            }
        }
        return new Vector2I(-1, -1);
    }

    private static int CountShadow(byte[] data, int columns, int rows, Rect2I tiles)
    {
        if (data == null)
        {
            return -1;
        }
        var area = new Rect2I(
            tiles.Position.X * 4 - 4,
            tiles.Position.Y * 4 - 4,
            tiles.Size.X * 4 + 8,
            tiles.Size.Y * 4 + 8);
        Rect2I clipped = area.Intersection(new Rect2I(0, 0, columns, rows));
        int count = 0;
        for (int row = clipped.Position.Y; row < clipped.Position.Y + clipped.Size.Y; row++)
        {
            int start = row * columns + clipped.Position.X;
            for (int column = 0; column < clipped.Size.X; column++)
            {
                int index = start + column;
                if (index < data.Length && data[index] != 0)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static void RunSaveRoundtrip(MapDocument document)
    {
        W3eTerrain terrain = document.Terrain;
        var settings = new TerrainBrushSettings
        {
            ApplyTexture = false,
            ApplyHeight = true,
            ApplyCliff = false,
            HeightMode = TerrainHeightMode.Raise,
            Size = 5,
        };
        var brush = new TerrainBrush(terrain, settings, new Vector2I(terrain.Width / 2, terrain.Height / 2), null);
        brush.Begin();
        TerrainEditAction action = brush.Finish();
        if (action == null)
        {
            GD.Print("[TERRAIN-TEST] FAIL 保存往返 笔刷没有产生修改");
            return;
        }

        string target = Path.Combine(Path.GetTempPath(), "terrain-edit-probe.gmap");
        document.Save(target);
        MapDocument reloaded = MapDocument.Load(target);
        bool same = Same(terrain.Corners, reloaded.Terrain.Corners);
        GD.Print($"[TERRAIN-TEST] {(same ? "PASS" : "FAIL")} 保存往返 {target}");
        reloaded.Release();
        action.Undo();
        File.Delete(target);
    }

    private static void RunCase(MapDocument document, TerrainBrushSettings settings, Vector2I center,
        string label, Func<W3eTerrain.Corner[], W3eTerrain.Corner[], bool> changed)
    {
        W3eTerrain terrain = document.Terrain;
        W3eTerrain.Corner[] before = Snapshot(terrain);
        var brush = new TerrainBrush(terrain, settings, center, null);
        brush.Begin();
        TerrainEditAction action = brush.Finish();
        if (action == null)
        {
            GD.Print($"[TERRAIN-TEST] FAIL {label} 笔刷没有产生修改");
            return;
        }

        document.History.Push(action);
        W3eTerrain.Corner[] after = Snapshot(terrain);
        if (Same(before, after) || !changed(before, after))
        {
            GD.Print($"[TERRAIN-TEST] FAIL {label} 编辑后角点没有预期变化");
            return;
        }

        document.History.Undo();
        if (!Same(before, Snapshot(terrain)))
        {
            GD.Print($"[TERRAIN-TEST] FAIL {label} 撤销后没有还原");
            return;
        }

        document.History.Redo();
        if (!Same(after, Snapshot(terrain)))
        {
            GD.Print($"[TERRAIN-TEST] FAIL {label} 重做后与编辑结果不一致");
            return;
        }

        document.History.Undo();
        GD.Print($"[TERRAIN-TEST] PASS {label} 撤销/重做一致");
    }

    private static W3eTerrain.Corner[] Snapshot(W3eTerrain terrain)
    {
        var result = new W3eTerrain.Corner[terrain.Corners.Length];
        Array.Copy(terrain.Corners, result, result.Length);
        return result;
    }

    private static bool Same(W3eTerrain.Corner[] a, W3eTerrain.Corner[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasHeightChange(W3eTerrain.Corner[] before, W3eTerrain.Corner[] after)
    {
        for (int i = 0; i < after.Length; i++)
        {
            if (after[i].HeightWorld != before[i].HeightWorld)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasTextureChange(W3eTerrain.Corner[] before, W3eTerrain.Corner[] after, int texture)
    {
        for (int i = 0; i < after.Length; i++)
        {
            if (after[i].GroundTexture == texture && before[i].GroundTexture != texture)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasLayerChange(W3eTerrain.Corner[] before, W3eTerrain.Corner[] after)
    {
        for (int i = 0; i < after.Length; i++)
        {
            if (after[i].LayerHeight != before[i].LayerHeight)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasWaterChange(W3eTerrain.Corner[] before, W3eTerrain.Corner[] after)
    {
        for (int i = 0; i < after.Length; i++)
        {
            if (after[i].HasWater && !before[i].HasWater)
            {
                return true;
            }
        }
        return false;
    }

    private static Vector2I FindLowLayer(W3eTerrain terrain)
    {
        for (int y = 1; y < terrain.Height - 1; y++)
        {
            for (int x = 1; x < terrain.Width - 1; x++)
            {
                W3eTerrain.Corner corner = terrain.Corners[y * terrain.Width + x];
                if (!corner.HasWater && corner.LayerHeight <= 6)
                {
                    return new Vector2I(x, y);
                }
            }
        }
        return new Vector2I(terrain.Width / 2, terrain.Height / 2);
    }
}