using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class DoodadBrushCheck
{
    public static void Run(DoodadEditController editor, MapDocument document, ViewportPanel view)
    {
        if (editor?.Doodads == null || document.Terrain == null)
        {
            GD.Print("[DOODADBRUSH] 地图没有装饰物或地形,跳过");
            return;
        }

        W3eTerrain terrain = document.Terrain;
        W3oDoodads doodads = editor.Doodads;
        int before = doodads.Entries.Count;

        editor.Placing = true;
        editor.SelectDoodad("ATtr");
        editor.SetRandomRotation(false);
        editor.SetRandomScale(false);
        editor.SetRandomVariation(false);

        int centerX = terrain.Width / 2;
        int centerY = terrain.Height / 2;
        float localX = centerX * MapWorldBuilder.CellSize + MapWorldBuilder.CellSize * 0.5f;
        float localY = centerY * MapWorldBuilder.CellSize + MapWorldBuilder.CellSize * 0.5f;
        Vector3 world = new(
            -localX,
            MapWorldBuilder.HeightAt(terrain, -localX, localY),
            localY);

        editor.Press(world, false, false);
        editor.Release();
        editor.Press(world + new Vector3(0f, 0f, -MapWorldBuilder.CellSize), false, false);
        editor.Release();

        int placed = doodads.Entries.Count - before;
        GD.Print($"[DOODADBRUSH] 点击放置新增 {placed} 个（点击 {editor.SelectedId}） -> {(placed >= 2 ? "通过" : "失败")}");

        var added = new List<DoodadPlacement>();
        for (int index = before; index < doodads.Entries.Count; index++)
        {
            added.Add(doodads.Entries[index]);
        }
        foreach (DoodadPlacement entry in added)
        {
            GD.Print($"[DOODADBRUSH] {entry.Id} 变体={entry.Variation} 角度={entry.Angle:0.000} "
                + $"位置=({entry.X:0},{entry.Y:0},{entry.Z:0.00}) 缩放={entry.ScaleX:0.000} 状态={entry.Flags}");
        }

        if (added.Count > 0)
        {
            editor.Deselect();
            DoodadPlacement target = added[0];
            Vector3 nodeWorld = new(
                terrain.OffsetX - target.X,
                target.Z,
                target.Y - terrain.OffsetY);
            Vector2 screen = view.WorldToScreen(nodeWorld + Vector3.Up * (MapWorldBuilder.CellSize * 0.25f));
            bool picked = editor.Press(nodeWorld, false, false, screen);
            GD.Print($"[DOODADBRUSH] 屏幕拾取 {editor.Selection.Count} 个（无窗口时拾取可能为空） picked={picked}");
            editor.CancelPendingPlace();

            editor.SelectOnly(added);
            float beforeX = target.X;
            Vector3 dragWorld = nodeWorld + new Vector3(-MapWorldBuilder.CellSize * 2f, 0f, 0f);
            editor.Press(nodeWorld, false, true);
            editor.Drag(dragWorld, false, false);
            editor.Release();
            float movedX = target.X - beforeX;
            GD.Print($"[DOODADBRUSH] 拖动位移 {movedX:0.0} 单位 -> {(Mathf.Abs(movedX - MapWorldBuilder.CellSize * 2f) < 0.01f ? "通过" : "失败")}");

            editor.History.Undo();
            GD.Print($"[DOODADBRUSH] 撤销拖动 X={target.X:0.0} -> {(Mathf.Abs(target.X - beforeX) < 0.01f ? "通过" : "失败")}");
        }

        editor.SelectOnly(added);
        editor.SetSelectionAbsoluteHeight(200f);
        float height = added.Count > 0 ? added[0].Z : 0f;
        GD.Print($"[DOODADBRUSH] 设置绝对高度 Z={height:0.00} -> {(Mathf.Abs(height - 200f) < 0.01f ? "通过" : "失败")}");

        editor.History.Undo();
        float undone = added.Count > 0 ? added[0].Z : 0f;
        GD.Print($"[DOODADBRUSH] 撤销高度 Z={undone:0.00} -> {(Mathf.Abs(undone - 200f) > 0.01f ? "通过" : "失败")}");

        bool deleted = editor.DeleteSelection();
        int afterDelete = doodads.Entries.Count;
        GD.Print($"[DOODADBRUSH] 删除选中 剩 {afterDelete} 个 -> {(deleted && afterDelete == before ? "通过" : "失败")}");

        editor.History.Undo();
        int afterUndoDelete = doodads.Entries.Count;
        GD.Print($"[DOODADBRUSH] 撤销删除 回到 {afterUndoDelete} 个 -> {(afterUndoDelete == before + placed ? "通过" : "失败")}");

        editor.History.Undo();
        editor.History.Undo();
        editor.History.Undo();
        int afterUndoPlace = doodads.Entries.Count;
        GD.Print($"[DOODADBRUSH] 撤销移动+两次放置 回到 {afterUndoPlace} 个,期望 {before} -> {(afterUndoPlace == before ? "通过" : "失败")}");

        editor.SetRandomRotation(false);
        editor.SelectDoodad("AOhs");
        editor.Press(world + new Vector3(0f, 0f, MapWorldBuilder.CellSize * 2f), false, false);
        editor.Release();
        DoodadPlacement rotatable = doodads.Entries[^1];
        float angleBefore = rotatable.Angle;
        editor.Deselect();
        editor.SelectOnly(new[] { rotatable });
        Vector3 rotateWorld = new(
            terrain.OffsetX - rotatable.X,
            rotatable.Z,
            rotatable.Y - terrain.OffsetY);
        editor.Press(rotateWorld, false, true);
        editor.Drag(rotateWorld + new Vector3(
            -MapWorldBuilder.CellSize * 3f, 0f, MapWorldBuilder.CellSize * 3f), false, true);
        editor.Release();
        bool rotated = Mathf.Abs(rotatable.Angle - angleBefore) > 0.01f;
        GD.Print($"[DOODADBRUSH] Ctrl 拖拽旋转 {angleBefore:0.000} -> {rotatable.Angle:0.000} -> {(rotated ? "通过" : "失败")}");
        editor.History.Undo();
        GD.Print($"[DOODADBRUSH] 撤销旋转 {rotatable.Angle:0.000} -> {(Mathf.Abs(rotatable.Angle - angleBefore) < 0.001f ? "通过" : "失败")}");
        GD.Print($"[DOODADBRUSH] 结论={(afterUndoPlace == before ? "通过" : "失败")}");

        editor.Placing = false;
    }
}