using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.Edit;

public static class TerrainToolsCheck
{
    public static void Run(string mapPath, string imagePath)
    {
        if (string.IsNullOrWhiteSpace(mapPath) || !File.Exists(mapPath))
        {
            GD.PrintErr($"[TOOLS] 找不到地图: {mapPath}");
            return;
        }
        MapDocument document = MapDocument.Load(mapPath);
        W3eTerrain terrain = document.Terrain;
        GD.Print($"[TOOLS] 地图 {Path.GetFileName(mapPath)} 地形 {terrain.Width}x{terrain.Height} "
            + $"地表纹理 {terrain.GroundTextures.Count}");

        bool heightOk = RunHeightImport(document, imagePath);
        bool tilesetOk = RunTileset(document);
        bool pathingOk = RunTilePathing(document);
        GD.Print($"[TOOLS] 结论 高度图={(heightOk ? "通过" : "失败")} 地形集={(tilesetOk ? "通过" : "失败")} "
            + $"瓦片寻路={(pathingOk ? "通过" : "失败")}");
        document.Release();
    }

    private static bool RunHeightImport(MapDocument document, string imagePath)
    {
        W3eTerrain terrain = document.Terrain;
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            GD.Print("[TOOLS] 高度图 SKIP 没有提供图片");
            return true;
        }
        var image = new Image();
        if (image.Load(imagePath) != Error.Ok)
        {
            GD.Print("[TOOLS] FAIL 高度图 读取失败");
            return false;
        }
        if (!TerrainHeightImport.MatchesSize(terrain, image))
        {
            GD.Print($"[TOOLS] FAIL 高度图 尺寸 {image.GetWidth()}x{image.GetHeight()} 与地形不符");
            return false;
        }

        var before = (W3eTerrain.Corner[])terrain.Corners.Clone();
        TerrainEditAction action = TerrainHeightImport.Apply(terrain, image, null);
        if (action == null)
        {
            GD.Print("[TOOLS] FAIL 高度图 没有产生修改");
            return false;
        }

        int sampleX = terrain.Width / 3;
        int sampleY = terrain.Height / 3;
        float red = image.GetPixel(sampleX, sampleY).R;
        ushort expected = (ushort)Math.Clamp(MathF.Round(8192f + (red * 2f - 1f) * TerrainHeightImport.HeightRange * 512f),
            0f, 65535f);
        ushort actual = terrain.Corners[sampleY * terrain.Width + sampleX].Height;
        int changed = 0;
        for (int index = 0; index < before.Length; index++)
        {
            if (before[index].Height != terrain.Corners[index].Height)
            {
                changed++;
            }
        }

