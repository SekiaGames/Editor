using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WorldEdit.Core.Map;

public static class GmapCoordinateTransform
{
    public const string GodotCoordinateSpace = "godot";
    public const string MapCoordinateSpace = "map";

    private readonly record struct TerrainInfo(int Width, int Height, float OffsetX, float OffsetY);

    public static bool IsGodot(GmapManifest manifest)
    {
        return string.Equals(manifest?.CoordinateSpace, GodotCoordinateSpace, StringComparison.OrdinalIgnoreCase);
    }

    public static void ToLegacy(List<MapDocument.Entry> entries, GmapManifest manifest)
    {
        if (!IsGodot(manifest))
        {
            return;
        }
        byte[] w3e = Find(entries, "war3map.w3e");
        if (w3e == null)
        {
            return;
        }
        TerrainInfo terrain = ReadTerrainInfo(w3e);
        byte[] w3i = Find(entries, "war3map.w3i");
        int gameVersion = ReadGameVersion(w3i);
        Func<float, float> transformX = static x => -x;
        Func<float, float> transformY = static y => y;

        Replace(entries, "war3map.w3e", TransformTerrain(w3e, 0f, 0f));
        Replace(entries, "war3map.wpm", TransformPathing(Find(entries, "war3map.wpm")));
        Replace(entries, "war3map.w3i", TransformInfo(w3i, transformX, transformY));
        Replace(entries, "war3mapUnits.doo", TransformUnits(Find(entries, "war3mapUnits.doo"), gameVersion,
            transformX, transformY));
        Replace(entries, "war3map.doo", TransformDoodads(Find(entries, "war3map.doo"), transformX, transformY));
        Replace(entries, "war3map.w3r", TransformRegions(Find(entries, "war3map.w3r"), transformX, transformY));
        Replace(entries, "war3map.shd", TransformShadow(Find(entries, "war3map.shd"),
            Math.Max(1, (terrain.Width - 1) * 4), Math.Max(1, (terrain.Height - 1) * 4)));
    }

    public static List<(string Name, byte[] Data)> ToGodot(IReadOnlyList<(string Name, byte[] Data)> entries,
        out float offsetX, out float offsetY)
    {
        var source = new List<(string Name, byte[] Data)>(entries.Count);
        foreach (var entry in entries)
        {
            source.Add(entry);
        }
        byte[] w3e = Find(source, "war3map.w3e");
        if (w3e == null)
        {
            offsetX = 0f;
            offsetY = 0f;
            return source;
        }
        TerrainInfo terrain = ReadTerrainInfo(w3e);
        offsetX = -(terrain.Width - 1) * 128f;
        offsetY = 0f;
        byte[] w3i = Find(source, "war3map.w3i");
        int gameVersion = ReadGameVersion(w3i);
        float oldOffsetX = terrain.OffsetX;
        float oldOffsetY = terrain.OffsetY;
        Func<float, float> transformX = x => oldOffsetX - x;
        Func<float, float> transformY = y => y - oldOffsetY;
        int columns = Math.Max(1, (terrain.Width - 1) * 4);
        int rows = Math.Max(1, (terrain.Height - 1) * 4);

        for (int index = 0; index < source.Count; index++)
        {
            var entry = source[index];
            byte[] converted = entry.Name?.ToLowerInvariant() switch
            {
                "war3map.w3e" => TransformTerrain(entry.Data, offsetX, offsetY),
                "war3map.wpm" => TransformPathing(entry.Data),
                "war3map.w3i" => TransformInfo(entry.Data, transformX, transformY),
                "war3mapunits.doo" => TransformUnits(entry.Data, gameVersion, transformX, transformY),
                "war3map.doo" => TransformDoodads(entry.Data, transformX, transformY),
                "war3map.w3r" => TransformRegions(entry.Data, transformX, transformY),
                "war3map.shd" => TransformShadow(entry.Data, columns, rows),
                _ => entry.Data,
            };
            source[index] = (entry.Name, converted);
        }
        return source;
    }

