using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ET.Tables;

public sealed class BinaryTable
{
    public const string FileMagic = "W3TB";
    public const ushort CurrentVersion = 1;
    public const byte FlagSortedByKey = 1;

    public sealed class RowEntry
    {
        public int Key0Index { get; }
        public int Key1Index { get; }
        public int[] CellIndices { get; }

        public RowEntry(int key0Index, int key1Index, int[] cellIndices)
        {
            Key0Index = key0Index;
            Key1Index = key1Index;
            CellIndices = cellIndices;
        }
    }

    private readonly string[] _pool;
    private readonly string[] _columnHeaders;
    private readonly RowEntry[] _rows;

    private Dictionary<string, int> _colIndex;
    private Dictionary<string, int> _rowIndexExact;
    private Dictionary<string, int> _rowIndexIgnoreCase;
    private Dictionary<(string Key0, string Key1), int> _row3DExact;
    private Dictionary<(string Key0, string Key1), int> _row3DIgnoreCase;
    private Dictionary<string, string> _tailIndexIgnoreCase;

    public ushort Version { get; }
    public byte DimensionCount { get; }
    public byte Flags { get; }
    public string TableName { get; }
    public string Dim0Name { get; }
    public string Dim1Name { get; }
    public string Dim2Name { get; }
    public IReadOnlyList<string> ColumnHeaders => _columnHeaders;
    public IReadOnlyList<string> StringPool => _pool;
    public IReadOnlyList<RowEntry> Rows => _rows;
    public int ColumnCount => _columnHeaders.Length;
    public int RowCount => _rows.Length;

    public BinaryTable(
        ushort version,
        byte dimensionCount,
        byte flags,
        string tableName,
        string dim0Name,
        string dim1Name,
        string dim2Name,
        string[] columnHeaders,
        string[] pool,
        RowEntry[] rows)
    {
        Version = version;
        DimensionCount = dimensionCount;
        Flags = flags;
        TableName = tableName ?? "";
        Dim0Name = dim0Name ?? "";
        Dim1Name = dim1Name ?? "";
        Dim2Name = dim2Name ?? "";
        _columnHeaders = columnHeaders ?? Array.Empty<string>();
        _pool = pool ?? Array.Empty<string>();
        _rows = rows ?? Array.Empty<RowEntry>();
        BuildIndexes();
    }

    private void BuildIndexes()
    {
        _colIndex = new Dictionary<string, int>(_columnHeaders.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _columnHeaders.Length; i++)
        {
            string header = _columnHeaders[i];
            if (!string.IsNullOrEmpty(header))
            {
                _colIndex.TryAdd(header, i);
            }
        }

        _rowIndexExact = new Dictionary<string, int>(_rows.Length, StringComparer.Ordinal);
        _rowIndexIgnoreCase = new Dictionary<string, int>(_rows.Length, StringComparer.OrdinalIgnoreCase);
        if (DimensionCount == 3)
        {
            _row3DExact = new Dictionary<(string, string), int>(_rows.Length, TupleOrdinalComparer.Instance);
            _row3DIgnoreCase = new Dictionary<(string, string), int>(_rows.Length, TupleIgnoreCaseComparer.Instance);
        }

        for (int i = 0; i < _rows.Length; i++)
        {
            string key0 = PoolString(_rows[i].Key0Index);
            if (key0 == null)
            {
                continue;
            }
            _rowIndexExact.TryAdd(key0, i);
            _rowIndexIgnoreCase.TryAdd(key0, i);
            if (DimensionCount == 3)
            {
                string key1 = PoolString(_rows[i].Key1Index) ?? "";
                _row3DExact.TryAdd((key0, key1), i);
                _row3DIgnoreCase.TryAdd((key0, key1), i);
            }
        }
    }

    public string PoolString(int index)
    {
        if (index < 0 || index >= _pool.Length)
        {
            return null;
        }
        return _pool[index];
    }

    public string RowKey0(int rowIndex)
    {
        return PoolString(_rows[rowIndex].Key0Index) ?? "";
    }

