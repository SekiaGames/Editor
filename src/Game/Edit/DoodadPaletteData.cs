using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit.Edit;

public sealed record DoodadPaletteRow(string Id, bool IsDestructable, string Category, string Name, string Tilesets);

public static class DoodadPaletteData
{
    public static readonly (string Key, string LabelKey)[] Categories =
    {
        ("O", "WESTRING_DTYPE_PROPS"),
        ("S", "WESTRING_DTYPE_STRUCTURES"),
        ("W", "WESTRING_DTYPE_WATER"),
        ("C", "WESTRING_DTYPE_CLIFF"),
        ("E", "WESTRING_DTYPE_ENVIRONMENT"),
        ("Z", "WESTRING_DTYPE_CINEMATIC"),
        ("D", "WESTRING_DTYPE_DESTRUCTABLE"),
        ("P", "WESTRING_DTYPE_PATHING"),
        ("B", "WESTRING_DTYPE_BRIDGE"),
    };

    private static List<DoodadPaletteRow> _rows;
    private static List<(string Key, string Name)> _tilesets;

    public static IReadOnlyList<DoodadPaletteRow> Rows()
    {
        if (_rows != null)
        {
            return _rows;
        }

        _rows = new List<DoodadPaletteRow>();
        SlkTable doodads = War3Tables.Doodads();
        foreach (int row in doodads.DataRows)
        {
            string id = (doodads.Get(row, "doodID") ?? "").Trim();
            if (id.Length == 0)
            {
                continue;
            }
            DoodadDefinition definition = DoodadMeshLibrary.Describe(id);
            _rows.Add(new DoodadPaletteRow(
                id, false,
                (definition?.Category ?? doodads.Get(row, "category") ?? "").Trim(),
                DisplayName(id, definition),
                definition?.Tilesets ?? doodads.Get(row, "tilesets") ?? ""));
        }

        SlkTable destructables = War3Tables.DestructableData();
        foreach (int row in destructables.DataRows)
        {
            string id = (destructables.Get(row, "DestructableID") ?? "").Trim();
            if (id.Length == 0)
            {
                continue;
            }
            DoodadDefinition definition = DoodadMeshLibrary.Describe(id);
            _rows.Add(new DoodadPaletteRow(
                id, true,
                (definition?.Category ?? destructables.Get(row, "category") ?? "").Trim(),
                DisplayName(id, definition),
                definition?.Tilesets ?? destructables.Get(row, "tilesets") ?? ""));
        }

        return _rows;
    }

    public static string DisplayName(string id, DoodadDefinition definition)
    {
        string name = definition?.Name;
        if (string.IsNullOrWhiteSpace(name))
        {
            return id;
        }
        string suffix = definition.EditorSuffix;
        if (!string.IsNullOrWhiteSpace(suffix) && suffix != "_")
        {
            return name + " " + suffix;
        }
        return name;
    }

    public static string CategoryName(string key)
    {
        foreach ((string category, string labelKey) in Categories)
        {
            if (category == key)
            {
                return War3Texts.TryGet("UIWorldEditStrings", labelKey, out string label) ? label : key;
            }
        }
        return key;
    }

    public static IReadOnlyList<(string Key, string Name)> Tilesets()
    {
        if (_tilesets != null)
        {
            return _tilesets;
        }

        _tilesets = new List<(string Key, string Name)>();
        foreach (KeyValuePair<string, string> pair in War3Texts.Get("UIWorldEditData"))
        {
            if (!pair.Key.StartsWith("TileSets.", StringComparison.Ordinal))
            {
                continue;
            }
            string key = pair.Key["TileSets.".Length..];
            if (key.Length != 1)
            {
                continue;
            }
            string[] parts = pair.Value.Split(',');
            string nameKey = parts[0].Trim();
            string name = War3Texts.TryGet("UIWorldEditStrings", nameKey, out string label) ? label : nameKey;
            _tilesets.Add((key, name));
        }
        _tilesets.Sort((left, right) => string.CompareOrdinal(left.Key, right.Key));
        return _tilesets;
    }

    public static bool MatchesTileset(string tilesets, string tileset)
    {
        if (string.IsNullOrEmpty(tileset) || string.IsNullOrWhiteSpace(tilesets))
        {
            return true;
        }
        foreach (string part in tilesets.Split(','))
        {
            string value = part.Trim();
            if (value == "*" || string.Equals(value, tileset, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}