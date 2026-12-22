using System;
using System.Collections.Generic;

namespace ET;

internal sealed class Table
{
    private readonly string[] _pool;
    private readonly string[] _columnHeaders;
    private readonly Dictionary<int, int[]> _rows;

    public string TableName { get; }
    public IReadOnlyList<string> ColumnHeaders => _columnHeaders;
    public IReadOnlyList<string> StringPool => _pool;
    public Dictionary<int, int[]> Rows => _rows;
    public int ColumnCount => _columnHeaders.Length;
    public int RowCount => _rows.Count;

    internal Table(string tableName, string[] columnHeaders, string[] pool, Dictionary<int, int[]> rows)
    {
        TableName = tableName ?? "";
        _columnHeaders = columnHeaders ?? Array.Empty<string>();
        _pool = pool ?? Array.Empty<string>();
        _rows = rows ?? new Dictionary<int, int[]>();
    }
}