    private static byte[] Find(IReadOnlyList<MapDocument.Entry> entries, string name)
    {
        foreach (MapDocument.Entry entry in entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Data;
            }
        }
        return null;
    }

    private static byte[] Find(IReadOnlyList<(string Name, byte[] Data)> entries, string name)
    {
        foreach (var entry in entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Data;
            }
        }
        return null;
    }

    private static void Replace(List<MapDocument.Entry> entries, string name, byte[] data)
    {
        if (data == null)
        {
            return;
        }
        foreach (MapDocument.Entry entry in entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                entry.Data = data;
                return;
            }
        }
    }

    private static TerrainInfo ReadTerrainInfo(byte[] data)
    {
        int textureCount = ReadI32(data, 13);
        int position = 17 + textureCount * 4;
        int cliffCount = ReadI32(data, position);
        position += 4 + cliffCount * 4;
        return new TerrainInfo(ReadI32(data, position), ReadI32(data, position + 4),
            ReadF32(data, position + 8), ReadF32(data, position + 12));
    }

    private static byte[] TransformTerrain(byte[] data, float offsetX, float offsetY)
    {
        int textureCount = ReadI32(data, 13);
        int position = 17 + textureCount * 4;
        int cliffCount = ReadI32(data, position);
        position += 4 + cliffCount * 4;
        int width = ReadI32(data, position);
        int height = ReadI32(data, position + 4);
        int corners = position + 16;
        byte[] output = new byte[data.Length];
        Buffer.BlockCopy(data, 0, output, 0, position);
        WriteI32(output, position, width);
        WriteI32(output, position + 4, height);
        WriteF32(output, position + 8, offsetX);
        WriteF32(output, position + 12, offsetY);
        int count = width * height;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int source = corners + (y * width + (width - 1 - x)) * 7;
                int target = corners + (y * width + x) * 7;
                if (source >= 0 && source + 7 <= data.Length && target + 7 <= output.Length)
                {
                    Buffer.BlockCopy(data, source, output, target, 7);
                }
            }
        }
        if (corners + count * 7 < data.Length)
        {
            Buffer.BlockCopy(data, corners + count * 7, output, corners + count * 7,
                data.Length - (corners + count * 7));
        }
        return output;
    }

    private static byte[] TransformPathing(byte[] data)
    {
        if (data == null || data.Length < 16 || Encoding.ASCII.GetString(data, 0, 4) != "MP3W")
        {
            return data;
        }
        int width = ReadI32(data, 8);
        int height = ReadI32(data, 12);
        byte[] output = (byte[])data.Clone();
        int cells = width * height;
        if (cells <= 0 || 16 + cells > data.Length)
        {
            return output;
        }
        for (int y = 0; y < height; y++)
        {
            int row = 16 + y * width;
            for (int x = 0; x < width; x++)
            {
                output[row + x] = data[row + (width - 1 - x)];
            }
        }
        return output;
    }

    private static byte[] TransformShadow(byte[] data, int columns, int rows)
    {
        if (data == null || columns <= 0 || rows <= 0 || data.Length < columns * rows)
        {
            return data;
        }
        byte[] output = (byte[])data.Clone();
        for (int y = 0; y < rows; y++)
        {
            int row = y * columns;
            for (int x = 0; x < columns; x++)
            {
                output[row + x] = data[row + (columns - 1 - x)];
            }
        }
        return output;
    }

    private static int ReadGameVersion(byte[] data)
    {
        if (data == null || data.Length < 20)
        {
            return 0;
        }
        int version = ReadI32(data, 0);
        if (version <= 27)
        {
            return 0;
        }
        return ReadI32(data, 12) * 100 + ReadI32(data, 16);
    }

    private static byte[] TransformInfo(byte[] data, Func<float, float> transformX, Func<float, float> transformY)
    {
        if (data == null || data.Length < 32)
        {
            return data;
        }
        byte[] output = (byte[])data.Clone();
        int position = 12;
        int version = ReadI32(data, 0);
        if (version > 27)
        {
            position += 16;
        }
        for (int index = 0; index < 4; index++)
        {
            SkipNullString(data, ref position);
        }
        int boundsPosition = position;
        bool hasBounds = false;
        for (int index = 0; index < 8; index++)
        {
            if (ReadF32(data, boundsPosition + index * 4) != 0f)
            {
                hasBounds = true;
                break;
            }
        }
        if (hasBounds)
        {
            for (int index = 0; index < 4; index++)
            {
                int at = boundsPosition + index * 8;
                float x = ReadF32(data, at);
                float y = ReadF32(data, at + 4);
                WriteF32(output, at, transformX(x));
                WriteF32(output, at + 4, transformY(y));
            }
        }
        position = boundsPosition + 32 + 16 + 8 + 4 + 1 + 4;
        if (version > 24)
        {
            SkipNullString(data, ref position);
        }
        for (int index = 0; index < 3; index++)
        {
            SkipNullString(data, ref position);
        }
        position += 4;
        if (version > 24)
        {
            SkipNullString(data, ref position);
        }
        for (int index = 0; index < 3; index++)
        {
            SkipNullString(data, ref position);
        }
        if (version > 24)
        {
            position += 24;
            SkipNullString(data, ref position);
            position += 5;
        }
        if (version >= 28)
        {
            position += 4;
        }
        if (version >= 31)
        {
            position += 8;
        }
        if (version >= 32)
        {
            position += 8;
        }
        if (version >= 33)
        {
            position += 4;
        }
        int probePosition = position;
        string probe = SkipNullString(data, ref position);
        if (IsMinimapPath(probe))
        {
            position += 8;
        }
        else
        {
            position = probePosition;
        }
        if (position + 4 > data.Length)
        {
            return output;
        }
        int playerCount = Math.Clamp(ReadI32(data, position), 0, 24);
        position += 4;
        for (int index = 0; index < playerCount; index++)
        {
            if (position + 16 > data.Length)
            {
                break;
            }
            position += 16;
            SkipNullString(data, ref position);
            if (position + 8 > data.Length)
            {
                break;
            }
            float startX = ReadF32(data, position);
            float startY = ReadF32(data, position + 4);
            if (startX != 0f || startY != 0f)
            {
                WriteF32(output, position, transformX(startX));
                WriteF32(output, position + 4, transformY(startY));
            }
            position += 16;
            if (version >= 31)
            {
                position += 8;
            }
            if (position > data.Length)
            {
                break;
            }
        }
        return output;
    }

    private static byte[] TransformUnits(byte[] data, int gameVersion,
        Func<float, float> transformX, Func<float, float> transformY)
    {
        if (data == null || data.Length < 16 || Encoding.ASCII.GetString(data, 0, 4) != "W3do")
        {
            return data;
        }
        byte[] output = (byte[])data.Clone();
        int version = ReadI32(data, 4);
        int count = Math.Clamp(ReadI32(data, 12), 0, 100000);
        bool hasSkin = gameVersion >= 132;
        int position = 16;
        for (int index = 0; index < count; index++)
        {
            if (position + 44 > data.Length)
            {
                break;
            }
            position += 8;
            int xPosition = position;
            float x = ReadF32(data, position);
            position += 4;
            int yPosition = position;
            float y = ReadF32(data, position);
            position += 24;
            if (hasSkin)
            {
                position += 4;
            }
            position += 15;
            if (version > 7)
            {
                position += 4;
            }
            if (position + 4 > data.Length)
            {
                break;
            }
            int setCount = Math.Clamp(ReadI32(data, position), 0, 256);
            position += 4;
            bool valid = true;
            for (int set = 0; set < setCount; set++)
            {
                if (position + 4 > data.Length)
                {
                    valid = false;
                    break;
                }
                int dropCount = Math.Clamp(ReadI32(data, position), 0, 256);
                position += 4 + dropCount * 8;
                if (position > data.Length)
                {
                    valid = false;
                    break;
                }
            }
            if (!valid)
            {
                break;
            }
            position += 12;
            if (version > 7)
            {
                position += 12;
            }
            if (position + 4 > data.Length)
            {
                break;
            }
            int inventoryCount = Math.Clamp(ReadI32(data, position), 0, 64);
            position += 4 + inventoryCount * 8;
            if (position + 4 > data.Length)
            {
                break;
            }
            int abilityCount = Math.Clamp(ReadI32(data, position), 0, 256);
            position += 4 + abilityCount * 12;
            if (position + 4 > data.Length)
            {
                break;
            }
            int randomMode = ReadI32(data, position);
            position += 4;
            if (randomMode == 0)
            {
                position += 4;
            }
            else if (randomMode == 1)
            {
                position += 8;
            }
            else if (randomMode == 2)
            {
                if (position + 4 > data.Length)
                {
                    break;
                }
                int choices = Math.Clamp(ReadI32(data, position), 0, 256);
                position += 4 + choices * 8;
            }
            position += 12;
            if (position > data.Length)
            {
                break;
            }
            WriteF32(output, xPosition, transformX(x));
            WriteF32(output, yPosition, transformY(y));
        }
        return output;
    }

    private static byte[] TransformDoodads(byte[] data, Func<float, float> transformX, Func<float, float> transformY)
    {
        if (data == null || data.Length < 16 || Encoding.ASCII.GetString(data, 0, 4) != "W3do")
        {
            return data;
        }
        int declared = ReadI32(data, 12);
        if (declared <= 0 || declared > 200000)
        {
            return data;
        }
        int stride = (data.Length - 16) / declared;
        if (stride < 26)
        {
            return data;
        }
        byte[] output = (byte[])data.Clone();
        for (int index = 0; index < declared; index++)
        {
            int at = 16 + stride * index;
            if (at + 16 > data.Length)
            {
                break;
            }
            float x = ReadF32(data, at + 8);
            float y = ReadF32(data, at + 12);
            WriteF32(output, at + 8, transformX(x));
            WriteF32(output, at + 12, transformY(y));
        }
        return output;
    }

    private static byte[] TransformRegions(byte[] data, Func<float, float> transformX, Func<float, float> transformY)
    {
        if (data == null || data.Length < 8)
        {
            return data;
        }
        byte[] output = (byte[])data.Clone();
        int version = ReadI32(data, 0);
        int count = Math.Clamp(ReadI32(data, 4), 0, 100000);
        int position = 8;
        for (int index = 0; index < count; index++)
        {
            if (position + 16 > data.Length)
            {
                break;
            }
            int rectPosition = position;
            float left = ReadF32(data, position);
            float bottom = ReadF32(data, position + 4);
            float right = ReadF32(data, position + 8);
            float top = ReadF32(data, position + 12);
            position += 16;
            SkipNullString(data, ref position);
            position += 4 + 4;
            SkipNullString(data, ref position);
            position += 4;
            if (version >= 7)
            {
                position += 8;
            }
            if (position > data.Length)
            {
                break;
            }
            float transformedLeft = transformX(left);
            float transformedRight = transformX(right);
            float newLeft = MathF.Min(transformedLeft, transformedRight);
            float newRight = MathF.Max(transformedLeft, transformedRight);
            float newBottom = transformY(bottom);
            float newTop = transformY(top);
            WriteF32(output, rectPosition, newLeft);
            WriteF32(output, rectPosition + 4, newBottom);
            WriteF32(output, rectPosition + 8, newRight);
            WriteF32(output, rectPosition + 12, newTop);
        }
        return output;
    }

    private static string SkipNullString(byte[] data, ref int position)
    {
        int start = position;
        while (position < data.Length && data[position] != 0)
        {
            position++;
        }
        string value = Encoding.UTF8.GetString(data, start, Math.Max(0, position - start));
        if (position < data.Length)
        {
            position++;
        }
        return value;
    }

    private static bool IsMinimapPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 260 || path.IndexOf('.') < 0)
        {
            return false;
        }
        foreach (char character in path)
        {
            if (character < 32 || character > 126)
            {
                return false;
            }
        }
        return true;
    }

    private static int ReadI32(byte[] data, int position)
    {
        return position >= 0 && position + 4 <= data.Length
            ? BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position))
            : 0;
    }

    private static float ReadF32(byte[] data, int position)
    {
        return position >= 0 && position + 4 <= data.Length
            ? BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(position))
            : 0f;
    }

    private static void WriteI32(byte[] data, int position, int value)
    {
        if (position >= 0 && position + 4 <= data.Length)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(position), value);
        }
    }

    private static void WriteF32(byte[] data, int position, float value)
    {
        if (position >= 0 && position + 4 <= data.Length)
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(position), value);
        }
    }
}
