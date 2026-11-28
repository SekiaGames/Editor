using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class UnitPaletteCheck
{
    private const string TempMap = "/tmp/unit-palette-check.gmap";
    private const string CleanMap = "/tmp/unit-palette-check-clean.gmap";
    private static readonly string[] SampleIds = { "hfoo", "hpea", "Hamg", "opeo", "ugar", "ewsp" };

    public static void Run(string path)
    {
        MapDocument document = MapDocument.Load(path);
        if (document.Units == null || document.Terrain == null)
        {
            GD.Print("[UNITPAL] 地图没有单位或地形,跳过");
            return;
        }

        W3eTerrain terrain = document.Terrain;
        W3oUnits units = document.Units;
        int before = units.Entries.Count;
        GD.Print($"[UNITPAL] 原始单位 {before} 个,地形 {terrain.Width}x{terrain.Height}");

        foreach (string id in SampleIds)
        {
            GD.Print($"[UNITPAL] 名称 {id} = {ResolveName(id)}");
        }

        for (int i = 0; i < Math.Min(4, units.Entries.Count); i++)
        {
            UnitPlacement probe = units.Entries[i];
            if (probe.IsStartingLocation) continue;
            float h1 = MapWorldBuilder.HeightAt(terrain, -probe.X, probe.Y);
            float h2 = MapWorldBuilder.HeightAt(terrain, -(probe.X - terrain.OffsetX), probe.Y - terrain.OffsetY);
            GD.Print($"[UNITPAL] 单位 {probe.Id} 记录Z={probe.Z:0.00} 无偏移={h1:0.00} 含偏移={h2:0.00}");
        }

        (int spotX, int spotY) = FindFlatSpot(terrain);
        GD.Print($"[UNITPAL] 放置位置 tile=({spotX},{spotY})");

        var brush = new UnitEditController(document, null);
        brush.SelectUnit("hfoo", false);
        float openX = 0f - (spotX + 0.5f) * MapWorldBuilder.CellSize;
        float openZ = (spotY + 0.5f) * MapWorldBuilder.CellSize;
        string openError = brush.CheckPlacement(new Vector3(openX, 0f, openZ));
        GD.Print($"[UNITPAL] 空地碰撞/寻路 -> {(openError == null ? "通过" : "失败:" + openError)}");

        string blockedReason = FindPathingBlock(brush, document, out Vector3 blockedWorld);
        GD.Print($"[UNITPAL] 寻路阻挡点 世界=({blockedWorld.X:0},{blockedWorld.Z:0}) -> {(blockedReason == "地形或寻路不可走" ? "通过" : "失败:" + blockedReason)}");

        string unitReason = null;
        foreach (UnitPlacement other in units.Entries)
        {
            if (other.IsItem || other.Id == "sloc")
            {
                continue;
            }
            unitReason = brush.CheckPlacement(new Vector3(
                terrain.OffsetX - other.X, 0f, other.Y - terrain.OffsetY));
            if (unitReason != null)
            {
                break;
            }
        }
        GD.Print($"[UNITPAL] 与已有单位重叠 -> {(unitReason == "与已有单位重叠" ? "通过" : "失败:" + (unitReason ?? "未阻挡"))}");

        var placed = new List<UnitPlacement>();
        int creation = NextCreationNumber(units);
        for (int i = 0; i < 3; i++)
        {
            float worldX = 0f - (spotX + i) * MapWorldBuilder.CellSize;
            float worldZ = spotY * MapWorldBuilder.CellSize;
            float mapX = terrain.OffsetX - worldX;
            float mapY = terrain.OffsetY + worldZ;
            var entry = new UnitPlacement
            {
                Id = "hfoo",
                X = mapX,
                Y = mapY,
                Z = MapWorldBuilder.PickHeightAt(terrain, worldX, worldZ),
                Player = 0,
                CreationNumber = creation + i,
            };
            units.Entries.Add(entry);
            placed.Add(entry);
        }

        document.Save(TempMap);
        MapDocument reloaded = MapDocument.Load(TempMap);
        int after = reloaded.Units?.Entries.Count ?? -1;
        bool countOk = after == before + 3;
        GD.Print($"[UNITPAL] 写回后重读 {after} 个,期望 {before + 3} -> {(countOk ? "通过" : "失败")}");

        bool placementOk = countOk;
        for (int i = 0; i < placed.Count && countOk; i++)
        {
            UnitPlacement expected = placed[i];
            UnitPlacement actual = reloaded.Units.Entries[before + i];
            bool ok = actual.Id == expected.Id
                && Mathf.Abs(actual.X - expected.X) < 0.01f
                && Mathf.Abs(actual.Y - expected.Y) < 0.01f
                && Mathf.Abs(actual.Z - expected.Z) < 0.01f
                && actual.CreationNumber == expected.CreationNumber;
            placementOk &= ok;
            GD.Print($"[UNITPAL] 第 {i + 1} 个 {actual.Id} 位置=({actual.X:0},{actual.Y:0},{actual.Z:0.00}) 期望 Z={expected.Z:0.00} -> {(ok ? "通过" : "失败")}");
        }

        if (reloaded.Units != null)
        {
            reloaded.Units.Entries.RemoveRange(before, reloaded.Units.Entries.Count - before);
            reloaded.Save(CleanMap);
        }

        MapDocument cleaned = MapDocument.Load(CleanMap);
        int remaining = cleaned.Units?.Entries.Count ?? -1;
        bool deleteOk = remaining == before;
        GD.Print($"[UNITPAL] 删除后重读 {remaining} 个,期望 {before} -> {(deleteOk ? "通过" : "失败")}");
        GD.Print($"[UNITPAL] 结论 放置={(countOk && placementOk ? "通过" : "失败")} 删除={(deleteOk ? "通过" : "失败")}");
    }

    private static string FindPathingBlock(UnitEditController brush, MapDocument document, out Vector3 world)
    {
        world = Vector3.Zero;
        W3mPathing pathing = document.Pathing;
        if (pathing == null)
        {
            return "没有寻路图";
        }
        int centerX = pathing.Width / 2;
        int centerY = pathing.Height / 2;
        for (int radius = 1; radius < Math.Min(pathing.Width, pathing.Height) / 2; radius++)
        {
            for (int y = centerY - radius; y <= centerY + radius; y++)
            {
                for (int x = centerX - radius; x <= centerX + radius; x++)
                {
                    if ((pathing.At(x, y) & W3mPathing.Unwalkable) == 0)
                    {
                        continue;
                    }
                    float mapX = (x + 0.5f) * MapWorldBuilder.CellSize * 0.25f;
                    float mapY = (y + 0.5f) * MapWorldBuilder.CellSize * 0.25f;
                    world = new Vector3(document.Terrain.OffsetX - mapX, 0f, mapY - document.Terrain.OffsetY);
                    string reason = brush.CheckPlacement(world);
                    if (reason == "地形或寻路不可走")
                    {
                        return reason;
                    }
                }
            }
        }
        return null;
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

    private static string ResolveName(string id)
    {
        SlkTable ui = War3Tables.UnitUI();
        int uiRow = ui.FindRow("unitUIID", id);
        if (uiRow < 0)
        {
            return id;
        }

        SlkTable unitTable = War3Tables.UnitData();
        int unitRow = unitTable.FindRow("unitID", id);
        string race = unitRow >= 0 ? unitTable.Get(unitRow, "race") : null;
        return War3Texts.TryGet(UnitEditController.RaceTextTable(race), id + ".Name", out string name)
            ? name
            : ui.Get(uiRow, "name") ?? id;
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