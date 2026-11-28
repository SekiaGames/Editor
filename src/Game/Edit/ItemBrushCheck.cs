using Godot;
using System;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class ItemBrushCheck
{
    public static void Run(UnitEditController editor, MapDocument document)
    {
        if (editor?.Units == null || document.Terrain == null)
        {
            GD.Print("[ITEMBRUSH] 地图没有单位或地形,跳过");
            return;
        }

        W3eTerrain terrain = document.Terrain;
        int before = editor.ItemCount;

        editor.SelectItem("phea");
        editor.SetAddMode(true);
        editor.Placing = true;

        int centerX = terrain.Width / 2;
        int centerY = terrain.Height / 2;
        float mapX = centerX * MapWorldBuilder.CellSize + MapWorldBuilder.CellSize * 0.5f;
        float mapY = centerY * MapWorldBuilder.CellSize + MapWorldBuilder.CellSize * 0.5f;
        float worldX = terrain.OffsetX - mapX;
        float worldZ = mapY - terrain.OffsetY;
        Vector3 world = new(worldX, MapWorldBuilder.HeightAt(terrain, worldX, worldZ), worldZ);

        bool placed = editor.PlaceAt(world);
        int afterPlace = editor.ItemCount;
        GD.Print($"[ITEMBRUSH] 放置 phea {before} -> {afterPlace} -> {(placed && afterPlace == before + 1 ? "通过" : "失败")}");

        UnitPlacement entry = editor.Selected;
        bool itemOk = entry != null && entry.IsItem && entry.Id == "phea" && Mathf.Abs(entry.Angle) < 0.001f && entry.Player == 0;
        GD.Print($"[ITEMBRUSH] 记录 IsItem={entry?.IsItem} 角度={entry?.Angle:0.000} 玩家={entry?.Player} -> {(itemOk ? "通过" : "失败")}");

        bool deleted = editor.DeleteSelected();
        int afterDelete = editor.ItemCount;
        GD.Print($"[ITEMBRUSH] 删除选中 {afterPlace} -> {afterDelete} -> {(deleted && afterDelete == before ? "通过" : "失败")}");

        editor.History.Undo();
        int afterUndoDelete = editor.ItemCount;
        GD.Print($"[ITEMBRUSH] 撤销删除 {afterDelete} -> {afterUndoDelete} -> {(afterUndoDelete == before + 1 ? "通过" : "失败")}");

        editor.History.Undo();
        int afterUndoPlace = editor.ItemCount;
        GD.Print($"[ITEMBRUSH] 撤销放置 {afterUndoDelete} -> {afterUndoPlace},期望 {before} -> {(afterUndoPlace == before ? "通过" : "失败")}");
        GD.Print($"[ITEMBRUSH] 结论={(afterUndoPlace == before ? "通过" : "失败")}");

        editor.Placing = false;
    }
}