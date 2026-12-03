using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WorldEdit.Core.Map;

public sealed class GmapManifest
{
    public int Format { get; set; } = 2;
    public string Generator { get; set; } = "WorldEditor";
    public string Name { get; set; } = "unknown";
    public string Source { get; set; } = "";
    public string Tileset { get; set; } = "L";
    public int Width { get; set; }
    public int Height { get; set; }
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public string BuiltAt { get; set; } = "";
    public List<string> Files { get; } = new();
}

public static class GmapArchive
{
    private const uint MagicGdpc = 0x43504447;
    private const uint FormatVersion = 4;
    private const uint GodotMajor = 4;
    private const uint GodotMinor = 7;
    private const uint GodotPatch = 2;
    private const uint PackRelFileBaseFlag = 2;
    private const ulong FilesBaseOffset = 128;
    private const int Alignment = 32;
    private const string ManifestArchivePath = "gmap/manifest.json";
    private const string MapPrefix = "gmap/map/";

    public sealed record LoadedPackage(GmapManifest Manifest, List<(string Name, byte[] Data)> Entries);

    public static LoadedPackage Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException($"找不到地图文件: {path}");
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false);

        if (stream.Length < 40 || reader.ReadUInt32() != MagicGdpc)
        {
            throw new InvalidDataException($"不是有效的 .gmap (GDPC) 文件: {path}");
        }

        uint packVersion = reader.ReadUInt32();
        reader.ReadUInt32();
        reader.ReadUInt32();
        reader.ReadUInt32();
        uint flags = reader.ReadUInt32();
        long filesBase = reader.ReadInt64();
        long dirOffset = packVersion >= 3 ? reader.ReadInt64() : 0;

        if (packVersion >= 3 && dirOffset > 0)
        {
            stream.Position = dirOffset;
        }
        else
        {
            stream.Position = 16 * 4 + (packVersion >= 2 ? 32 : 24);
        }

        uint fileCount = reader.ReadUInt32();
        if (fileCount > 100000)
        {
            throw new InvalidDataException($"gmap 文件条目数量异常: {fileCount}");
        }

        var items = new List<(string ArchivePath, long Offset, long Size)>();
        for (uint i = 0; i < fileCount; i++)
        {
            int pathLength = reader.ReadInt32();
            if (pathLength <= 0 || pathLength > 4096)
            {
                throw new InvalidDataException($"gmap 路径长度异常: {pathLength}");
            }
            byte[] pathBytes = reader.ReadBytes(pathLength);
            string archivePath = Encoding.UTF8.GetString(pathBytes).TrimEnd('\0').Replace('\\', '/');
            if (archivePath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
            {
                archivePath = archivePath["res://".Length..];
            }
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            reader.ReadBytes(16);
            reader.ReadUInt32();
            long absoluteOffset = (flags & PackRelFileBaseFlag) != 0 ? filesBase + offset : offset;
            items.Add((archivePath, absoluteOffset, size));
        }

        GmapManifest manifest = null;
        var entries = new List<(string Name, byte[] Data)>();
        foreach (var item in items)
        {
            if (item.Size < 0 || item.Offset < 0 || item.Offset + item.Size > stream.Length)
            {
                throw new InvalidDataException($"gmap 条目越界: {item.ArchivePath}");
            }
            bool isManifest = string.Equals(item.ArchivePath, ManifestArchivePath,
                StringComparison.OrdinalIgnoreCase);
            bool isMap = item.ArchivePath.StartsWith(MapPrefix, StringComparison.OrdinalIgnoreCase);
            if (!isManifest && !isMap)
            {
                continue;
            }

            stream.Position = item.Offset;
            byte[] data = reader.ReadBytes((int)item.Size);

            if (isManifest)
            {
                manifest = ParseManifest(data);
            }
            else
            {
                string name = item.ArchivePath[MapPrefix.Length..];
                if (!string.IsNullOrEmpty(name))
                {
                    entries.Add((name, data));
                }
            }
        }

        if (manifest == null)
        {
            throw new InvalidDataException("gmap 缺少 gmap/manifest.json");
        }

        return new LoadedPackage(manifest, entries);
    }

    public static long Write(string outputPath, GmapManifest manifest,
        IReadOnlyList<(string Name, byte[] Data)> entries, string embedPack = null)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("输出路径不能为空", nameof(outputPath));
        }

        var sortedEntries = new List<(string Name, byte[] Data)>(entries.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            string normalized = entry.Name.Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrEmpty(normalized))
            {
                continue;
            }
            string ext = Path.GetExtension(normalized).ToLowerInvariant();
            if (ext is ".blp" or ".tga" or ".mdx" or ".mdl")
            {
                throw new InvalidDataException($"gmap 不能包含未转换的暴雪资源: {normalized}");
            }
            if (!seen.Add(normalized))
            {
                continue;
            }
            sortedEntries.Add((normalized, entry.Data ?? Array.Empty<byte>()));
        }
        sortedEntries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));

        manifest.Files.Clear();
        foreach (var entry in sortedEntries)
        {
            manifest.Files.Add(entry.Name);
        }
        if (string.IsNullOrEmpty(manifest.Source))
        {
            manifest.Source = Path.GetFileName(outputPath);
        }
        manifest.BuiltAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        byte[] manifestBytes = SerializeManifest(manifest);

        var packed = new List<(string ArchivePath, byte[] Data, long RelOffset, byte[] Md5)>(sortedEntries.Count + 1);
        long currentOffset = 0;

        void AddPayload(string archivePath, byte[] data)
        {
            byte[] md5 = MD5.HashData(data);
            packed.Add((archivePath, data, currentOffset, md5));
            currentOffset += AlignUp(data.Length, Alignment);
        }

        AddPayload(ManifestArchivePath, manifestBytes);
        foreach (var entry in sortedEntries)
        {
            AddPayload(MapPrefix + entry.Name, entry.Data);
        }

        if (!string.IsNullOrWhiteSpace(embedPack))
        {
            if (!File.Exists(embedPack))
            {
                throw new FileNotFoundException(
                    $"缺少 extract 打包缓存：{embedPack}（先跑 extract.command 生成 Editor/.godot/extract.pck）");
            }
            return WriteEmbedded(outputPath, packed, embedPack);
        }

        long dirOffset = (long)FilesBaseOffset + currentOffset;

        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory, Encoding.UTF8, leaveOpen: true);

        writer.Write(MagicGdpc);
        writer.Write(FormatVersion);
        writer.Write(GodotMajor);
        writer.Write(GodotMinor);
        writer.Write(GodotPatch);
        writer.Write(PackRelFileBaseFlag);
        writer.Write(FilesBaseOffset);
        writer.Write((ulong)dirOffset);
        writer.Write(new byte[(int)FilesBaseOffset - 40]);

        foreach (var item in packed)
        {
            writer.Write(item.Data);
            int pad = (int)(AlignUp(item.Data.Length, Alignment) - item.Data.Length);
            if (pad > 0)
            {
                writer.Write(new byte[pad]);
            }
        }

        writer.Write((uint)packed.Count);
        foreach (var item in packed)
        {
            byte[] rawPath = Encoding.UTF8.GetBytes(item.ArchivePath);
            int paddedLen = (rawPath.Length + 3) & ~3;
            writer.Write(paddedLen);
            writer.Write(rawPath);
            if (paddedLen > rawPath.Length)
            {
                writer.Write(new byte[paddedLen - rawPath.Length]);
            }
            writer.Write((ulong)item.RelOffset);
            writer.Write((ulong)item.Data.Length);
            writer.Write(item.Md5);
            writer.Write(0u);
        }

        writer.Flush();
        string full = Path.GetFullPath(outputPath);
        string directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        byte[] outputBytes = memory.ToArray();
        File.WriteAllBytes(full, outputBytes);
        return outputBytes.LongLength;
    }

    private sealed record PackItem(string ArchivePath, byte[] Data, string SourcePath, long SourceOffset, long Size);

    private static long WriteEmbedded(string outputPath,
        List<(string ArchivePath, byte[] Data, long RelOffset, byte[] Md5)> packed, string embedPack)
    {
        var items = new List<PackItem>(packed.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in packed)
        {
            seen.Add(entry.ArchivePath);
            items.Add(new PackItem(entry.ArchivePath, entry.Data, null, 0, entry.Data.Length));
        }
        foreach (ExtractPack.Entry entry in ExtractPack.Read(embedPack))
        {
            if (string.IsNullOrEmpty(entry.Path) || !seen.Add(entry.Path))
            {
                continue;
            }
            items.Add(new PackItem(entry.Path, null, embedPack, entry.Offset, entry.Size));
        }

        string full = Path.GetFullPath(outputPath);
        string directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        string temp = full + ".tmp";

        var dirEntries = new List<(string Path, long Offset, long Size, byte[] Md5)>(items.Count);
        long relative = 0;
        using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        using (var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
        using (var embed = new FileStream(embedPack, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        {
            output.Write(new byte[(int)FilesBaseOffset]);
            foreach (PackItem item in items)
            {
                byte[] md5 = item.Data != null
                    ? WriteMemory(output, item.Data)
                    : CopyRange(embed, output, item.SourceOffset, item.Size);
                int pad = (int)(AlignUp(item.Size, Alignment) - item.Size);
                if (pad > 0)
                {
                    output.Write(new byte[pad]);
                }
                dirEntries.Add((item.ArchivePath, relative, item.Size, md5));
                relative += AlignUp(item.Size, Alignment);
            }

            long dirOffset = (long)FilesBaseOffset + relative;
            writer.Write((uint)dirEntries.Count);
            foreach (var entry in dirEntries)
            {
                byte[] rawPath = Encoding.UTF8.GetBytes(entry.Path);
                int paddedLength = (rawPath.Length + 3) & ~3;
                writer.Write(paddedLength);
                writer.Write(rawPath);
                if (paddedLength > rawPath.Length)
                {
                    writer.Write(new byte[paddedLength - rawPath.Length]);
                }
                writer.Write((ulong)entry.Offset);
                writer.Write((ulong)entry.Size);
                writer.Write(entry.Md5);
                writer.Write(0u);
            }

            writer.Flush();
            output.Flush();
            output.Position = 0;
            writer.Write(MagicGdpc);
            writer.Write(FormatVersion);
            writer.Write(GodotMajor);
            writer.Write(GodotMinor);
            writer.Write(GodotPatch);
            writer.Write(PackRelFileBaseFlag);
            writer.Write(FilesBaseOffset);
            writer.Write((ulong)dirOffset);
            writer.Write(new byte[(int)FilesBaseOffset - 40]);
            writer.Flush();
        }

        File.Move(temp, full, true);
        return new FileInfo(full).Length;
    }

    private static byte[] WriteMemory(FileStream output, byte[] data)
    {
        output.Write(data);
        return MD5.HashData(data);
    }

    private static byte[] CopyRange(FileStream source, FileStream output, long offset, long size)
    {
        source.Position = offset;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        byte[] buffer = new byte[1 << 20];
        long remaining = size;
        while (remaining > 0)
        {
            int want = (int)Math.Min(buffer.Length, remaining);
            int read = source.Read(buffer, 0, want);
            if (read <= 0)
            {
                throw new EndOfStreamException($"extract.pck 数据不足: {source.Name}");
            }
            output.Write(buffer, 0, read);
            hash.AppendData(buffer, 0, read);
            remaining -= read;
        }
        return hash.GetHashAndReset();
    }

    private static GmapManifest ParseManifest(byte[] data)
    {
        using JsonDocument document = JsonDocument.Parse(data);
        JsonElement root = document.RootElement;
        var manifest = new GmapManifest
        {
            Format = root.TryGetProperty("format", out JsonElement f) ? f.GetInt32() : 2,
            Generator = root.TryGetProperty("generator", out JsonElement g) ? g.GetString() ?? "" : "",
            Name = root.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "unknown" : "unknown",
            Source = root.TryGetProperty("source", out JsonElement s) ? s.GetString() ?? "" : "",
            Tileset = root.TryGetProperty("tileset", out JsonElement t) ? t.GetString() ?? "L" : "L",
            Width = root.TryGetProperty("width", out JsonElement w) ? w.GetInt32() : 0,
            Height = root.TryGetProperty("height", out JsonElement h) ? h.GetInt32() : 0,
            OffsetX = root.TryGetProperty("offset_x", out JsonElement ox) ? ox.GetSingle() : 0f,
            OffsetY = root.TryGetProperty("offset_y", out JsonElement oy) ? oy.GetSingle() : 0f,
            BuiltAt = root.TryGetProperty("built_at", out JsonElement b) ? b.GetString() ?? "" : "",
        };
        if (root.TryGetProperty("files", out JsonElement files) && files.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in files.EnumerateArray())
            {
                string file = item.GetString();
                if (!string.IsNullOrEmpty(file))
                {
                    manifest.Files.Add(file);
                }
            }
        }
        return manifest;
    }

    private static byte[] SerializeManifest(GmapManifest manifest)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("built_at", manifest.BuiltAt);
            writer.WriteStartArray("files");
            foreach (string file in manifest.Files)
            {
                writer.WriteStringValue(file);
            }
            writer.WriteEndArray();
            writer.WriteNumber("format", manifest.Format);
            writer.WriteString("generator", manifest.Generator);
            writer.WriteNumber("height", manifest.Height);
            writer.WriteString("name", manifest.Name);
            writer.WriteNumber("offset_x", manifest.OffsetX);
            writer.WriteNumber("offset_y", manifest.OffsetY);
            writer.WriteString("source", manifest.Source);
            writer.WriteString("tileset", manifest.Tileset);
            writer.WriteNumber("width", manifest.Width);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    private static long AlignUp(long value, int alignment)
    {
        long rem = value % alignment;
        return rem == 0 ? value : value + (alignment - rem);
    }
}
