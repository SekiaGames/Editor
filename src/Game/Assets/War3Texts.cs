using Godot;
using System;
using System.Collections.Generic;
using GeneratedText = WorldEditor.Game.Generated.TextTables;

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
        IReadOnlyDictionary<string, string> map = Get(table);
        if (map.TryGetValue(key, out value))
        {
            return true;
        }
        foreach (KeyValuePair<string, string> pair in map)
        {
            int dot = pair.Key.LastIndexOf('.');
            string tail = dot >= 0 ? pair.Key[(dot + 1)..] : pair.Key;
            if (!tail.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            value = pair.Value;
            return true;
        }
        return false;
    }

    public static IReadOnlyList<string> Names()
    {
        var names = new List<string>(GeneratedText.All.Keys);
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    private static IReadOnlyDictionary<string, string> Load(string name)
    {
        string key = name;
        if (!GeneratedText.All.ContainsKey(key))
        {
            string match = null;
            foreach (string candidate in GeneratedText.All.Keys)
            {
                if (!candidate.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                match = candidate;
                break;
            }
            if (match == null)
            {
                GD.PushError($"[TEXT] 生成的文本表里找不到 {name}");
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            key = match;
        }

        var source = GeneratedText.All[key];
        var map = new Dictionary<string, string>(source.Keys.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < source.Keys.Length; i++)
        {
            map[source.Keys[i]] = source.Values[i];
        }
        return map;
    }
}
