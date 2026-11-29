using Godot;
using System;
using System.IO;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.Edit;

public static class TerrainPathingStrokeCheck
{
    public static void Run(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            GD.PrintErr($"[STROKE] 找不到地图文件: {path}");
            return;
        }

        MapDocument document = MapDocument.Load(path);
        W3eTerrain terrain = document.Terrain;
        W3mPathing before = ClonePathing(document.ComposePathing());
        var editor = new TerrainEditController(document, null);
        TerrainBrushSettings settings = editor.Settings;
        settings.ApplyTexture = false;
        settings.ApplyHeight = false;
        settings.ApplyCliff = true;
        settings.CliffMode = TerrainCliffMode.RaiseOne;
        settings.Size = 5;
        settings.CliffIndex = 0;

        Vector2I center = FindFlatGround(terrain);
        Vector2I next = new(center.X + 2, center.Y + 1);
        editor.BeginStroke(center);
        editor.DragStroke(next);
        editor.EndStroke();

        int changed = CountDiff(before, document.ComposePathing());
        GD.Print($"[STROKE] 笔刷 ({center.X},{center.Y})->({next.X},{next.Y}) 寻路变化 {changed} 格");
        if (changed <= 0)
        {
            GD.Print("[STROKE] FAIL 笔画结束后寻路没有变化");
            return;
        }

        W3mPathing stroked = ClonePathing(document.ComposePathing());
        document.History.Undo();
        bool undoOk = CountDiff(before, document.ComposePathing()) == 0;
        document.History.Redo();
        bool redoOk = CountDiff(stroked, document.ComposePathing()) == 0;
        GD.Print($"[STROKE] 撤销还原={(undoOk ? "是" : "否")} 重做还原={(redoOk ? "是" : "否")}");

        string target = Path.Combine(Path.GetTempPath(), "terrain-stroke-check.gmap");
        document.Save(target);
        MapDocument reloaded = MapDocument.Load(target);
        bool saveOk = CountDiff(stroked, reloaded.ComposePathing()) == 0;
        reloaded.Release();
        File.Delete(target);

        GD.Print($"[STROKE] 落盘重读一致={(saveOk ? "是" : "否")} "
            + $"结论={(undoOk && redoOk && saveOk ? "通过" : "失败")}");

