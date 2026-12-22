using Godot;
using ET;
using WorldEdit.Assets;
using System;
using System.Collections.Generic;

namespace WorldEditor.Game;

public static class GeneratedTexts
{
    static readonly Dictionary<string, Godot.Collections.Dictionary> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    static readonly HashSet<string> Missing = new(StringComparer.OrdinalIgnoreCase);

    public static void Reset()
    {
        Cache.Clear();
        Missing.Clear();
    }

    public static Godot.Collections.Dictionary Get(string pathOrName)
    {
        string name = Normalize(pathOrName);
        if (Cache.TryGetValue(name, out Godot.Collections.Dictionary cached)) return cached;

        Godot.Collections.Dictionary root = Build(name);
        Cache[name] = root;
        return root;
    }

    static Godot.Collections.Dictionary Build(string name)
    {
        var keys = new Godot.Collections.Dictionary();
        var root = new Godot.Collections.Dictionary { ["keys"] = keys };

        if (!TableRegistry.TryGet(name, out Table table))
        {
            if (TableRegistry.IsLoaded && Missing.Add(name))
            {
                GD.PushError($"[TEXT] 二进制文本表里找不到 {name}");
            }
            return root;
        }

        foreach (KeyValuePair<string, string> pair in TableRegistry.EnumerateFlatPairs(table))
        {
            keys[pair.Key] = pair.Value;
        }
        return root;
    }

    public static bool TryGet(string table, string key, out string value)
    {
        value = null;
        string name = Normalize(table);
        if (!TableRegistry.TryGet(name, out Table source))
        {
            if (TableRegistry.IsLoaded && Missing.Add(name))
            {
                GD.PushError($"[TEXT] 二进制文本表里找不到 {name}");
            }
            return false;
        }
        return TableRegistry.TryGetTail(source, key, out value);
    }

    static string Normalize(string pathOrName)
    {
        string name = pathOrName ?? "";
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name = name[..^5];
        int slash = name.LastIndexOf('/');
        if (slash >= 0) name = name[(slash + 1)..];
        return name;
    }
}
