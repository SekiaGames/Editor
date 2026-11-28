using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEditor.Game.Generated.Tables;

namespace WorldEdit.Edit;

[Flags]
public enum DoodadPathingBits : byte
{
    None = 0,
    Unwalkable = 1,
    Unflyable = 2,
    Unbuildable = 4,
}

public sealed class DoodadPathingMask
{
    public int Width;
    public int Height;
    public DoodadPathingBits[] Cells;
    public bool Homogeneous = true;
}

public static class DoodadPathingMasks
{
    private static Dictionary<string, DoodadPathingMask> _byName;

    public static int Count
    {
        get
        {
            EnsureLoaded();
            return _byName.Count;
        }
    }

    public static DoodadPathingMask Get(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }
        EnsureLoaded();
        return _byName.TryGetValue(name, out DoodadPathingMask mask) ? mask : null;
    }

    public static DoodadPathingMask For(DoodadDefinition definition)
    {
        return definition == null ? null : Get(definition.PathTex);
    }

    private static void EnsureLoaded()
    {
        if (_byName != null)
        {
            return;
        }

        _byName = new Dictionary<string, DoodadPathingMask>(StringComparer.OrdinalIgnoreCase);
        string[] names = PathingTextureMasks.Names;
        string[] values = PathingTextureMasks.Values;
        for (int index = 0; index < names.Length && index < values.Length; index++)
        {
            string[] parts = values[index].Split(',', 3);
            if (parts.Length != 3
                || !int.TryParse(parts[0], out int width)
                || !int.TryParse(parts[1], out int height)
                || width <= 0
                || height <= 0)
            {
                continue;
            }

            string bits = parts[2];
            var cells = new DoodadPathingBits[width * height];
            for (int cell = 0; cell < cells.Length && cell < bits.Length; cell++)
            {
                cells[cell] = (DoodadPathingBits)(bits[cell] - '0');
            }

            var mask = new DoodadPathingMask
            {
                Width = width,
                Height = height,
                Cells = cells,
                Homogeneous = true,
            };
            for (int cell = 1; cell < cells.Length; cell++)
            {
                if (cells[cell] != cells[0])
                {
                    mask.Homogeneous = false;
                    break;
                }
            }
            _byName[names[index]] = mask;
        }
    }
}

public readonly struct DoodadFootprintView
{
    private readonly DoodadPathingMask _mask;
    private readonly int _rotation;

    public int Width { get; }
    public int Height { get; }

    public DoodadFootprintView(DoodadPathingMask mask, int degrees)
    {
        _mask = mask;
        _rotation = DoodadFootprintRules.QuantizeDegrees(degrees);
        bool swap = _rotation % 180 != 0;
        Width = mask == null ? 1 : swap ? mask.Height : mask.Width;
        Height = mask == null ? 1 : swap ? mask.Width : mask.Height;
    }

    public DoodadPathingBits this[int x, int y]
    {
        get
        {
            if (_mask == null)
            {
                return DoodadPathingBits.None;
            }
            if (x < 0 || x >= Width || y < 0 || y >= Height)
            {
                return DoodadPathingBits.None;
            }

            int sx = x;
            int sy = y;
            switch (_rotation)
            {
                case 90:
                    sx = y;
                    sy = _mask.Height - 1 - x;
                    break;
                case 180:
                    sx = _mask.Width - 1 - x;
                    sy = _mask.Height - 1 - y;
                    break;
                case 270:
                    sx = _mask.Width - 1 - y;
                    sy = x;
                    break;
            }
            return _mask.Cells[(_mask.Height - 1 - sy) * _mask.Width + sx];
        }
    }
}

public static class DoodadFootprintRules
{
    private const float Pi = MathF.PI;

    public static int QuantizeDegrees(int degrees)
    {
        int angle = degrees % 360;
        angle -= angle % 90;
        return angle < 0 ? angle + 360 : angle;
    }

    public static int Degrees(float radians)
    {
        return (int)MathF.Round(radians * 180f / Pi);
    }

    public static Vector2 AcceptablePosition(Vector2 position, DoodadPathingMask mask, float angle, bool forceGridAligned = false)
    {
        if (mask == null)
        {
            if (!forceGridAligned)
            {
                return position;
            }
            return new Vector2(RoundHalf(position.X * 2f) * 0.5f, RoundHalf(position.Y * 2f) * 0.5f);
        }

        int rotation = Degrees(angle);
        int rotatedWidth = rotation % 180 != 0 ? mask.Height : mask.Width;
        int rotatedHeight = rotation % 180 != 0 ? mask.Width : mask.Height;

        var extra = new Vector2(rotatedWidth % 4 != 0 ? 0.25f : 0f, rotatedHeight % 4 != 0 ? 0.25f : 0f);
        return new Vector2(
            RoundHalf((position.X + extra.X) * 2f) * 0.5f - extra.X,
            RoundHalf((position.Y + extra.Y) * 2f) * 0.5f - extra.Y);
    }

    public static float AcceptableAngle(DoodadDefinition definition, DoodadPathingMask mask, float target)
    {
        if (definition != null && definition.FixedRotation >= 0f)
        {
            return MathF.PI * definition.FixedRotation / 180f;
        }
        if (mask == null)
        {
            return target;
        }
        if (mask.Width == mask.Height && mask.Homogeneous)
        {
            return target;
        }
        return ((int)((target + Pi * 0.25f) / (Pi * 0.5f)) % 4) * Pi * 0.5f;
    }

    public static float RandomAngle(DoodadDefinition definition, DoodadPathingMask mask, Random random)
    {
        float target = (float)random.NextDouble() * Pi * 2f;
        return AcceptableAngle(definition, mask, target);
    }

    public static float ClampScale(DoodadDefinition definition, float scale)
    {
        if (definition == null)
        {
            return scale;
        }
        float min = MathF.Min(definition.MinScale, definition.MaxScale);
        float max = MathF.Max(definition.MinScale, definition.MaxScale);
        return Mathf.Clamp(scale, min, max);
    }

    public static float RandomScale(DoodadDefinition definition, Random random)
    {
        if (definition == null)
        {
            return 1f;
        }
        float min = MathF.Min(definition.MinScale, definition.MaxScale);
        float max = MathF.Max(definition.MinScale, definition.MaxScale);
        if (max <= min)
        {
            return min;
        }
        return min + (float)random.NextDouble() * (max - min);
    }

    private static float RoundHalf(float value)
    {
        return value >= 0f ? MathF.Floor(value + 0.5f) : MathF.Ceiling(value - 0.5f);
    }
}