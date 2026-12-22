using Godot;
using System;
using System.Collections.Generic;
using ET;
using WorldEdit.Core.Tools;

namespace WorldEdit.Assets;

internal static class TableRegistry
{
    public const string TableDir = "res://assets/tables";

    private static Dictionary<string, Table> _byName;
    private static string[] _names = Array.Empty<string>();
    private static bool _loaded;

    public static bool IsLoaded
    {
        get
        {
            EnsureLoaded();
            return _loaded;
        }
    }

    public static IReadOnlyList<string> Names
    {
        get
        {
            EnsureLoaded();
            return _names;
        }
    }

    public static bool TryGet(string nameOrPath, out Table table)
    {
        EnsureLoaded();
        table = null;
        if (string.IsNullOrWhiteSpace(nameOrPath) || _byName == null)
        {
            return false;
        }
        if (_byName.TryGetValue(nameOrPath, out table))
        {
            return true;
        }
        string key = KeyFromPath(nameOrPath);
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }
        return _byName.TryGetValue(key, out table);
    }

    internal static IEnumerable<KeyValuePair<string, string>> EnumerateFlatPairs(Table table)
    {
        if (table == null)
        {
            yield break;
        }
        bool flat = IsFlatValueTable(table);
        foreach (KeyValuePair<int, int[]> row in table.Rows)
        {
            string rowKey = PoolString(table, row.Key) ?? "";
            int[] cells = row.Value;
            if (flat)
            {
                yield return new KeyValuePair<string, string>(rowKey, PoolString(table, cells[0]) ?? "");
                continue;
            }
            for (int c = 0; c < table.ColumnCount; c++)
            {
                int poolIdx = cells[c];
                if (poolIdx < 0)
                {
                    continue;
                }
                yield return new KeyValuePair<string, string>(rowKey + "." + table.ColumnHeaders[c], table.StringPool[poolIdx]);
            }
        }
    }

    private static bool IsFlatValueTable(Table table)
    {
        return table.ColumnCount == 1
            && string.Equals(table.ColumnHeaders[0], "Value", StringComparison.Ordinal);
    }

    private static string PoolString(Table table, int index)
    {
        return table != null && index >= 0 && index < table.StringPool.Count ? table.StringPool[index] : null;
    }

    private static void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }
        _loaded = true;
        var byName = new Dictionary<string, Table>(StringComparer.Ordinal);
        using DirAccess dir = DirAccess.Open(TableDir);
        if (dir == null)
        {
            GD.PushError($"[TABLE] 找不到表格目录 {TableDir}");
            _byName = byName;
            _names = Array.Empty<string>();
            return;
        }
        string[] files = dir.GetFiles();
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (string file in files)
        {
            if (!file.EndsWith(".table", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            byte[] bytes = ReadBytes(TableDir + "/" + file);
            if (bytes == null || bytes.Length == 0)
            {
                continue;
            }
            Table table = TableSaver.LoadTable(bytes);
            string name = table?.TableName;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }
            if (byName.TryAdd(name, table))
            {
                names.Add(name);
            }
            else
            {
                byName[name] = table;
            }
        }
        names.Sort(StringComparer.Ordinal);
        _names = names.ToArray();
        _byName = byName;
    }

    private static string KeyFromPath(string path)
    {
        string normalized = (path ?? "").Trim().TrimStart('/');
        int dot = normalized.LastIndexOf('.');
        if (dot > normalized.LastIndexOf('/'))
        {
            normalized = normalized[..dot];
        }
        var builder = new System.Text.StringBuilder(normalized.Length);
        foreach (char ch in normalized)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
            }
        }
        return builder.ToString();
    }

    private static byte[] ReadBytes(string path)
    {
        if (!Godot.FileAccess.FileExists(path))
        {
            return null;
        }
        Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (file == null)
        {
            return null;
        }
        byte[] bytes = file.GetBuffer((long)file.GetLength());
        file.Close();
        return bytes;
    }
}
