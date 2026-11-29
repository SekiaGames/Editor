using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class PathingSyncCheck
{
    private static void Compare(string label, W3mPathing original, W3mPathing generated)
    {
        long same = 0;
        long total = 0;
        var mismatches = new Dictionary<(byte Actual, byte Generated), long>();
        for (int y = 0; y < original.Height; y++)
        {
            for (int x = 0; x < original.Width; x++)
            {
                byte actual = original.At(x, y);
                byte value = generated.At(x, y);
                total++;
                if (actual == value)
                {
                    same++;
                    continue;
                }
                var key = (actual, value);
                mismatches.TryGetValue(key, out long count);
                mismatches[key] = count + 1;
            }
        }
        GD.Print($"[PATHING] {label} 与原始 war3map.wpm 逐格一致 {same}/{total} = "
            + $"{(total == 0 ? 0 : 100.0 * same / total):0.00}%");
        var list = new List<KeyValuePair<(byte Actual, byte Generated), long>>(mismatches);
        list.Sort((left, right) => right.Value.CompareTo(left.Value));
        for (int index = 0; index < Math.Min(4, list.Count); index++)
        {
            GD.Print($"[PATHING]   原始 0x{list[index].Key.Actual:X2} 生成 0x{list[index].Key.Generated:X2}"
                + $" 差 {list[index].Value} 格");
        }
    }

    public static void Run(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            GD.PrintErr($"[PATHING] 找不到地图文件: {path}");
            return;
        }

        MapDocument document = MapDocument.Load(path);
        W3eTerrain terrain = document.Terrain;
        byte[] originalBytes = document.Find("war3map.wpm");
        W3mPathing original = originalBytes == null ? null : W3mPathing.Parse(originalBytes);
        var settings = new TerrainBrushSettings();
        var tiles = new Rect2I(0, 0, terrain.Width - 1, terrain.Height - 1);

        GD.Print($"[PATHING] {Path.GetFileName(path)} 地形 {terrain.Width}x{terrain.Height} "
            + $"wpm {(original == null ? "无" : $"{original.Width}x{original.Height}")}");

        TerrainPathingSync.Commit(document, settings, tiles, null);
        W3mPathing terrainOnly = document.Pathing;
        W3mPathing generated = document.ComposePathing();
        if (original != null && generated != null
            && original.Width == generated.Width && original.Height == generated.Height)
        {
            Compare("地形", original, terrainOnly);
            int stamped = 0;
            byte[] bits = document.ObjectPathing();
            if (bits != null)
            {
                foreach (byte cell in bits)
                {
                    if (cell != 0)
                    {
                        stamped++;
                    }
                }
            }
            GD.Print($"[PATHING] 脚印层 {stamped} 格（原始地图不含对象寻路，不参与逐格比对）");
        }

        if (document.Doodads == null)
        {
            GD.Print("[PATHING] 这张图没有 war3map.doo");
            return;
        }

        long heightSame = 0;
        long doodads = 0;
        double sumAbs = 0;
        foreach (DoodadPlacement entry in document.Doodads.Entries)
        {
            if (entry.Hidden || entry.Dead)
            {
                continue;
            }
            doodads++;
            float height = MapWorldBuilder.HeightAt(terrain,
                -(entry.X - terrain.OffsetX), entry.Y - terrain.OffsetY);
            double delta = Math.Abs(height - entry.Z);
            sumAbs += delta;
            if (delta <= 0.05)
            {
                heightSame++;
            }
        }
        GD.Print($"[PATHING] 装饰物 {doodads} 个,原始 Z 与地形高度一致 {heightSame} 个 = "
            + $"{(doodads == 0 ? 0 : 100.0 * heightSame / doodads):0.00}%,"
            + $"平均偏差 {(doodads == 0 ? 0 : sumAbs / doodads):0.000}");
    }
}
