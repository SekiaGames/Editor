using Godot;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ET;
using WorldEdit.Core.Tools;

namespace WorldEdit.Assets;

internal static class TableRegistry
{
    public const string PackEntry = "res://assets/tables/tables.bin";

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
        if (_byName.TryGetValue(key, out table))
        {
            return true;
        }

        string fallback = null;
        foreach (string candidate in _names)
        {
            if (!candidate.EndsWith(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (!candidate.StartsWith("CustomV", StringComparison.OrdinalIgnoreCase)
                && !candidate.StartsWith("MeleeV", StringComparison.OrdinalIgnoreCase))
            {
                table = _byName[candidate];
                return true;
            }
            fallback ??= candidate;
        }
        if (fallback != null)
        {
            table = _byName[fallback];
            return true;
        }
        table = null;
        return false;
    }

    internal static IEnumerable<KeyValuePair<string, string>> EnumerateFlatPairs(Table table)
    {
        if (table == null)
        {
            yield break;
        }
        if (table.DimensionCount == 1)
        {
            for (int r = 0; r < table.RowCount; r++)
            {
                yield return new KeyValuePair<string, string>(RowKey0(table, r), GetCell(table, r, 0) ?? "");
            }
            yield break;
        }
        if (table.DimensionCount == 2)
        {
            for (int r = 0; r < table.RowCount; r++)
            {
                string rowKey = RowKey0(table, r);
                int[] cells = table.Rows[r].CellIndices;
                for (int c = 0; c < table.ColumnCount; c++)
                {
                    if (cells[c] < 0)
                    {
                        continue;
                    }
                    yield return new KeyValuePair<string, string>(rowKey + "." + table.ColumnHeaders[c], table.StringPool[cells[c]]);
                }
            }
        }
    }

    internal static bool TryGetTail(Table table, string tailKey, out string value)
    {
        value = null;
        if (table == null || string.IsNullOrEmpty(tailKey))
        {
            return false;
        }
        if (TryGet1D(table, tailKey, out value, true))
        {
            return true;
        }
        return IndexOf(table).EnsureTailIndex(table).TryGetValue(tailKey, out value);
    }

    private static bool TryGet1D(Table table, string key, out string value, bool ignoreCase)
    {
        value = null;
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }
        if (table.DimensionCount == 1)
        {
            TableIndex index = IndexOf(table);
            var map = ignoreCase ? index.RowIndexIgnoreCase : index.RowIndexExact;
            if (map.TryGetValue(key, out int rowIdx))
            {
                value = GetCell(table, rowIdx, 0) ?? "";
                return true;
            }
            return false;
        }
        if (table.DimensionCount == 2)
        {
            int dot = key.IndexOf('.');
            if (dot > 0 && dot < key.Length - 1)
            {
                return TryGet2D(table, key[..dot], key[(dot + 1)..], out value, ignoreCase);
            }
        }
        return false;
    }

    private static bool TryGet2D(Table table, string rowKey, string colName, out string value, bool ignoreCaseKey)
    {
        value = null;
        int colIdx = ColumnIndex(table, colName);
        if (colIdx < 0)
        {
            return false;
        }
        TableIndex index = IndexOf(table);
        var map = ignoreCaseKey ? index.RowIndexIgnoreCase : index.RowIndexExact;
        if (!map.TryGetValue(rowKey ?? "", out int rowIdx))
        {
            return false;
        }
        int poolIdx = table.Rows[rowIdx].CellIndices[colIdx];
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

    private static string RowKey0(Table table, int rowIndex)
    {
        return rowIndex >= 0 && rowIndex < table.RowCount ? PoolString(table, table.Rows[rowIndex].Key0Index) ?? "" : "";
    }

    private static string GetCell(Table table, int rowIndex, int colIndex)
    {
        if (table == null || rowIndex < 0 || rowIndex >= table.RowCount || colIndex < 0 || colIndex >= table.ColumnCount)
        {
            return null;
        }
        int poolIdx = table.Rows[rowIndex].CellIndices[colIndex];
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
        byte[] bytes = ReadPackBytes();
        if (bytes == null || bytes.Length == 0)
        {
            GD.PushError($"[TABLE] 找不到二进制表 {PackEntry}");
            _byName = new Dictionary<string, Table>(StringComparer.OrdinalIgnoreCase);
            _names = Array.Empty<string>();
            return;
        }
        List<Table> tables = TableSaver.LoadPack(bytes);
        var byName = new Dictionary<string, Table>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (Table table in tables)
        {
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

    private static byte[] ReadPackBytes()
    {
        if (!Godot.FileAccess.FileExists(PackEntry))
        {
            return null;
        }
        Godot.FileAccess file = Godot.FileAccess.Open(PackEntry, Godot.FileAccess.ModeFlags.Read);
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
        public readonly Dictionary<string, int> RowIndexExact;
        public readonly Dictionary<string, int> RowIndexIgnoreCase;
        private Dictionary<string, string> _tailIndexIgnoreCase;

        public TableIndex(Table table)
        {
            ColIndex = new Dictionary<string, int>(table.ColumnCount, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < table.ColumnCount; i++)
            {
                string header = table.ColumnHeaders[i];
                if (!string.IsNullOrEmpty(header))
                {
                    ColIndex.TryAdd(header, i);
                }
            }

            RowIndexExact = new Dictionary<string, int>(table.RowCount, StringComparer.Ordinal);
            RowIndexIgnoreCase = new Dictionary<string, int>(table.RowCount, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < table.RowCount; i++)
            {
                string key0 = PoolString(table, table.Rows[i].Key0Index);
                if (key0 == null)
                {
                    continue;
                }
                RowIndexExact.TryAdd(key0, i);
                RowIndexIgnoreCase.TryAdd(key0, i);
            }
        }

        public Dictionary<string, string> EnsureTailIndex(Table table)
        {
            if (_tailIndexIgnoreCase != null)
            {
                return _tailIndexIgnoreCase;
            }
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (table.DimensionCount == 1)
            {
                for (int r = 0; r < table.RowCount; r++)
                {
                    string key = RowKey0(table, r);
                    int dot = key.LastIndexOf('.');
                    string tail = dot >= 0 ? key[(dot + 1)..] : key;
                    map[tail] = GetCell(table, r, 0) ?? "";
                }
            }
            else if (table.DimensionCount == 2)
            {
                for (int r = 0; r < table.RowCount; r++)
                {
                    int[] cells = table.Rows[r].CellIndices;
                    for (int c = 0; c < table.ColumnCount; c++)
                    {
                        if (cells[c] < 0)
                        {
                            continue;
                        }
                        map[table.ColumnHeaders[c]] = table.StringPool[cells[c]];
                    }
                }
            }
            _tailIndexIgnoreCase = map;
            return map;
        }
    }
}
