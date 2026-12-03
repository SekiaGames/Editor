using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ET.Tables;

public static class BinaryTablePack
{
    public const string FileMagic = "W3TP";
    public const ushort CurrentVersion = 1;

    public sealed record Entry(string Name, string RelativePath, BinaryTable Table);

    public static byte[] Write(IReadOnlyList<Entry> entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes(FileMagic));
        writer.Write(CurrentVersion);
        writer.Write(entries.Count);
        foreach (Entry entry in entries)
        {
            BinaryTable.WriteUtf8(writer, entry.Name);
            BinaryTable.WriteUtf8(writer, entry.RelativePath);
            byte[] payload = entry.Table.ToBytes();
            writer.Write(payload.Length);
            writer.Write(payload);
        }
        writer.Flush();
        return stream.ToArray();
    }

    public static List<Entry> ReadAll(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        return ReadAll(stream);
    }

    public static List<Entry> ReadAll(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        byte[] magicBytes = reader.ReadBytes(4);
        if (magicBytes.Length != 4 || Encoding.ASCII.GetString(magicBytes) != FileMagic)
        {
            throw new InvalidDataException("Invalid tables.bin magic.");
        }
        ushort version = reader.ReadUInt16();
        if (version != CurrentVersion)
        {
            throw new InvalidDataException($"Unsupported tables.bin version: {version}");
        }
        int count = reader.ReadInt32();
        if (count < 0 || count > 100000)
        {
            throw new InvalidDataException($"Invalid table pack count: {count}");
        }
        var result = new List<Entry>(count);
        for (int i = 0; i < count; i++)
        {
            string name = BinaryTable.ReadUtf8(reader);
            string relativePath = BinaryTable.ReadUtf8(reader);
            int byteLength = reader.ReadInt32();
            if (byteLength <= 0 || byteLength > 256 * 1024 * 1024)
            {
                throw new InvalidDataException($"Invalid table payload length: {byteLength}");
            }
            byte[] payload = reader.ReadBytes(byteLength);
            if (payload.Length != byteLength)
            {
                throw new EndOfStreamException();
            }
            BinaryTable table = BinaryTable.FromBytes(payload);
            result.Add(new Entry(name, relativePath, table));
        }
        return result;
    }
}