        document.History.Push(action);
        document.History.Undo();
        int restored = 0;
        for (int index = 0; index < before.Length; index++)
        {
            if (before[index] == terrain.Corners[index])
            {
                restored++;
            }
        }
        bool ok = changed > 0 && Math.Abs(actual - expected) <= 1 && restored == before.Length;
        GD.Print($"[TOOLS] {(ok ? "PASS" : "FAIL")} 高度图 变化 {changed}/{before.Length} 角点 "
            + $"样本 ({sampleX},{sampleY}) 期望 {expected} 实际 {actual} 撤销还原 {restored}/{before.Length}");
        return ok;
    }

    private static bool RunTileset(MapDocument document)
    {
        W3eTerrain terrain = document.Terrain;
        var beforeTextures = terrain.GroundTextures.ToArray();
        var beforeCorners = (W3eTerrain.Corner[])terrain.Corners.Clone();
        if (beforeTextures.Length == 0)
        {
            GD.Print("[TOOLS] FAIL 地形集 地图没有地表纹理");
            return false;
        }

        string removed = beforeTextures[0] == GroundTextureCatalog.BlightId
            ? beforeTextures[beforeTextures.Length - 1]
            : beforeTextures[0];
        char letter = removed.Length > 0 ? removed[0] : 'L';
        string replacement = null;
        foreach (string tile in GroundTextureCatalog.Tiles(letter))
        {
            if (Array.IndexOf(beforeTextures, tile) < 0)
            {
                replacement = tile;
                break;
            }
        }
        if (replacement == null)
        {
            foreach ((char Other, string Name) in GroundTextureCatalog.Tilesets())
            {
                foreach (string tile in GroundTextureCatalog.Tiles(Other))
                {
                    if (Array.IndexOf(beforeTextures, tile) < 0)
                    {
                        replacement = tile;
                        break;
                    }
                }
                if (replacement != null)
                {
                    break;
                }
            }
        }
        if (replacement == null)
        {
            GD.Print($"[TOOLS] SKIP 地形集 {letter} 没有可用替换瓦片");
            return true;
        }
        if (replacement[0] != letter)
        {
            GD.Print($"[TOOLS] 地形集 {letter} 已无空闲瓦片，改用 {replacement}");
        }

        var textures = new List<string>(beforeTextures);
        int removedIndex = Array.IndexOf(beforeTextures, removed);
        textures[removedIndex] = replacement;
        var oldToNew = new int[beforeTextures.Length];
        for (int index = 0; index < oldToNew.Length; index++)
        {
            oldToNew[index] = index;
        }

        GroundTextureSetEditAction action = GroundTextureSet.Apply(terrain, textures, oldToNew, null);
        if (action == null)
        {
            GD.Print("[TOOLS] FAIL 地形集 应用失败");
            return false;
        }
        int remapped = 0;
        for (int index = 0; index < terrain.Corners.Length; index++)
        {
            if (beforeCorners[index].GroundTexture == removedIndex
                && terrain.Corners[index].GroundTexture == removedIndex)
            {
                remapped++;
            }
        }
        bool listOk = terrain.GroundTextures[removedIndex] == replacement;

        string target = Path.Combine(Path.GetTempPath(), "terrain-tools-check.gmap");
        document.Save(target);
        MapDocument reloaded = MapDocument.Load(target);
        bool saveOk = reloaded.Terrain.GroundTextures.Count == textures.Count
            && reloaded.Terrain.GroundTextures[removedIndex] == replacement;
        reloaded.Release();

        document.History.Push(action);
        document.History.Undo();
        bool undoOk = terrain.GroundTextures.Count == beforeTextures.Length
            && terrain.GroundTextures[removedIndex] == removed;
        for (int index = 0; index < beforeCorners.Length && undoOk; index++)
        {
            undoOk = beforeCorners[index] == terrain.Corners[index];
        }
        File.Delete(target);

        bool ok = listOk && remapped > 0 && saveOk && undoOk;
        GD.Print($"[TOOLS] {(ok ? "PASS" : "FAIL")} 地形集 {removed} → {replacement} "
            + $"受影响角点 {remapped} 列表={(listOk ? "是" : "否")} 落盘={(saveOk ? "是" : "否")} "
            + $"撤销={(undoOk ? "是" : "否")}");

        bool removeOk = RunTilesetRemoval(document, beforeTextures, beforeCorners);
        return ok && removeOk;
    }

    private static bool RunTilesetRemoval(MapDocument document, string[] originalTextures,
        W3eTerrain.Corner[] originalCorners)
    {
        W3eTerrain terrain = document.Terrain;
        if (originalTextures.Length < 3)
        {
            GD.Print("[TOOLS] SKIP 地形集删除 纹理不足");
            return true;
        }
        int removedIndex = 1;
        string removed = originalTextures[removedIndex];
        var textures = new List<string>();
        var oldToNew = new int[originalTextures.Length];
        for (int index = 0; index < originalTextures.Length; index++)
        {
            if (index == removedIndex)
            {
                oldToNew[index] = 0;
                continue;
            }
            oldToNew[index] = textures.Count;
            textures.Add(originalTextures[index]);
        }

        GroundTextureSetEditAction action = GroundTextureSet.Apply(terrain, textures, oldToNew, null);
        if (action == null)
        {
            GD.Print("[TOOLS] FAIL 地形集删除 应用失败");
            return false;
        }
        int moved = 0;
        bool wrong = false;
        for (int index = 0; index < terrain.Corners.Length; index++)
        {
            int before = originalCorners[index].GroundTexture;
            int after = terrain.Corners[index].GroundTexture;
            int expected = before == removedIndex ? 0 : (before > removedIndex ? before - 1 : before);
            if (after != expected)
            {
                wrong = true;
            }
            if (before == removedIndex)
            {
                moved++;
            }
        }
        bool shrank = terrain.GroundTextures.Count == originalTextures.Length - 1
            && Array.IndexOf(terrain.GroundTextures.ToArray(), removed) < 0;

        document.History.Push(action);
        document.History.Undo();
        bool undoOk = terrain.GroundTextures.Count == originalTextures.Length;
        for (int index = 0; index < originalCorners.Length && undoOk; index++)
        {
            undoOk = originalCorners[index] == terrain.Corners[index];
        }

        bool ok = moved > 0 && !wrong && shrank && undoOk;
        GD.Print($"[TOOLS] {(ok ? "PASS" : "FAIL")} 地形集删除 {removed} 重映射角点 {moved} "
            + $"映射正确={(!wrong ? "是" : "否")} 列表缩减={(shrank ? "是" : "否")} 撤销={(undoOk ? "是" : "否")}");
        return ok;
    }

    private static bool RunTilePathing(MapDocument document)
    {
        W3eTerrain terrain = document.Terrain;
        if (terrain.GroundTextures.Count == 0)
        {
            GD.Print("[TOOLS] FAIL 瓦片寻路 没有地表纹理");
            return false;
        }
        string tileId = terrain.GroundTextures[0];
        var table = new TilePathingTable();
        byte beforeMask = table.Mask(tileId);
        table.Set(tileId, (byte)(beforeMask | W3mPathing.Unbuildable));
        byte afterMask = table.Mask(tileId);

        int tileX = -1;
        int tileY = -1;
        for (int y = 1; y < terrain.Height - 3 && tileX < 0; y++)
        {
            for (int x = 1; x < terrain.Width - 3; x++)
            {
                if (terrain.Corners[y * terrain.Width + x].GroundTexture == 0
                    && terrain.Corners[y * terrain.Width + x].LayerHeight == terrain.Corners[(y + 1) * terrain.Width + x + 1].LayerHeight)
                {
                    tileX = x;
                    tileY = y;
                    break;
                }
            }
        }
        if (tileX < 0)
        {
            GD.Print("[TOOLS] SKIP 瓦片寻路 没找到可用瓦片");
            return true;
        }

        var settings = new TerrainBrushSettings
        {
            ApplyTexture = false,
            ApplyHeight = false,
            ApplyCliff = false,
            TilePathing = true,
            CliffPathing = false,
            WaterPathing = false,
        };
        W3mPathing pathing = W3mPathing.ForTerrain(terrain);
        var sync = new TerrainPathingSync(terrain, table);
        sync.Write(pathing, new Rect2I(tileX, tileY, 1, 1), settings, false);

        bool sawCustom = false;
        bool sawDefault = false;
        var plain = W3mPathing.ForTerrain(terrain);
        new TerrainPathingSync(terrain).Write(plain, new Rect2I(tileX, tileY, 1, 1), settings, false);
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                int cx = tileX * 4 + x;
                int cy = tileY * 4 + y;
                if ((pathing.At(cx, cy) & W3mPathing.Unbuildable) != 0)
                {
                    sawCustom = true;
                }
                if ((plain.At(cx, cy) & W3mPathing.Unbuildable) == 0)
                {
                    sawDefault = true;
                }
            }
        }
        bool ok = afterMask != beforeMask && sawCustom && sawDefault;
        GD.Print($"[TOOLS] {(ok ? "PASS" : "FAIL")} 瓦片寻路 {tileId} 掩码 0x{beforeMask:X2} → 0x{afterMask:X2} "
            + $"笔刷写入={(sawCustom ? "是" : "否")} 默认对照={(sawDefault ? "是" : "否")}");
        return ok;
    }
}
