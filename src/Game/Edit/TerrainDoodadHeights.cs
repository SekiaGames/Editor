using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class TerrainDoodadHeights
{
    public static DoodadHeightEditAction Commit(W3eTerrain terrain, W3oDoodads doodads, Rect2I tiles, Action refresh)
    {
        if (doodads == null || doodads.Entries.Count == 0)
        {
            return null;
        }

        float offsetX = terrain.OffsetX;
        float offsetY = terrain.OffsetY;
        int lastTileX = tiles.Position.X + tiles.Size.X;
        int lastTileY = tiles.Position.Y + tiles.Size.Y;
        var entries = new List<DoodadPlacement>();
        var before = new List<float>();
        var after = new List<float>();
        foreach (DoodadPlacement entry in doodads.Entries)
        {
            int tileX = Mathf.FloorToInt((entry.X - offsetX) / MapWorldBuilder.CellSize);
            int tileY = Mathf.FloorToInt((entry.Y - offsetY) / MapWorldBuilder.CellSize);
            if (tileX < tiles.Position.X || tileX >= lastTileX || tileY < tiles.Position.Y || tileY >= lastTileY)
            {
                continue;
            }

            float height = MapWorldBuilder.HeightAt(terrain, -(entry.X - offsetX), entry.Y - offsetY);
            if (Mathf.Abs(height - entry.Z) < 0.001f)
            {
                continue;
            }
            entries.Add(entry);
            before.Add(entry.Z);
            after.Add(height);
            entry.Z = height;
        }

        if (entries.Count == 0)
        {
            return null;
        }
        return new DoodadHeightEditAction(entries.ToArray(), before.ToArray(), after.ToArray(), refresh);
    }
}
