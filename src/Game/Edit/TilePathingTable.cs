using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public sealed class TilePathingTable
{
    private readonly Dictionary<string, byte> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte> _defaults = new(StringComparer.OrdinalIgnoreCase);
    private readonly SlkTable _terrain = War3Tables.Terrain();

    public byte Mask(string tileId)
    {
        if (string.IsNullOrEmpty(tileId))
        {
            return 0;
        }
        if (_values.TryGetValue(tileId, out byte value))
        {
            return value;
        }
        if (_defaults.TryGetValue(tileId, out byte cached))
        {
            return cached;
        }
        byte mask = 0;
        int row = _terrain.FindRow("tileID", tileId);
        if (row >= 0)
        {
            if (_terrain.GetInt(row, "walkable", 1) == 0)
            {
                mask |= W3mPathing.Unwalkable;
            }
            if (_terrain.GetInt(row, "flyable", 1) == 0)
            {
                mask |= W3mPathing.Unflyable;
            }
            if (_terrain.GetInt(row, "buildable", 1) == 0)
            {
                mask |= W3mPathing.Unbuildable;
            }
        }
        _defaults[tileId] = mask;
        return mask;
    }

    public void Set(string tileId, byte mask)
    {
        if (string.IsNullOrEmpty(tileId))
        {
            return;
        }
        _values[tileId] = mask;
    }

    public bool IsCustom(string tileId)
    {
        return !string.IsNullOrEmpty(tileId) && _values.ContainsKey(tileId);
    }
}
