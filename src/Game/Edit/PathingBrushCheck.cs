using Godot;
using System;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class PathingBrushCheck
{
    private const string TempMap = "/tmp/pathing-brush-check.gmap";

    public static void Run(string path)
    {
        MapDocument document = MapDocument.Load(path);
        if (document.Terrain == null)
        {
            GD.Print("[PATHBRUSH] 地图没有地形,跳过");
            return;
        }

        var editor = new PathingEditController(document, null);
        editor.EnsurePathing();
        W3mPathing pathing = document.Pathing;
        if (pathing == null)
        {
            GD.Print("[PATHBRUSH] 寻路图创建失败");
            return;
        }

        var original = new byte[pathing.Cells.Length];
        Array.Copy(pathing.Cells, original, original.Length);

        editor.Placing = true;
        editor.SetShape(PathingBrushShape.Square);
        editor.SetSize(5);

        (int tileX, int tileY) = FindFlatSpot(document.Terrain);
        int centerX = tileX * 4 + 2;
        int centerY = tileY * 4 + 2;
        Vector3 world = new(
            document.Terrain.OffsetX - (tileX + 0.5f) * MapWorldBuilder.CellSize,
            0f,
            (tileY + 0.5f) * MapWorldBuilder.CellSize - document.Terrain.OffsetY);

        editor.SetOperation(PathingBrushOperation.Replace);
        editor.SetKind(true, false, false);
        editor.Press(world);
        editor.Release();
        bool replaceOk = CheckArea(pathing, centerX, centerY, W3mPathing.Unwalkable);
        GD.Print($"[PATHBRUSH] 替换不可行走 中心=0x{pathing.At(centerX, centerY):X2} -> {(replaceOk ? "通过" : "失败")}");

        editor.SetOperation(PathingBrushOperation.Add);
        editor.SetKind(false, true, false);
        editor.Press(world);
        editor.Release();
        byte added = pathing.At(centerX, centerY);
        bool addOk = (added & 0x0E) == (W3mPathing.Unwalkable | W3mPathing.Unflyable);
        GD.Print($"[PATHBRUSH] 添加不可飞行 中心=0x{added:X2} -> {(addOk ? "通过" : "失败")}");

        editor.SetOperation(PathingBrushOperation.Remove);
        editor.SetKind(true, false, false);
        editor.Press(world);
        editor.Release();
        byte removed = pathing.At(centerX, centerY);
        bool removeOk = (removed & 0x0E) == W3mPathing.Unflyable;
        GD.Print($"[PATHBRUSH] 移除不可行走 中心=0x{removed:X2} -> {(removeOk ? "通过" : "失败")}");

        document.History.Undo();
        document.History.Undo();
        document.History.Undo();
        bool undoOk = SameCells(pathing, original);
        GD.Print($"[PATHBRUSH] 撤销三次 还原原始寻路图 -> {(undoOk ? "通过" : "失败")}");

        document.History.Redo();
        document.History.Redo();
        document.History.Redo();
        bool redoOk = (pathing.At(centerX, centerY) & 0x0E) == W3mPathing.Unflyable;
        GD.Print($"[PATHBRUSH] 重做三次 中心=0x{pathing.At(centerX, centerY):X2} -> {(redoOk ? "通过" : "失败")}");

        document.Save(TempMap);
        MapDocument reloaded = MapDocument.Load(TempMap);
        byte persisted = reloaded.Pathing?.At(centerX, centerY) ?? 0;
        bool saveOk = (persisted & 0x0E) == W3mPathing.Unflyable;
        GD.Print($"[PATHBRUSH] 写回重读 中心=0x{persisted:X2} -> {(saveOk ? "通过" : "失败")}");
        GD.Print($"[PATHBRUSH] 结论={(replaceOk && addOk && removeOk && undoOk && redoOk && saveOk ? "通过" : "失败")}");

        editor.Placing = false;
    }

    private static bool CheckArea(W3mPathing pathing, int centerX, int centerY, byte expected)
    {
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                if ((pathing.At(centerX + dx, centerY + dy) & 0x0E) != expected)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool SameCells(W3mPathing pathing, byte[] expected)
    {
        for (int index = 0; index < expected.Length; index++)
        {
            if (pathing.Cells[index] != expected[index])
            {
                return false;
            }
        }
        return true;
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
                    if (x < 2 || y < 2 || x + 2 >= terrain.Width || y + 2 >= terrain.Height)
                    {
                        continue;
                    }
                    if (IsFlatStrip(terrain, x, y, 2))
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
}