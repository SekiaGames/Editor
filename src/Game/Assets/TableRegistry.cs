using Godot;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ET;
using WorldEdit.Core.Tools;

namespace WorldEdit.Assets;

internal static class TableRegistry
{
    public const string TableDir = "res://assets/tables";

    private static Dictionary<string, Table> _byName;
    private static string[] _names = Array.Empty<string>();
    private static bool _loaded;
    private static readonly ConditionalWeakTable<Table, TableIndex> Indexes = new();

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

    internal static bool TryGetTail(Table table, string tailKey, out string value)
    {
        value = null;
        if (table == null || string.IsNullOrEmpty(tailKey))
        {
            return false;
        }
        if (IsFlatValueTable(table))
        {
            if (IndexOf(table).RowIndex.TryGetValue(tailKey, out int rowIdx))
            {
                value = GetCell(table, rowIdx, 0) ?? "";
                return true;
            }
            return IndexOf(table).EnsureTailIndex(table).TryGetValue(tailKey, out value);
        }
        int dot = tailKey.IndexOf('.');
        if (dot > 0 && dot < tailKey.Length - 1)
        {
            if (TryGet2D(table, tailKey[..dot], tailKey[(dot + 1)..], out value))
            {
                return true;
            }
        }
        return IndexOf(table).EnsureTailIndex(table).TryGetValue(tailKey, out value);
    }

    private static bool TryGet2D(Table table, string rowKey, string colName, out string value)
    {
        value = null;
        int colIdx = ColumnIndex(table, colName);
        if (colIdx < 0)
        {
            return false;
        }
        TableIndex index = IndexOf(table);
        if (!index.RowIndex.TryGetValue(rowKey ?? "", out int rowIdx))
        {
            return false;
        }
        int poolIdx = table.Rows.TryGetValue(rowIdx, out int[] cells) ? cells[colIdx] : -1;
        if (poolIdx < 0)
        {
            return false;
        }
        value = table.StringPool[poolIdx];
        return true;
    }

    private static int ColumnIndex(Table table, string columnName)
    {
        if (table == null || string.IsNullOrEmpty(columnName))
        {
            return -1;
        }
        return IndexOf(table).ColIndex.TryGetValue(columnName, out int idx) ? idx : -1;
    }

    private static string RowKey(Table table, int rowIndex)
    {
        return table.Rows.ContainsKey(rowIndex) ? PoolString(table, rowIndex) ?? "" : "";
    }

    private static string GetCell(Table table, int rowIndex, int colIndex)
    {
        if (table == null || colIndex < 0 || colIndex >= table.ColumnCount || !table.Rows.TryGetValue(rowIndex, out int[] cells))
        {
            return null;
        }
        int poolIdx = cells[colIndex];
        return poolIdx < 0 ? "" : PoolString(table, poolIdx);
    }

    private static string PoolString(Table table, int index)
    {
        return table != null && index >= 0 && index < table.StringPool.Count ? table.StringPool[index] : null;
    }

    private static TableIndex IndexOf(Table table)
    {
        return Indexes.GetValue(table, static t => new TableIndex(t));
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

    private sealed class TableIndex
    {
        public readonly Dictionary<string, int> ColIndex;
        public readonly Dictionary<string, int> RowIndex;
        private Dictionary<string, string> _tailIndex;

        public TableIndex(Table table)
        {
            ColIndex = new Dictionary<string, int>(table.ColumnCount, StringComparer.Ordinal);
            for (int i = 0; i < table.ColumnCount; i++)
            {
                string header = table.ColumnHeaders[i];
                if (!string.IsNullOrEmpty(header))
                {
                    ColIndex.TryAdd(header, i);
                }
            }

            RowIndex = new Dictionary<string, int>(table.RowCount, StringComparer.Ordinal);
            foreach (int rowKeyIndex in table.Rows.Keys)
            {
                string key = PoolString(table, rowKeyIndex);
                if (key == null)
                {
                    continue;
                }
                RowIndex.TryAdd(key, rowKeyIndex);
            }
        }

        public Dictionary<string, string> EnsureTailIndex(Table table)
        {
            if (_tailIndex != null)
            {
                return _tailIndex;
            }
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (IsFlatValueTable(table))
            {
                foreach (KeyValuePair<int, int[]> row in table.Rows)
                {
                    string key = PoolString(table, row.Key) ?? "";
                    int dot = key.LastIndexOf('.');
                    string tail = dot >= 0 ? key[(dot + 1)..] : key;
                    map[tail] = PoolString(table, row.Value[0]) ?? "";
                }
            }
            else
            {
                foreach (int[] cells in table.Rows.Values)
                {
                    for (int c = 0; c < table.ColumnCount; c++)
                    {
                        int poolIdx = cells[c];
                        if (poolIdx < 0)
                        {
                            continue;
                        }
                        map[table.ColumnHeaders[c]] = table.StringPool[poolIdx];
                    }
                }
            }
            _tailIndex = map;
            return map;
        }
    }
}