    public string RowKey1(int rowIndex)
    {
        return PoolString(_rows[rowIndex].Key1Index) ?? "";
    }

    public bool HasColumn(string columnName)
    {
        return !string.IsNullOrEmpty(columnName) && _colIndex.ContainsKey(columnName);
    }

    public int ColumnIndex(string columnName)
    {
        if (string.IsNullOrEmpty(columnName))
        {
            return -1;
        }
        return _colIndex.TryGetValue(columnName, out int idx) ? idx : -1;
    }

    public string GetCell(int rowIndex, int colIndex)
    {
        if (rowIndex < 0 || rowIndex >= _rows.Length || colIndex < 0 || colIndex >= _columnHeaders.Length)
        {
            return null;
        }
        int poolIdx = _rows[rowIndex].CellIndices[colIndex];
        return poolIdx < 0 ? "" : _pool[poolIdx];
    }

    public string GetCell(int rowIndex, string columnName)
    {
        int colIndex = ColumnIndex(columnName);
        if (colIndex < 0)
        {
            return null;
        }
        return GetCell(rowIndex, colIndex);
    }

    public int GetInt(int rowIndex, string columnName, int fallback = 0)
    {
        return int.TryParse(GetCell(rowIndex, columnName), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : fallback;
    }

    public float GetFloat(int rowIndex, string columnName, float fallback = 0f)
    {
        return float.TryParse(GetCell(rowIndex, columnName), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
            ? value
            : fallback;
    }

    public int FindRow(string columnName, string value)
    {
        int colIndex = ColumnIndex(columnName);
        if (colIndex < 0)
        {
            return -1;
        }
        for (int r = 0; r < _rows.Length; r++)
        {
            string cell = GetCell(r, colIndex);
            if (string.Equals(cell, value, StringComparison.OrdinalIgnoreCase))
            {
                return r;
            }
        }
        return -1;
    }

    public int FindRowByKey0(string rowKey, bool ignoreCase = false)
    {
        if (string.IsNullOrEmpty(rowKey))
        {
            return -1;
        }
        var map = ignoreCase ? _rowIndexIgnoreCase : _rowIndexExact;
        return map.TryGetValue(rowKey, out int idx) ? idx : -1;
    }

    public bool TryGet1D(string key, out string value, bool ignoreCase = true)
    {
        value = null;
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }
        if (DimensionCount == 1)
        {
            var map = ignoreCase ? _rowIndexIgnoreCase : _rowIndexExact;
            if (map.TryGetValue(key, out int rowIdx))
            {
                value = GetCell(rowIdx, 0) ?? "";
                return true;
            }
            return false;
        }
        if (DimensionCount == 2)
        {
            int dot = key.IndexOf('.');
            if (dot > 0 && dot < key.Length - 1)
            {
                string rowKey = key[..dot];
                string colName = key[(dot + 1)..];
                if (TryGet2D(rowKey, colName, out value, ignoreCase))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public bool TryGetTail(string tailKey, out string value)
    {
        value = null;
        if (string.IsNullOrEmpty(tailKey))
        {
            return false;
        }
        if (TryGet1D(tailKey, out value, true))
        {
            return true;
        }
        EnsureTailIndex();
        return _tailIndexIgnoreCase.TryGetValue(tailKey, out value);
    }

    private void EnsureTailIndex()
    {
        if (_tailIndexIgnoreCase != null)
        {
            return;
        }
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (DimensionCount == 1)
        {
            for (int r = 0; r < _rows.Length; r++)
            {
                string key = RowKey0(r);
                int dot = key.LastIndexOf('.');
                string tail = dot >= 0 ? key[(dot + 1)..] : key;
                map[tail] = GetCell(r, 0) ?? "";
            }
        }
        else if (DimensionCount == 2)
        {
            for (int r = 0; r < _rows.Length; r++)
            {
                int[] cells = _rows[r].CellIndices;
                for (int c = 0; c < _columnHeaders.Length; c++)
                {
                    if (cells[c] < 0)
                    {
                        continue;
                    }
                    map[_columnHeaders[c]] = _pool[cells[c]];
                }
            }
        }
        _tailIndexIgnoreCase = map;
    }

    public string Get1D(string key, string fallback = null)
    {
        return TryGet1D(key, out string value) ? value : fallback;
    }

    public bool TryGet2D(string rowKey, string colName, out string value, bool ignoreCaseKey = false)
    {
        value = null;
        int colIdx = ColumnIndex(colName);
        if (colIdx < 0)
        {
            return false;
        }
        int rowIdx = FindRowByKey0(rowKey, ignoreCaseKey);
        if (rowIdx < 0)
        {
            return false;
        }
        int poolIdx = _rows[rowIdx].CellIndices[colIdx];
        if (poolIdx < 0)
        {
            return false;
        }
        value = _pool[poolIdx];
        return true;
    }

    public string Get2D(string rowKey, string colName, string fallback = null, bool ignoreCaseKey = false)
    {
        return TryGet2D(rowKey, colName, out string value, ignoreCaseKey) ? value : fallback;
    }

    public bool TryGet3D(string rowKey, string subKey, string colName, out string value, bool ignoreCaseKey = false)
    {
        value = null;
        if (DimensionCount == 3)
        {
            int colIdx = ColumnIndex(colName);
            if (colIdx < 0)
            {
                return false;
            }
            var map = ignoreCaseKey ? _row3DIgnoreCase : _row3DExact;
            if (!map.TryGetValue((rowKey ?? "", subKey ?? ""), out int rowIdx))
            {
                return false;
            }
            int poolIdx = _rows[rowIdx].CellIndices[colIdx];
            if (poolIdx < 0)
            {
                return false;
            }
            value = _pool[poolIdx];
            return true;
        }
        if (DimensionCount == 2 && !string.IsNullOrEmpty(subKey) && !string.IsNullOrEmpty(colName))
        {
            if (TryGet2D(rowKey, colName + subKey, out value, ignoreCaseKey))
            {
                return true;
            }
        }
        return false;
    }

    public string Get3D(string rowKey, string subKey, string colName, string fallback = null, bool ignoreCaseKey = false)
    {
        return TryGet3D(rowKey, subKey, colName, out string value, ignoreCaseKey) ? value : fallback;
    }

    public IEnumerable<KeyValuePair<string, string>> EnumerateFlatPairs()
    {
        if (DimensionCount == 1)
        {
            for (int r = 0; r < _rows.Length; r++)
            {
                yield return new KeyValuePair<string, string>(RowKey0(r), GetCell(r, 0) ?? "");
            }
            yield break;
        }

        if (DimensionCount == 2)
        {
            for (int r = 0; r < _rows.Length; r++)
            {
                string rowKey = RowKey0(r);
                int[] cells = _rows[r].CellIndices;
                for (int c = 0; c < _columnHeaders.Length; c++)
                {
                    if (cells[c] < 0)
                    {
                        continue;
                    }
                    yield return new KeyValuePair<string, string>(rowKey + "." + _columnHeaders[c], _pool[cells[c]]);
                }
            }
        }
    }

    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        WriteTo(stream);
        return stream.ToArray();
    }

    public void WriteTo(Stream stream)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes(FileMagic));
        writer.Write(Version);
        writer.Write(DimensionCount);
        writer.Write(Flags);
        WriteUtf8(writer, TableName);

        WriteUtf8(writer, Dim0Name);
        if (DimensionCount >= 2)
        {
            WriteUtf8(writer, Dim1Name);
        }
        if (DimensionCount == 3)
        {
            WriteUtf8(writer, Dim2Name);
        }

        writer.Write(_columnHeaders.Length);
        for (int i = 0; i < _columnHeaders.Length; i++)
        {
            WriteUtf8(writer, _columnHeaders[i]);
        }

        writer.Write(_pool.Length);
        for (int i = 0; i < _pool.Length; i++)
        {
            WriteUtf8(writer, _pool[i]);
        }

        writer.Write(_rows.Length);
        for (int r = 0; r < _rows.Length; r++)
        {
            RowEntry row = _rows[r];
            writer.Write(row.Key0Index);
            if (DimensionCount == 3)
            {
                writer.Write(row.Key1Index);
            }
            for (int c = 0; c < _columnHeaders.Length; c++)
            {
                writer.Write(row.CellIndices[c]);
            }
        }
        writer.Flush();
    }

    public static BinaryTable FromBytes(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return ReadFrom(stream);
    }

    public static BinaryTable ReadFrom(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        byte[] magicBytes = reader.ReadBytes(4);
        if (magicBytes.Length != 4 || Encoding.ASCII.GetString(magicBytes) != FileMagic)
        {
            throw new InvalidDataException("Invalid w3tbl magic.");
        }
        ushort version = reader.ReadUInt16();
        byte dimCount = reader.ReadByte();
        if (dimCount is < 1 or > 3)
        {
            throw new InvalidDataException($"Invalid dimension count: {dimCount}");
        }
        byte flags = reader.ReadByte();
        string tableName = ReadUtf8(reader);

        string dim0Name = ReadUtf8(reader);
        string dim1Name = dimCount >= 2 ? ReadUtf8(reader) : "";
        string dim2Name = dimCount == 3 ? ReadUtf8(reader) : "";

        int colCount = reader.ReadInt32();
        if (colCount < 0 || colCount > 100000)
        {
            throw new InvalidDataException($"Invalid column count: {colCount}");
        }
        var columns = new string[colCount];
        for (int i = 0; i < colCount; i++)
        {
            columns[i] = ReadUtf8(reader);
        }

        int poolCount = reader.ReadInt32();
        if (poolCount < 0 || poolCount > 10000000)
        {
            throw new InvalidDataException($"Invalid pool count: {poolCount}");
        }
        var pool = new string[poolCount];
        for (int i = 0; i < poolCount; i++)
        {
            pool[i] = ReadUtf8(reader);
        }

        int rowCount = reader.ReadInt32();
        if (rowCount < 0 || rowCount > 10000000)
        {
            throw new InvalidDataException($"Invalid row count: {rowCount}");
        }
        var rows = new RowEntry[rowCount];
        for (int r = 0; r < rowCount; r++)
        {
            int key0 = reader.ReadInt32();
            int key1 = dimCount == 3 ? reader.ReadInt32() : -1;
            var cells = new int[colCount];
            for (int c = 0; c < colCount; c++)
            {
                cells[c] = reader.ReadInt32();
            }
            rows[r] = new RowEntry(key0, key1, cells);
        }

        return new BinaryTable(version, dimCount, flags, tableName, dim0Name, dim1Name, dim2Name, columns, pool, rows);
    }

    internal static void WriteUtf8(BinaryWriter writer, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            writer.Write(0);
            return;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    internal static string ReadUtf8(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length < 0)
        {
            return null;
        }
        if (length == 0)
        {
            return "";
        }
        byte[] bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
        {
            throw new EndOfStreamException();
        }
        return Encoding.UTF8.GetString(bytes);
    }

    private sealed class TupleOrdinalComparer : IEqualityComparer<(string Key0, string Key1)>
    {
        [StaticField]
        public static readonly TupleOrdinalComparer Instance = new();

        public bool Equals((string Key0, string Key1) x, (string Key0, string Key1) y)
            => string.Equals(x.Key0, y.Key0, StringComparison.Ordinal)
            && string.Equals(x.Key1, y.Key1, StringComparison.Ordinal);

        public int GetHashCode((string Key0, string Key1) obj)
            => HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(obj.Key0 ?? ""),
                StringComparer.Ordinal.GetHashCode(obj.Key1 ?? ""));
    }

