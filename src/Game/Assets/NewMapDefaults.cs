using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.ObjectEditor;

namespace WorldEdit.Assets;

public static class NewMapDefaults
{
    public static IReadOnlyList<(char Letter, string Label)> Tilesets()
    {
        var list = new List<(char, string)>();
        const string prefix = "TileSets.";
        foreach (KeyValuePair<string, string> pair in War3Texts.Get("UIWorldEditData"))
        {
            if (!pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string tail = pair.Key[prefix.Length..];
            if (tail.Length != 1)
            {
                continue;
            }
            string[] parts = pair.Value.Split(',');
            string label = ObjectFieldSchema.Localize(parts.Length > 0 ? parts[0].Trim() : pair.Value);
            list.Add((char.ToUpperInvariant(tail[0]), label.Length == 0 ? tail.ToUpperInvariant() : label));
        }
        return list;
    }

    public static List<string> Grounds(char tileset)
    {
        var ids = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        char letter = char.ToUpperInvariant(tileset);
        SlkTable terrain = War3Tables.Terrain();
        foreach (int row in terrain.DataRows)
        {
            string id = (terrain.Get(row, "tileID") ?? "").Trim();
            if (id.Length < 4 || char.ToUpperInvariant(id[0]) != letter)
            {
                continue;
            }
            if (seen.Add(id))
            {
                ids.Add(id);
            }
            if (ids.Count >= 16)
            {
                break;
            }
        }
        if (ids.Count == 0)
        {
            foreach (int row in terrain.DataRows)
            {
                string id = (terrain.Get(row, "tileID") ?? "").Trim();
                if (id.Length == 4 && seen.Add(id))
                {
                    ids.Add(id);
                    break;
                }
            }
        }
        return ids;
    }

    public static List<string> Cliffs(char tileset, IReadOnlyList<string> grounds)
    {
        var result = new List<string>();
        var groundSet = new HashSet<string>(grounds ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        SlkTable cliffs = War3Tables.CliffTypes();
        foreach (int row in cliffs.DataRows)
        {
            string id = (cliffs.Get(row, "cliffID") ?? "").Trim();
            string ground = (cliffs.Get(row, "groundTile") ?? "").Trim();
            if (id.Length != 4 || !groundSet.Contains(ground))
            {
                continue;
            }
            if (!result.Contains(id))
            {
                result.Add(id);
            }
            if (result.Count >= 8)
            {
                break;
            }
        }
        if (result.Count == 0)
        {
            char letter = char.ToUpperInvariant(tileset);
            foreach (int row in cliffs.DataRows)
            {
                string id = (cliffs.Get(row, "cliffID") ?? "").Trim();
                string ground = (cliffs.Get(row, "groundTile") ?? "").Trim();
                if (id.Length != 4 || ground.Length < 1 || char.ToUpperInvariant(ground[0]) != letter)
                {
                    continue;
                }
                if (!result.Contains(id))
                {
                    result.Add(id);
                }
                if (result.Count >= 2)
                {
                    break;
                }
            }
        }
        return result;
    }
}