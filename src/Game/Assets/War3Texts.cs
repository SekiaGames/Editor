using Godot;
using System;
using System.Collections.Generic;
using ET;

namespace WorldEdit.Assets.Generated;

public static class War3Texts
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, string> Get(string name)
    {
        if (Cache.TryGetValue(name, out IReadOnlyDictionary<string, string> cached))
        {
            return cached;
        }

        IReadOnlyDictionary<string, string> map = Load(name);
        Cache[name] = map;
        return map;
    }

    public static bool TryGet(string table, string key, out string value)
    {
        value = null;
        Table source = Resolve(table);
        if (source == null)
        {
            return false;
        }
        return TableRegistry.TryGetTail(source, key, out value);
    }

    public static IReadOnlyList<string> Names() => TableRegistry.Names;

    private static IReadOnlyDictionary<string, string> Load(string name)
    {
        Table source = Resolve(name);
        if (source == null)
        {
            GD.PushError($"[TEXT] 二进制文本表里找不到 {name}");
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in TableRegistry.EnumerateFlatPairs(source))
        {
            map[pair.Key] = pair.Value;
        }
        return map;
    }

    private static Table Resolve(string name)
    {
        return TableRegistry.TryGet(name, out Table table) ? table : null;
    }
}