    private sealed class TupleIgnoreCaseComparer : IEqualityComparer<(string Key0, string Key1)>
    {
        [StaticField]
        public static readonly TupleIgnoreCaseComparer Instance = new();

        public bool Equals((string Key0, string Key1) x, (string Key0, string Key1) y)
            => string.Equals(x.Key0, y.Key0, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Key1, y.Key1, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Key0, string Key1) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key0 ?? ""),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key1 ?? ""));
    }
}

public sealed class BinaryTableBuilder
{
    private readonly byte _dimensionCount;
    private readonly bool _allowEmptyValuesInPool;
    private readonly string _tableName;
    private readonly string _dim0Name;
    private readonly string _dim1Name;
    private readonly string _dim2Name;
    private readonly List<string> _columns = new();
    private readonly Dictionary<string, int> _colIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _pool = new();
    private readonly Dictionary<string, int> _poolIndex = new(StringComparer.Ordinal);
    private readonly List<(int Key0, int Key1, List<int> Cells)> _rows = new();

    public BinaryTableBuilder(
        byte dimensionCount,
        string tableName,
        string dim0Name,
        string dim1Name = "",
        string dim2Name = "",
        bool allowEmptyValuesInPool = false)
    {
        _dimensionCount = dimensionCount;
        _allowEmptyValuesInPool = allowEmptyValuesInPool || dimensionCount == 1;
        _tableName = tableName ?? "";
        _dim0Name = dim0Name ?? "";
        _dim1Name = dim1Name ?? "";
        _dim2Name = dim2Name ?? "";
    }

