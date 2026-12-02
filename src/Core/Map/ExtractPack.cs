using System;
using System.Collections.Generic;
using System.IO;

namespace WorldEdit.Core.Map;

public static class ExtractPack
{
    public sealed record Entry(string Path, long Offset, long Size);

    public static List<Entry> Read(string pckPath)
    {
        using var stream = new FileStream(pckPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 40 || reader.ReadUInt32() != 0x43504447)
        {
            throw new InvalidDataException($"不是有效的 extract.pck: {pckPath}");
        }

        uint version = reader.ReadUInt32();
        reader.ReadUInt32();
        reader.ReadUInt32();
        reader.ReadUInt32();
        uint flags = reader.ReadUInt32();
        long filesBase = reader.ReadInt64();
        long dirOffset = version >= 3 ? reader.ReadInt64() : 0;

        stream.Position = dirOffset > 0 ? dirOffset : 16 * 4 + (version >= 2 ? 32 : 24);
        uint count = reader.ReadUInt32();
        var entries = new List<Entry>((int)Math.Min(count, 200000));
        for (uint i = 0; i < count; i++)
        {
            int pathLength = reader.ReadInt32();
            byte[] pathBytes = reader.ReadBytes(pathLength);
            string path = System.Text.Encoding.UTF8.GetString(pathBytes).TrimEnd('\0')
                .Replace('\\', '/').TrimStart('/');
            if (path.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
            {
                path = path["res://".Length..];
            }
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            reader.ReadBytes(16);
            reader.ReadUInt32();

            long absolute = (flags & 2) != 0 ? filesBase + offset : offset;
            if (size < 0 || absolute < 0 || absolute + size > stream.Length)
            {
                throw new InvalidDataException($"extract.pck 条目越界: {path}");
            }
            entries.Add(new Entry(path, absolute, size));
        }
        return entries;
    }
}