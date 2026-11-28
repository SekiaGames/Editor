using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class DoodadPaletteCheck
{
    private const string TempMap = "/tmp/doodad-palette-check.gmap";
    private const string CleanMap = "/tmp/doodad-palette-check-clean.gmap";

    public static void Run(string path)
    {
        MapDocument document = MapDocument.Load(path);
        if (document.Terrain == null)
        {
            GD.Print("[DOODADPAL] 地图没有地形,跳过");
            return;
        }

        W3eTerrain terrain = document.Terrain;
        W3oDoodads doodads = document.EnsureDoodads();
        int before = doodads.Entries.Count;
        GD.Print($"[DOODADPAL] 原始装饰物 {before} 个,地形 {terrain.Width}x{terrain.Height},寻路掩码 {DoodadPathingMasks.Count} 张");

        foreach (string id in new[] { "ATtr", "AOhs", "APms", "LTbr" })
        {
            DoodadDefinition definition = DoodadMeshLibrary.Describe(id);
            if (definition == null)
            {
                GD.Print($"[DOODADPAL] {id} 不存在");
                continue;
            }
            DoodadPathingMask mask = DoodadPathingMasks.For(definition);
            GD.Print($"[DOODADPAL] {id} 名称='{definition.Name}' 分类={definition.Category} 地形集={definition.Tilesets} "
                + $"变体={definition.Variations} 缩放={definition.MinScale}~{definition.MaxScale} "
                + $"fixedRot={definition.FixedRotation} pathTex={definition.PathTex} "
                + $"掩码={(mask == null ? "无" : $"{mask.Width}x{mask.Height}")}");
        }

        (int spotX, int spotY) = FindFlatSpot(terrain);
        GD.Print($"[DOODADPAL] 放置位置 tile=({spotX},{spotY})");

        var placed = new List<DoodadPlacement>();
        var expected = new List<DoodadPlacement>();
        int creation = NextCreationNumber(doodads);
        string[] ids = { "ATtr", "AOhs" };
        for (int index = 0; index < ids.Length; index++)
        {
            DoodadDefinition definition = DoodadMeshLibrary.Describe(ids[index]);
            if (definition == null)
            {
                continue;
            }
            DoodadPathingMask mask = DoodadPathingMasks.For(definition);
            float angle = DoodadFootprintRules.AcceptableAngle(definition, mask, 0f);
            float tileX = spotX + index * 2 + 0.5f;
            float tileY = spotY + 0.5f;
            var tiles = new Vector2(tileX, tileY);
            Vector2 snapped = DoodadFootprintRules.AcceptablePosition(tiles, mask, angle, true);
            Vector2 map = snapped * MapWorldBuilder.CellSize;
            float scale = DoodadFootprintRules.RandomScale(definition, new Random(index + 7));
            var entry = new DoodadPlacement
            {
                Id = ids[index],
                Variation = (uint)Math.Min(index + 1, definition.Variations - 1),
                X = map.X,
                Y = map.Y,
                Z = MapWorldBuilder.HeightAt(terrain,
                    terrain.OffsetX - map.X, map.Y - terrain.OffsetY),
                Angle = angle,
                ScaleX = scale,
                ScaleY = scale,
                ScaleZ = scale,
                Flags = (byte)DoodadVisibility.VisibleSolid,
                Life = 100,
                ItemTablePointer = -1,
                ItemSetCount = 0,
                CreationNumber = creation + index,
            };
            doodads.Entries.Add(entry);
            placed.Add(entry);
            expected.Add(entry);
        }

        document.Save(TempMap);
        MapDocument reloaded = MapDocument.Load(TempMap);
        int after = reloaded.Doodads?.Entries.Count ?? -1;
        bool countOk = after == before + placed.Count;
        GD.Print($"[DOODADPAL] 写回后重读 {after} 个,期望 {before + placed.Count} -> {(countOk ? "通过" : "失败")}");

        bool placementOk = countOk;
        for (int index = 0; index < placed.Count && countOk; index++)
        {
            DoodadPlacement want = expected[index];
            DoodadPlacement got = reloaded.Doodads.Entries[before + index];
            bool ok = got.Id == want.Id
                && got.Variation == want.Variation
                && Mathf.Abs(got.X - want.X) < 0.01f
                && Mathf.Abs(got.Y - want.Y) < 0.01f
                && Mathf.Abs(got.Z - want.Z) < 0.01f
                && Mathf.Abs(got.Angle - want.Angle) < 0.001f
                && Mathf.Abs(got.ScaleX - want.ScaleX) < 0.001f
                && got.CreationNumber == want.CreationNumber
                && got.Flags == want.Flags;
            placementOk &= ok;
            GD.Print($"[DOODADPAL] 第 {index + 1} 个 {got.Id} 变体={got.Variation} "
                + $"位置=({got.X:0},{got.Y:0},{got.Z:0.00}) 角度={got.Angle:0.000} "
                + $"缩放={got.ScaleX:0.000} 创建号={got.CreationNumber} -> {(ok ? "通过" : "失败")}");
        }

        if (reloaded.Doodads != null)
        {
            reloaded.Doodads.Entries.RemoveRange(before, reloaded.Doodads.Entries.Count - before);
            reloaded.Save(CleanMap);
        }

        MapDocument cleaned = MapDocument.Load(CleanMap);
        int remaining = cleaned.Doodads?.Entries.Count ?? -1;
        bool deleteOk = remaining == before;
        GD.Print($"[DOODADPAL] 删除后重读 {remaining} 个,期望 {before} -> {(deleteOk ? "通过" : "失败")}");
        GD.Print($"[DOODADPAL] 结论 放置={(countOk && placementOk ? "通过" : "失败")} 删除={(deleteOk ? "通过" : "失败")}");
    }

    private static (int X, int Y) FindFlatSpot(W3eTerrain terrain)
    {
        int centerX = terrain.Width / 2;
        int centerY = terrain.Height / 2;
        for (int radius = 0; radius < 24; radius++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = centerX + dx;
                    int y = centerY + dy;
                    if (x < 1 || y < 1 || x + 6 >= terrain.Width || y + 2 >= terrain.Height)
                    {
                        continue;
                    }
                    if (IsFlatStrip(terrain, x, y, 5))
                    {
                        return (x, y);
                    }
                }
            }
        }
        return (centerX, centerY);
    }

    private static bool IsFlatStrip(W3eTerrain terrain, int x, int y, int width)
    {
        int layer = terrain.Corners[y * terrain.Width + x].LayerHeight;
        for (int j = 0; j <= 1; j++)
        {
            for (int i = 0; i <= width; i++)
            {
                W3eTerrain.Corner corner = terrain.Corners[(y + j) * terrain.Width + x + i];
                if (corner.LayerHeight != layer
                    || corner.HasWater
                    || corner.Boundary
                    || corner.MapEdge
                    || corner.Ramp
                    || corner.Blight)
                {
                    return false;
                }
            }
        }
        return true;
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
}