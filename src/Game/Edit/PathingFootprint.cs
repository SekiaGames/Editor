using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.Edit;

public static class PathingFootprint
{
    public const float CellSize = 32f;

    public static byte[] ForMap(MapDocument document, int width, int height)
    {
        var bits = new byte[width * height];
        float offsetX = document.Terrain?.OffsetX ?? 0f;
        float offsetY = document.Terrain?.OffsetY ?? 0f;
        var cache = new Dictionary<string, DoodadPathingMask>(StringComparer.OrdinalIgnoreCase);
        if (document.Doodads != null)
        {
            SlkTable destructables = War3Tables.DestructableData();
            SlkTable doodads = War3Tables.Doodads();
            foreach (DoodadPlacement entry in document.Doodads.Entries)
            {
                string key = (entry.Dead ? "dead:" : "live:") + entry.Id;
                if (!cache.TryGetValue(key, out DoodadPathingMask mask))
                {
                    mask = DoodadMask(document, destructables, doodads, entry);
                    cache[key] = mask;
                }
                Stamp(bits, width, height, mask, DoodadFootprintRules.Degrees(entry.Angle), entry.X - offsetX,
                    entry.Y - offsetY);
            }
        }
        if (document.Units != null)
        {
            SlkTable units = War3Tables.UnitData();
            foreach (UnitPlacement entry in document.Units.Entries)
            {
                if (!cache.TryGetValue("unit:" + entry.Id, out DoodadPathingMask mask))
                {
                    mask = UnitMask(document, units, entry.Id);
                    cache["unit:" + entry.Id] = mask;
                }
                Stamp(bits, width, height, mask, DoodadFootprintRules.Degrees(entry.Angle), entry.X - offsetX,
                    entry.Y - offsetY);
            }
        }
        return bits;
    }

    public static void Stamp(byte[] bits, int width, int height, DoodadPathingMask mask, int rotationDegrees,
        float worldX, float worldY)
    {
        VisitCells(mask, rotationDegrees, worldX, worldY, (cellX, cellY, value) =>
        {
            if (cellX < 0 || cellY < 0 || cellX >= width || cellY >= height)
            {
                return;
            }
            bits[cellY * width + cellX] |= ToPathingBits(value);
        });
    }

    public static void VisitCells(DoodadPathingMask mask, int rotationDegrees, float worldX, float worldY,
        Action<int, int, DoodadPathingBits> visit)
    {
        if (mask == null || mask.Cells == null || visit == null)
        {
            return;
        }
        int rotation = DoodadFootprintRules.QuantizeDegrees(rotationDegrees);
        int rotatedWidth = rotation % 180 != 0 ? mask.Height : mask.Width;
        int rotatedHeight = rotation % 180 != 0 ? mask.Width : mask.Height;
        int centerX = (int)MathF.Floor(worldX / CellSize);
        int centerY = (int)MathF.Floor(worldY / CellSize);
        for (int j = 0; j < mask.Height; j++)
        {
            for (int i = 0; i < mask.Width; i++)
            {
                DoodadPathingBits value = mask.Cells[(mask.Height - 1 - j) * mask.Width + i];
                if (value == DoodadPathingBits.None)
                {
                    continue;
                }
                int x = i;
                int y = j;
                switch (rotation)
                {
                    case 90:
                        x = mask.Height - 1 - j;
                        y = i;
                        break;
                    case 180:
                        x = mask.Width - 1 - i;
                        y = mask.Height - 1 - j;
                        break;
                    case 270:
                        x = j;
                        y = mask.Width - 1 - i;
                        break;
                }
                visit(centerX + x - rotatedWidth / 2, centerY + y - rotatedHeight / 2, value);
            }
        }
    }

    public static DoodadPathingMask DoodadMask(MapDocument document, DoodadPlacement entry)
    {
        return DoodadMask(document, War3Tables.DestructableData(), War3Tables.Doodads(), entry);
    }

    private static DoodadPathingMask DoodadMask(MapDocument document, SlkTable destructables, SlkTable doodads,
        DoodadPlacement entry)
    {
        int row = destructables.FindRow("DestructableID", entry.Id);
        if (row >= 0)
        {
            string field = entry.Dead ? "bptd" : "bptx";
            string column = entry.Dead ? "pathTexDeath" : "pathTex";
            string pathTex = OverrideText(document, W3xObjectData.DestructableFile, entry.Id, field)
                ?? Normalize(destructables.Get(row, column));
            return DoodadPathingMasks.Get(pathTex);
        }

        if (entry.Dead)
        {
            return null;
        }
        row = doodads.FindRow("doodID", entry.Id);
        if (row < 0)
        {
            return null;
        }
        string value = OverrideText(document, W3xObjectData.DoodadFile, entry.Id, "dptx")
            ?? Normalize(doodads.Get(row, "pathTex"));
        return DoodadPathingMasks.Get(value);
    }

    public static DoodadPathingMask UnitMask(MapDocument document, string id)
    {
        return UnitMask(document, War3Tables.UnitData(), id);
    }

    private static DoodadPathingMask UnitMask(MapDocument document, SlkTable units, string id)
    {
        if (!units.HasColumn("pathTex"))
        {
            return null;
        }

        string searchId = id;
        string pathTex = OverrideText(document, W3xObjectData.UnitFile, id, "upat");
        if (pathTex == null && document.ObjectData.TryGetValue(W3xObjectData.UnitFile, out W3xObjectData objects))
        {
            searchId = objects.ResolveBaseId(id);
        }

        if (pathTex == null)
        {
            int row = units.FindRow("unitID", searchId);
            if (row < 0)
            {
                return null;
            }
            pathTex = Normalize(units.Get(row, "pathTex"));
        }
        return DoodadPathingMasks.Get(pathTex);
    }

    private static string OverrideText(MapDocument document, string file, string id, string field)
    {
        if (!document.ObjectData.TryGetValue(file, out W3xObjectData objects))
        {
            return null;
        }
        foreach (W3xObjectDefinition definition in objects.Objects)
        {
            if (!string.Equals(definition.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            W3xObjectModification modification = definition.Find(field);
            if (modification != null && modification.IsText)
            {
                string value = Normalize(modification.TextValue);
                return string.IsNullOrEmpty(value) ? null : value;
            }
            return null;
        }
        return null;
    }

    private static string Normalize(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }
        string value = raw.Trim().Replace('\\', '/');
        if (value is "_" or "none" || value == "-")
        {
            return "";
        }
        int slash = value.LastIndexOf('/');
        if (slash >= 0)
        {
            value = value[(slash + 1)..];
        }
        int dot = value.LastIndexOf('.');
        if (dot > 0)
        {
            value = value[..dot];
        }
        return value;
    }

    private static byte ToPathingBits(DoodadPathingBits value)
    {
        byte result = 0;
        if ((value & DoodadPathingBits.Unwalkable) != 0)
        {
            result |= W3mPathing.Unwalkable;
        }
        if ((value & DoodadPathingBits.Unflyable) != 0)
        {
            result |= W3mPathing.Unflyable;
        }
        if ((value & DoodadPathingBits.Unbuildable) != 0)
        {
            result |= W3mPathing.Unbuildable;
        }
        return result;
    }
}
