using System;
using System.Collections.Generic;

namespace ET.Tables;

public sealed class BinaryTableRegistry
{
    [StaticField]
    public static readonly BinaryTableRegistry Default = new();

    private readonly object _sync = new();
    private readonly Dictionary<string, BinaryTable> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BinaryTable> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _names = new();
    private bool _loaded;

    public bool IsLoaded
    {
        get
        {
            lock (_sync)
            {
                return _loaded;
            }
        }
    }

    public IReadOnlyList<string> Names
    {
        get
        {
            lock (_sync)
            {
                return _names.ToArray();
            }
        }
    }

    public event Action Changed;

    public void LoadFromPackBytes(byte[] packBytes)
    {
        List<BinaryTablePack.Entry> entries = BinaryTablePack.ReadAll(packBytes);
        lock (_sync)
        {
            _byName.Clear();
            _byPath.Clear();
            _names.Clear();
            foreach (BinaryTablePack.Entry entry in entries)
            {
                RegisterEntry(entry.Name, entry.RelativePath, entry.Table);
            }
            _names.Sort(StringComparer.Ordinal);
            _loaded = true;
        }
        Changed?.Invoke();
    }

    private void RegisterEntry(string name, string relativePath, BinaryTable table)
    {
        if (!string.IsNullOrEmpty(name))
        {
            _byName[name] = table;
            _names.Add(name);
        }
        if (!string.IsNullOrEmpty(relativePath))
        {
            string normalized = NormalizePath(relativePath);
            _byPath[normalized] = table;
            string key = KeyFromPath(relativePath);
            if (!string.IsNullOrEmpty(key))
            {
                _byName.TryAdd(key, table);
            }
        }
    }

    public bool Has(string nameOrPath)
    {
        return TryGetExact(nameOrPath, out _);
    }

    public bool TryGet(string nameOrPath, out BinaryTable table)
    {
        if (TryGetExact(nameOrPath, out table))
        {
            return true;
        }
        string key = KeyFromPath(nameOrPath);
        if (string.IsNullOrEmpty(key))
        {
            table = null;
            return false;
        }

        lock (_sync)
        {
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
        }
        table = null;
        return false;
    }

    private bool TryGetExact(string nameOrPath, out BinaryTable table)
    {
        table = null;
        if (string.IsNullOrWhiteSpace(nameOrPath))
        {
            return false;
        }
        lock (_sync)
        {
            if (_byName.TryGetValue(nameOrPath, out table))
            {
                return true;
            }
            string normalized = NormalizePath(nameOrPath);
            if (_byPath.TryGetValue(normalized, out table))
            {
                return true;
            }
            string key = KeyFromPath(nameOrPath);
            return !string.IsNullOrEmpty(key) && _byName.TryGetValue(key, out table);
        }
    }

    public BinaryTable Get(string nameOrPath)
    {
        return TryGet(nameOrPath, out BinaryTable table) ? table : null;
    }

    public string Get1D(string tableName, string key, string fallback = null)
    {
        return TryGet(tableName, out BinaryTable table) ? table.Get1D(key, fallback) : fallback;
    }

    public string Get2D(string tableName, string rowKey, string colName, string fallback = null)
    {
        return TryGet(tableName, out BinaryTable table) ? table.Get2D(rowKey, colName, fallback) : fallback;
    }

    public string Get3D(string tableName, string rowKey, string subKey, string colName, string fallback = null)
    {
        return TryGet(tableName, out BinaryTable table) ? table.Get3D(rowKey, subKey, colName, fallback) : fallback;
    }

    public static string NormalizePath(string path)
    {
        return (path ?? "").Replace('\\', '/').Trim().TrimStart('/');
    }

    public static string KeyFromPath(string path)
    {
        string normalized = NormalizePath(path);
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
}