        RunFootprintBake(document);
        RunMissingPathing(document, editor, settings, next);
    }

    private static void RunFootprintBake(MapDocument document)
    {
        document.InvalidateObjectPathing();
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        byte[] bits = document.ObjectPathing();
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        int stamped = 0;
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
        int unitMasks = 0;
        int doodadMasks = 0;
        if (document.Units != null)
        {
            foreach (UnitPlacement entry in document.Units.Entries)
            {
                if (PathingFootprint.UnitMask(document, entry.Id) != null)
                {
                    unitMasks++;
                }
            }
        }
        if (document.Doodads != null)
        {
            foreach (DoodadPlacement entry in document.Doodads.Entries)
            {
                if (PathingFootprint.DoodadMask(document, entry) != null)
                {
                    doodadMasks++;
                }
            }
        }
        GD.Print($"[STROKE] 脚印 装饰物 {doodadMasks}/{document.Doodads?.Entries.Count ?? 0} "
            + $"单位 {unitMasks}/{document.Units?.Entries.Count ?? 0} 覆盖 {stamped} 格 计算 {ms:0.0} ms");
        if (stamped == 0)
        {
            GD.Print("[STROKE] FAIL 脚印没有产生任何格");
            return;
        }

        string target = Path.Combine(Path.GetTempPath(), "terrain-footprint-check.gmap");
        document.Save(target);
        MapDocument reloaded = MapDocument.Load(target);
        W3mPathing merged = W3mPathing.Parse(reloaded.Find("war3map.wpm"));
        bool mergedOk = merged != null && MatchMerged(document, bits, merged);
        GD.Print($"[STROKE] 落盘 wpm 含脚印={(mergedOk ? "是" : "否")}");
        reloaded.Release();

        byte[] doodadBase = bits;
        int doodadCleared = 0;
        string doodadId = "";
        DoodadPlacement removedDoodad = null;
        if (document.Doodads != null)
        {
            for (int index = 0; index < document.Doodads.Entries.Count && removedDoodad == null; index++)
            {
                DoodadPlacement candidate = document.Doodads.Entries[index];
                document.Doodads.Entries.RemoveAt(index);
                document.InvalidateObjectPathing();
                byte[] after = document.ObjectPathing();
                int cleared = CountCleared(doodadBase, after);
                if (cleared > 0)
                {
                    removedDoodad = candidate;
                    doodadCleared = cleared;
                    doodadId = candidate.Id;
                    doodadBase = after;
                }
                else
                {
                    document.Doodads.Entries.Insert(index, candidate);
                    document.InvalidateObjectPathing();
                }
            }
        }
        bool doodadOk = false;
        if (removedDoodad != null)
        {
            document.Save(target);
            MapDocument again = MapDocument.Load(target);
            W3mPathing mergedAfter = W3mPathing.Parse(again.Find("war3map.wpm"));
            doodadOk = mergedAfter != null && MatchMerged(document, doodadBase, mergedAfter);
            again.Release();
            document.Doodads.Entries.Add(removedDoodad);
            document.InvalidateObjectPathing();
        }
        GD.Print($"[STROKE] 删除装饰物 {doodadId} 清除 {doodadCleared} 格 落盘同步={(doodadOk ? "是" : "否")}");

        byte[] unitBase = document.ObjectPathing();
        int unitCleared = 0;
        string unitId = "";
        UnitPlacement removedUnit = null;
        if (document.Units != null)
        {
            for (int index = 0; index < document.Units.Entries.Count && removedUnit == null; index++)
            {
                UnitPlacement candidate = document.Units.Entries[index];
                document.Units.Entries.RemoveAt(index);
                document.InvalidateObjectPathing();
                byte[] after = document.ObjectPathing();
                int cleared = CountCleared(unitBase, after);
                if (cleared > 0)
                {
                    removedUnit = candidate;
                    unitCleared = cleared;
                    unitId = candidate.Id;
                    unitBase = after;
                }
                else
                {
                    document.Units.Entries.Insert(index, candidate);
                    document.InvalidateObjectPathing();
                }
            }
        }
        bool unitOk = false;
        if (removedUnit != null)
        {
            document.Save(target);
            MapDocument again = MapDocument.Load(target);
            W3mPathing mergedAfter = W3mPathing.Parse(again.Find("war3map.wpm"));
            unitOk = mergedAfter != null && MatchMerged(document, unitBase, mergedAfter);
            again.Release();
            document.Units.Entries.Add(removedUnit);
            document.InvalidateObjectPathing();
        }
        GD.Print($"[STROKE] 删除单位 {unitId} 清除 {unitCleared} 格 落盘同步={(unitOk ? "是" : "否")}");

        DoodadPlacement template = null;
        if (document.Doodads != null)
        {
            foreach (DoodadPlacement entry in document.Doodads.Entries)
            {
                if (PathingFootprint.DoodadMask(document, entry) != null)
                {
                    template = entry;
                    break;
                }
            }
        }
        bool placeOk = false;
        if (template != null)
        {
            byte[] baseBits = document.ObjectPathing();
            int width = document.Pathing.Width;
            int height = document.Pathing.Height;
            int spotX = -1;
            int spotY = -1;
            for (int cellY = 4; cellY < height - 6 && spotX < 0; cellY += 4)
            {
                for (int cellX = 4; cellX < width - 6; cellX += 4)
                {
                    bool free = true;
                    for (int y = -2; y < 2 && free; y++)
                    {
                        for (int x = -2; x < 2 && free; x++)
                        {
                            if (baseBits[(cellY + y) * width + cellX + x] != 0)
                            {
                                free = false;
                            }
                        }
                    }
                    if (free)
                    {
                        spotX = cellX;
                        spotY = cellY;
                        break;
                    }
                }
            }

            if (spotX >= 0)
            {
                var placed = new DoodadPlacement
                {
                    Id = template.Id,
                    Variation = template.Variation,
                    X = spotX * PathingFootprint.CellSize + document.Terrain.OffsetX,
                    Y = spotY * PathingFootprint.CellSize + document.Terrain.OffsetY,
                    Z = template.Z,
                    Angle = template.Angle,
                    ScaleX = template.ScaleX,
                    ScaleY = template.ScaleY,
                    ScaleZ = template.ScaleZ,
                    Flags = 2,
                    Life = template.Life,
                };
                document.Doodads.Entries.Add(placed);
                document.InvalidateObjectPathing();
                byte[] withPlaced = document.ObjectPathing();
                int gained = CountCleared(withPlaced, baseBits);
                document.Save(target);
                MapDocument again = MapDocument.Load(target);
                W3mPathing mergedPlaced = W3mPathing.Parse(again.Find("war3map.wpm"));
                placeOk = gained > 0 && mergedPlaced != null && MatchMerged(document, withPlaced, mergedPlaced);
                again.Release();
                document.Doodads.Entries.Remove(placed);
                document.InvalidateObjectPathing();
                GD.Print($"[STROKE] 新增装饰物 {placed.Id} 于格({spotX},{spotY}) 增加 {gained} 格 "
                    + $"落盘同步={(placeOk ? "是" : "否")}");
            }
        }

        File.Delete(target);
        GD.Print($"[STROKE] 脚印烘焙 结论={(mergedOk && doodadOk && unitOk && placeOk ? "通过" : "失败")}");
    }

    private static int CountCleared(byte[] before, byte[] after)
    {
        int cleared = 0;
        for (int index = 0; index < before.Length; index++)
        {
            if ((before[index] & ~after[index]) != 0)
            {
                cleared++;
            }
        }
        return cleared;
    }

    private static bool MatchMerged(MapDocument document, byte[] bits, W3mPathing merged)
    {
        if (bits == null || merged == null || document.Pathing == null)
        {
            return false;
        }
        if (merged.Width != document.Pathing.Width || merged.Height != document.Pathing.Height)
        {
            return false;
        }
        for (int index = 0; index < merged.Cells.Length; index++)
        {
            byte expected = (byte)(document.Pathing.Cells[index] | bits[index]);
            if (merged.Cells[index] != expected)
            {
                return false;
            }
        }
        return true;
    }

    private static void RunMissingPathing(MapDocument document, TerrainEditController editor,
        TerrainBrushSettings settings, Vector2I tile)
    {
        document.SetPathing(null);
        editor.BeginStroke(tile);
        editor.EndStroke();
        W3mPathing created = document.Pathing;
        if (created == null || created.Width <= 0)
        {
            GD.Print("[STROKE] FAIL 没有 war3map.wpm 的地图没有生成寻路");
            return;
        }

        W3mPathing stroked = ClonePathing(document.ComposePathing());
        document.History.Undo();
        bool undoOk = document.Pathing == null;
        document.History.Redo();
        bool redoOk = document.Pathing != null && CountDiff(stroked, document.ComposePathing()) == 0;

        string target = Path.Combine(Path.GetTempPath(), "terrain-stroke-missing-wpm.gmap");
        document.Save(target);
        MapDocument reloaded = MapDocument.Load(target);
        bool saveOk = reloaded.Pathing != null && CountDiff(stroked, reloaded.ComposePathing()) == 0;
        reloaded.Release();
        File.Delete(target);

        GD.Print($"[STROKE] 缺 wpm 生成 {created.Width}x{created.Height} 撤销移除={(undoOk ? "是" : "否")} "
            + $"重做还原={(redoOk ? "是" : "否")} 落盘重读一致={(saveOk ? "是" : "否")} "
            + $"结论={(undoOk && redoOk && saveOk ? "通过" : "失败")}");
    }

    private static W3mPathing ClonePathing(W3mPathing source)
    {
        if (source == null)
        {
            return null;
        }
        W3mPathing clone = W3mPathing.Create(source.Width, source.Height);
        for (int y = 0; y < source.Height; y++)
        {
            for (int x = 0; x < source.Width; x++)
            {
                clone.SetCell(x, y, source.At(x, y));
            }
        }
        return clone;
    }

    private static int CountDiff(W3mPathing before, W3mPathing after)
    {
        if (before == null || after == null || before.Width != after.Width || before.Height != after.Height)
        {
            return -1;
        }
        int count = 0;
        for (int y = 0; y < before.Height; y++)
        {
            for (int x = 0; x < before.Width; x++)
            {
                if (before.At(x, y) != after.At(x, y))
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static Vector2I FindFlatGround(W3eTerrain terrain)
    {
        for (int y = 10; y < terrain.Height - 10; y += 3)
        {
            for (int x = 10; x < terrain.Width - 10; x += 3)
            {
                int layer = terrain.Corners[y * terrain.Width + x].LayerHeight;
                bool flat = true;
                for (int dy = -6; dy <= 6 && flat; dy++)
                {
                    for (int dx = -6; dx <= 6 && flat; dx++)
                    {
                        W3eTerrain.Corner corner = terrain.Corners[(y + dy) * terrain.Width + x + dx];
                        if (corner.LayerHeight != layer || corner.HasWater || corner.Boundary)
                        {
                            flat = false;
                        }
                    }
                }
                if (flat)
                {
                    return new Vector2I(x, y);
                }
            }
        }
        return new Vector2I(terrain.Width / 2, terrain.Height / 2);
    }
}
