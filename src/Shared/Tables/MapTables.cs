using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace ET.Tables;

public static class MapTables
{
    public const string EntryPath = "war3map.tables.bin";

    public static bool LoadFromMapFiles(IReadOnlyDictionary<string, byte[]> files, BinaryTableRegistry registry = null)
    {
        registry ??= BinaryTableRegistry.Default;
        if (files == null || !files.TryGetValue(EntryPath, out byte[] payload) || payload == null || payload.Length == 0)
        {
            return false;
        }
        registry.LoadFromPackBytes(Unpack(payload));
        return true;
    }

    public static bool Load(byte[] payload, BinaryTableRegistry registry = null)
    {
        if (payload == null || payload.Length == 0)
        {
            return false;
        }
        (registry ?? BinaryTableRegistry.Default).LoadFromPackBytes(Unpack(payload));
        return true;
    }

    public static byte[] Pack(IEnumerable<BinaryTable> tables)
    {
        var entries = new List<BinaryTablePack.Entry>();
        foreach (BinaryTable table in tables)
        {
            if (table == null)
            {
                continue;
            }
            entries.Add(new BinaryTablePack.Entry(table.TableName, table.TableName, table));
        }
        return Compress(BinaryTablePack.Write(entries));
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(data, 0, data.Length);
        }
        return output.ToArray();
    }

    private static byte[] Unpack(byte[] payload)
    {
        if (payload.Length < 2 || payload[0] != 0x1F || payload[1] != 0x8B)
        {
            return payload;
        }
        using var input = new MemoryStream(payload, writable: false);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gzip.CopyTo(output);
        return output.ToArray();
    }
}
