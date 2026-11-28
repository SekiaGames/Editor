using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class ItemPaletteCheck
{
    private const string TempMap = "/tmp/item-palette-check.gmap";
    private const string CleanMap = "/tmp/item-palette-check-clean.gmap";
    private static readonly string[] SampleIds = { "phea", "ratc", "tstr" };

    public static void Run(string path)
    {
        MapDocument document = MapDocument.Load(path);
        if (document.Units == null || document.Terrain == null)
        {
            GD.Print("[ITEMPAL] 地图没有单位或地形,跳过");
            return;
        }

        W3eTerrain terrain = document.Terrain;
        W3oUnits units = document.Units;
        int before = units.Entries.Count;
        GD.Print($"[ITEMPAL] 原始单位 {before} 个（物品 {CountItems(units)}）,地形 {terrain.Width}x{terrain.Height}");

        foreach (string id in SampleIds)
        {
            WorldEdit.Assets.UnitModel model = WorldEdit.Assets.UnitMeshLibrary.Get(id, true);
            GD.Print($"[ITEMPAL] 名称 {id} = {ItemPaletteData.DisplayName(id, null)} "
                + $"模型={(model == null ? "缺失" : model.ScenePath)} 缩放={model?.Scale ?? 0f}");
        }

        (int spotX, int spotY) = FindFlatSpot(terrain);
        GD.Print($"[ITEMPAL] 放置位置 tile=({spotX},{spotY})");

        var placed = new List<UnitPlacement>();
        int creation = NextCreationNumber(units);
        for (int index = 0; index < SampleIds.Length; index++)
        {
            float worldX = 0f - (spotX + index) * MapWorldBuilder.CellSize;
            float worldZ = spotY * MapWorldBuilder.CellSize;
            float mapX = terrain.OffsetX - worldX;
            float mapY = terrain.OffsetY + worldZ;
            var entry = new UnitPlacement
            {
                Id = SampleIds[index],
                IsItem = true,
                X = mapX,
                Y = mapY,
                Z = MapWorldBuilder.PickHeightAt(terrain, worldX, worldZ),
                Player = 0,
                CreationNumber = creation + index,
            };
            units.Entries.Add(entry);
            placed.Add(entry);
        }

        document.Save(TempMap);
        MapDocument reloaded = MapDocument.Load(TempMap);
        int after = reloaded.Units?.Entries.Count ?? -1;
        bool countOk = after == before + placed.Count;
        GD.Print($"[ITEMPAL] 写回后重读 {after} 个,期望 {before + placed.Count} -> {(countOk ? "通过" : "失败")}");

        bool placementOk = countOk;
        for (int index = 0; index < placed.Count && countOk; index++)
        {
            UnitPlacement expected = placed[index];
            UnitPlacement actual = reloaded.Units.Entries[before + index];
            bool ok = actual.Id == expected.Id
                && actual.IsItem
                && Mathf.Abs(actual.X - expected.X) < 0.01f
                && Mathf.Abs(actual.Y - expected.Y) < 0.01f
                && Mathf.Abs(actual.Z - expected.Z) < 0.01f
                && actual.CreationNumber == expected.CreationNumber;
            placementOk &= ok;
            GD.Print($"[ITEMPAL] 第 {index + 1} 个 {actual.Id} 物品={actual.IsItem} "
                + $"位置=({actual.X:0},{actual.Y:0},{actual.Z:0.00}) 创建号={actual.CreationNumber} -> {(ok ? "通过" : "失败")}");
        }

        if (reloaded.Units != null)
        {
            reloaded.Units.Entries.RemoveRange(before, reloaded.Units.Entries.Count - before);
            reloaded.Save(CleanMap);
        }

        MapDocument cleaned = MapDocument.Load(CleanMap);
        int remaining = cleaned.Units?.Entries.Count ?? -1;
        bool deleteOk = remaining == before;
        GD.Print($"[ITEMPAL] 删除后重读 {remaining} 个,期望 {before} -> {(deleteOk ? "通过" : "失败")}");
        GD.Print($"[ITEMPAL] 结论 放置={(countOk && placementOk ? "通过" : "失败")} 删除={(deleteOk ? "通过" : "失败")}");
    }

    private static int CountItems(W3oUnits units)
    {
        int count = 0;
        foreach (UnitPlacement entry in units.Entries)
        {
            if (entry.IsItem)
            {
                count++;
            }
        }
        return count;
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
                    if (x < 1 || y < 1 || x + 4 >= terrain.Width || y + 2 >= terrain.Height)
                    {
                        continue;
                    }
                    if (IsFlatStrip(terrain, x, y, 3))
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

    private static int NextCreationNumber(W3oUnits units)
    {
        int max = -1;
        foreach (UnitPlacement entry in units.Entries)
        {
            max = Math.Max(max, entry.CreationNumber);
        }
        return max < 0 ? 0 : max + 1;
    }
}