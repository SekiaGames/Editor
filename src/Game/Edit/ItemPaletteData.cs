using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit.Edit;

public sealed record ItemPaletteRow(string Id, string Class, string Name);

public static class ItemPaletteData
{
    private static List<ItemPaletteRow> _rows;
    private static List<(string Key, string Name)> _classes;

    public static IReadOnlyList<ItemPaletteRow> Rows()
    {
        if (_rows != null)
        {
            return _rows;
        }

        _rows = new List<ItemPaletteRow>();
        SlkTable items = War3Tables.ItemData();
        foreach (int row in items.DataRows)
        {
            string id = (items.Get(row, "itemID") ?? "").Trim();
            if (id.Length == 0)
            {
                continue;
            }
            _rows.Add(new ItemPaletteRow(
                id,
                (items.Get(row, "class") ?? "").Trim(),
                DisplayName(id, items.Get(row, "comment"))));
        }
        return _rows;
    }

    public static string DisplayName(string id, string comment)
    {
        if (War3Texts.TryGet("UnitsItemStrings", id + ".Name", out string name) && !string.IsNullOrWhiteSpace(name))
        {
            return name;
        }
        return string.IsNullOrWhiteSpace(comment) ? id : comment;
    }

    public static IReadOnlyList<(string Key, string Name)> Classes()
    {
        if (_classes != null)
        {
            return _classes;
        }

        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ItemPaletteRow row in Rows())
        {
            if (row.Class.Length == 0 || seen.ContainsKey(row.Class))
            {
                continue;
            }
            seen[row.Class] = ClassName(row.Class);
        }

        _classes = new List<(string Key, string Name)>(seen.Count);
        foreach (KeyValuePair<string, string> pair in seen)
        {
            _classes.Add((pair.Key, pair.Value));
        }
        _classes.Sort((left, right) => string.CompareOrdinal(left.Key, right.Key));
        return _classes;
    }

    public static string ClassName(string itemClass)
    {
        if (string.IsNullOrWhiteSpace(itemClass))
        {
            return "";
        }
        string key = "WESTRING_ITEMCLASS_" + itemClass.ToUpperInvariant();
        return War3Texts.TryGet("UIWorldEditStrings", key, out string label) ? label : itemClass;
    }
}