using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WorldEdit.Core.Formats.W3x;

public sealed class W3rRegion
{
    public float Left;
    public float Bottom;
    public float Right;
    public float Top;
    public string Name = "";
    public int CreationNumber;
    public string WeatherId = "";
    public string AmbientId = "";
    public byte[] ColorBgra = { 0, 0, 255, 255 };
    public uint BlockCamera;
    public uint AlphaTileMinimapColor;

    public W3rRegion Clone()
    {
        return new W3rRegion
        {
            Left = Left,
            Bottom = Bottom,
            Right = Right,
            Top = Top,
            Name = Name,
            CreationNumber = CreationNumber,
            WeatherId = WeatherId,
            AmbientId = AmbientId,
            ColorBgra = (byte[])ColorBgra.Clone(),
            BlockCamera = BlockCamera,
            AlphaTileMinimapColor = AlphaTileMinimapColor,
        };
    }

    public void Normalize()
    {
        if (Left > Right)
        {
            (Left, Right) = (Right, Left);
        }
        if (Bottom > Top)
        {
            (Bottom, Top) = (Top, Bottom);
        }
    }
}

public sealed class W3rRegions
{
    public const int WriteVersion = 7;

    public int Version { get; private set; } = WriteVersion;
    public bool Loaded { get; private set; }
    public List<W3rRegion> Regions { get; } = new();

    public static W3rRegions Parse(byte[] data)
    {
        var regions = new W3rRegions { Loaded = true };
        if (data == null || data.Length < 8)
        {
            return regions;
        }

        var reader = new W3xBinaryReader(data);
        regions.Version = reader.I32();
        int count = reader.Count(100000);
        for (int index = 0; index < count; index++)
        {
            var region = new W3rRegion
            {
                Left = reader.F32(),
                Bottom = reader.F32(),
                Right = reader.F32(),
                Top = reader.F32(),
                Name = reader.NullString(Encoding.UTF8),
                CreationNumber = reader.I32(),
                WeatherId = reader.FourCc(),
                AmbientId = reader.NullString(Encoding.UTF8),
            };
            region.ColorBgra = reader.Bytes(4);
            if (regions.Version >= 7)
            {
                region.BlockCamera = reader.U32();
                region.AlphaTileMinimapColor = reader.U32();
            }
            regions.Regions.Add(region);
        }
        return regions;
    }

    public byte[] ToBytes()
    {
        bool needsVersion7 = false;
        foreach (W3rRegion region in Regions)
        {
            if (region.BlockCamera != 0 || region.AlphaTileMinimapColor != 0)
            {
                needsVersion7 = true;
                break;
            }
        }
        int version = Version == 5 && !needsVersion7 ? 5 : WriteVersion;
        var writer = new W3xBinaryWriter();
        writer.I32(version);
        writer.I32(Regions.Count);
        foreach (W3rRegion region in Regions)
        {
            writer.F32(region.Left);
            writer.F32(region.Bottom);
            writer.F32(region.Right);
            writer.F32(region.Top);
            writer.NullString(region.Name ?? "");
            writer.I32(region.CreationNumber);
            writer.FourCc(region.WeatherId ?? "");
            writer.NullString(region.AmbientId ?? "");
            byte[] color = region.ColorBgra ?? new byte[4];
            writer.Bytes(color.Length >= 4 ? color[..4] : new byte[4]);
            if (version >= 7)
            {
                writer.U32(region.BlockCamera);
                writer.U32(region.AlphaTileMinimapColor);
            }
        }
        return writer.ToArray();
    }

    public int NextCreationNumber()
    {
        int number = 0;
        foreach (W3rRegion region in Regions)
        {
            number = Math.Max(number, region.CreationNumber + 1);
        }
        return number;
    }

    public string NextName()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (W3rRegion region in Regions)
        {
            used.Add(region.Name ?? "");
        }
        for (int counter = 0; ; counter++)
        {
            string name = $"区域 {counter:000}";
            if (!used.Contains(name))
            {
                return name;
            }
        }
    }
}