    public int AddColumn(string name)
    {
        string key = name ?? "";
        if (_colIndex.TryGetValue(key, out int existing))
        {
            return existing;
        }
        int idx = _columns.Count;
        _columns.Add(key);
        _colIndex[key] = idx;
        foreach (var row in _rows)
        {
            row.Cells.Add(-1);
        }
        return idx;
    }

    public void AddColumns(IEnumerable<string> columns)
    {
        foreach (string col in columns)
        {
            if (_colIndex.ContainsKey(col ?? ""))
            {
                int idx = _columns.Count;
                _columns.Add(col ?? "");
                foreach (var row in _rows)
                {
                    row.Cells.Add(-1);
                }
            }
            else
            {
                AddColumn(col);
            }
        }
    }

    public int Intern(string value, bool allowEmptyInPool = false)
    {
        if (value == null || (!allowEmptyInPool && value.Length == 0))
        {
            return -1;
        }
        if (_poolIndex.TryGetValue(value, out int existing))
        {
            return existing;
        }
        int idx = _pool.Count;
        _pool.Add(value);
        _poolIndex[value] = idx;
        return idx;
    }

    public int AddRow(string key0, string key1 = null, string[] values = null)
    {
        int k0 = Intern(key0, allowEmptyInPool: true);
        int k1 = _dimensionCount == 3 ? Intern(key1 ?? "", allowEmptyInPool: true) : -1;
        var cells = new List<int>(_columns.Count);
        for (int c = 0; c < _columns.Count; c++)
        {
            string val = values != null && c < values.Length ? values[c] : null;
            cells.Add(Intern(val, allowEmptyInPool: _allowEmptyValuesInPool));
        }
        int rowIdx = _rows.Count;
        _rows.Add((k0, k1, cells));
        return rowIdx;
    }

    public void SetCell(int rowIndex, int colIndex, string value)
    {
        if (rowIndex < 0 || rowIndex >= _rows.Count || colIndex < 0 || colIndex >= _columns.Count)
        {
            return;
        }
        _rows[rowIndex].Cells[colIndex] = Intern(value, allowEmptyInPool: _allowEmptyValuesInPool);
    }

    public void SetCell(int rowIndex, string columnName, string value)
    {
        int colIndex = AddColumn(columnName);
        SetCell(rowIndex, colIndex, value);
    }

    public BinaryTable Build(byte flags = 0)
    {
        var rowEntries = new BinaryTable.RowEntry[_rows.Count];
        for (int r = 0; r < _rows.Count; r++)
        {
            rowEntries[r] = new BinaryTable.RowEntry(
                _rows[r].Key0,
                _rows[r].Key1,
                _rows[r].Cells.ToArray());
        }
        return new BinaryTable(
            BinaryTable.CurrentVersion,
            _dimensionCount,
            flags,
            _tableName,
            _dim0Name,
            _dim1Name,
            _dim2Name,
            _columns.ToArray(),
            _pool.ToArray(),
            rowEntries);
    }
}
