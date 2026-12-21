using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.World;

public sealed class TerrainShadowMap
{
    private const float TexelWorldSize = 32f;

    public const float MapStartHour = 8f;

    private sealed class ShadowStamp
    {
        public byte[] Pixels;
        public int Width;
        public int Height;
        public int Column;
        public int TopRow;
        public Rect2I Bounds;
    }

    private readonly int _columns;
    private readonly int _rows;
    private readonly byte[] _base;
    private readonly byte[] _treeAlpha;
    private readonly byte[] _result;
    private readonly Image _image;
    private readonly ImageTexture _texture;
    private readonly byte[] _bakedShadow;
    private readonly List<ShadowStamp> _stamps = new();
    private readonly Dictionary<DoodadPlacement, ShadowStamp> _stampByEntry = new();
    private readonly Dictionary<string, Image> _textureCache = new(StringComparer.OrdinalIgnoreCase);
    private float _strength = 1f;

    public TerrainShadowMap(W3eTerrain terrain, ShaderMaterial material,
        IReadOnlyList<DoodadShadow> shadows, ShaderMaterial cliffMaterial, byte[] bakedShadow,
        float dayHour = MapStartHour)
    {
        _strength = SunShadowStrength(dayHour);
        _bakedShadow = bakedShadow;
        _columns = Math.Max(1, (terrain.Width - 1) * 4);
        _rows = Math.Max(1, (terrain.Height - 1) * 4);
        _base = new byte[_columns * _rows];
        _treeAlpha = new byte[_base.Length];
        _result = new byte[_base.Length];

        int bakedBytes = ReadBakedShadow(bakedShadow);
        int missingTextures = AddStamps(shadows);

        ComposeRegion(Full);
        _image = Image.CreateFromData(_columns, _rows, false, Image.Format.L8, _result);
        _texture = ImageTexture.CreateFromImage(_image);

        BindShadow(material);
        BindShadow(cliffMaterial);

        int strongest = 0;
        foreach (byte value in _result)
        {
            strongest = Math.Max(strongest, value);
        }
        GD.Print($"[SHADOW] 阴影图 {_columns}x{_rows}，war3map.shd {bakedBytes} 字节，"
            + $"投影 {_stamps.Count} 个，缺贴图 {missingTextures}，最强 {strongest}");
    }

    public void Apply(DoodadShadow shadow)
    {
        if (shadow?.Entry == null)
        {
            return;
        }

        Image image = ShadowTexture(shadow.TextureName);
        if (image == null)
        {
            Remove(shadow.Entry);
            return;
        }

        var bounds = new Rect2I(0, 0, _columns, _rows);
        ShadowStamp previous = null;
        if (_stampByEntry.TryGetValue(shadow.Entry, out previous))
        {
            _stamps.Remove(previous);
        }

        var stamp = new ShadowStamp
        {
            Pixels = image.GetData(),
            Width = image.GetWidth(),
            Height = image.GetHeight(),
            Column = Mathf.FloorToInt(-shadow.Position.X / TexelWorldSize)
                - Mathf.RoundToInt(image.GetWidth() * 0.3f),
            TopRow = Mathf.FloorToInt(shadow.Position.Z / TexelWorldSize)
                + Mathf.RoundToInt(image.GetHeight() * 0.7f),
        };
        stamp.Bounds = StampBounds(stamp);

        if (previous != null && previous.Column == stamp.Column && previous.TopRow == stamp.TopRow
            && previous.Width == stamp.Width && previous.Height == stamp.Height)
        {
            _stamps.Add(previous);
            return;
        }

        if (previous != null)
        {
            ClearBase(previous.Bounds);
            bounds = Union(bounds, previous.Bounds);
        }
        ClearBase(stamp.Bounds);
        _stamps.Add(stamp);
        _stampByEntry[shadow.Entry] = stamp;
        bounds = Union(bounds, stamp.Bounds);
        Refresh(bounds);
    }

    public void Remove(DoodadPlacement entry)
    {
        if (entry == null || !_stampByEntry.TryGetValue(entry, out ShadowStamp stamp))
        {
            return;
        }

        _stampByEntry.Remove(entry);
        _stamps.Remove(stamp);
        ClearBase(stamp.Bounds);
        Refresh(stamp.Bounds);
    }

    public void ClearBakedRegion(Rect2I tiles)
    {
        if (tiles.Size.X <= 0 || tiles.Size.Y <= 0)
        {
            return;
        }
        var area = new Rect2I(
            tiles.Position.X * 4 - 4,
            tiles.Position.Y * 4 - 4,
            tiles.Size.X * 4 + 8,
            tiles.Size.Y * 4 + 8);
        ClearBase(area);
        ClearBakedData(area);
        Refresh(area);
    }

    private void ClearBakedData(Rect2I area)
    {
        if (_bakedShadow == null)
        {
            return;
        }
        Rect2I clipped = area.Intersection(Full);
        for (int row = clipped.Position.Y; row < clipped.Position.Y + clipped.Size.Y; row++)
        {
            int start = row * _columns + clipped.Position.X;
            if (start >= _bakedShadow.Length)
            {
                break;
            }
            Array.Clear(_bakedShadow, start, Math.Min(clipped.Size.X, _bakedShadow.Length - start));
        }
    }

    private void Refresh(Rect2I area)
    {
        if (_image == null)
        {
            return;
        }
        ComposeRegion(area);
        _image.SetData(_columns, _rows, false, Image.Format.L8, _result);
        _texture.Update(_image);
    }

    private static Rect2I Union(Rect2I left, Rect2I right)
    {
        int x = Math.Min(left.Position.X, right.Position.X);
        int y = Math.Min(left.Position.Y, right.Position.Y);
        int right2 = Math.Max(left.Position.X + left.Size.X, right.Position.X + right.Size.X);
        int bottom = Math.Max(left.Position.Y + left.Size.Y, right.Position.Y + right.Size.Y);
        return new Rect2I(x, y, right2 - x, bottom - y);
    }

    private Rect2I Full => new(0, 0, _columns, _rows);

    private Image ShadowTexture(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }
        string key = name.Trim();
        if (!_textureCache.TryGetValue(key, out Image image))
        {
            image = War3Assets.LoadImageOrNull(ShadowTexturePath(key));
            _textureCache[key] = image;
        }
        return image;
    }

    private void ClearBase(Rect2I area)
    {
        Rect2I clipped = area.Intersection(Full);
        for (int row = clipped.Position.Y; row < clipped.Position.Y + clipped.Size.Y; row++)
        {
            Array.Clear(_base, row * _columns + clipped.Position.X, clipped.Size.X);
        }
    }

    private void BindShadow(ShaderMaterial material)
    {
        if (material == null)
        {
            return;
        }
        material.SetShaderParameter("shadow_map", _texture);
        material.SetShaderParameter("shadow_scale",
            new Vector2(-1f / (_columns * TexelWorldSize), 1f / (_rows * TexelWorldSize)));
        material.SetShaderParameter("shadow_strength", 1f);
        material.SetShaderParameter("shadow_enabled", true);
    }

    public static float SunShadowStrength(float hour)
    {
        if (hour < 6f || hour >= 19f)
        {
            return 0f;
        }
        if (hour < 9f)
        {
            return (hour - 6f) / 3f;
        }
        if (hour > 16f)
        {
            return (19f - hour) / 3f;
        }
        return 1f;
    }

    public void SetStrength(float strength)
    {
        strength = float.IsFinite(strength) ? Mathf.Clamp(strength, 0f, 1f) : 1f;
        if (Mathf.Abs(strength - _strength) < 0.02f)
        {
            return;
        }
        _strength = strength;
        Refresh(Full);
    }

    private int ReadBakedShadow(byte[] data)
    {
        if (data == null)
        {
            return 0;
        }
        int count = Math.Min(_base.Length, data.Length);
        for (int i = 0; i < count; i++)
        {
            _base[i] = (byte)(data[i] / 2);
        }
        return data.Length;
    }

    private int AddStamps(IReadOnlyList<DoodadShadow> shadows)
    {
        if (shadows == null)
        {
            return 0;
        }

        int missing = 0;
        foreach (DoodadShadow shadow in shadows)
        {
            if (string.IsNullOrWhiteSpace(shadow.TextureName))
            {
                continue;
            }
            Image image = ShadowTexture(shadow.TextureName);
            if (image == null)
            {
                missing++;
                continue;
            }

            var stamp = new ShadowStamp
            {
                Pixels = image.GetData(),
                Width = image.GetWidth(),
                Height = image.GetHeight(),
                Column = Mathf.FloorToInt(-shadow.Position.X / TexelWorldSize)
                    - Mathf.RoundToInt(image.GetWidth() * 0.3f),
                TopRow = Mathf.FloorToInt(shadow.Position.Z / TexelWorldSize)
                    + Mathf.RoundToInt(image.GetHeight() * 0.7f),
            };
            stamp.Bounds = StampBounds(stamp);
            _stamps.Add(stamp);
            if (shadow.Entry != null)
            {
                _stampByEntry[shadow.Entry] = stamp;
            }
        }
        return missing;
    }

    private static string ShadowTexturePath(string name)
    {
        string path = name.Replace('\\', '/');
        if (!path.StartsWith("ReplaceableTextures", StringComparison.OrdinalIgnoreCase))
        {
            path = "ReplaceableTextures/Shadows/" + path;
        }
        if (path.EndsWith(".blp", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4] + ".png";
        }
        return System.IO.Path.HasExtension(path) ? path : path + ".png";
    }

    private Rect2I StampBounds(ShadowStamp stamp)
    {
        int left = Math.Max(0, stamp.Column);
        int right = Math.Min(_columns, stamp.Column + stamp.Width);
        int top = Math.Max(0, stamp.TopRow - stamp.Height + 1);
        int bottom = Math.Min(_rows, stamp.TopRow + 1);
        return new Rect2I(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    private void ComposeRegion(Rect2I area)
    {
        Rect2I clipped = area.Intersection(Full);
        if (clipped.Size.X <= 0 || clipped.Size.Y <= 0)
        {
            return;
        }

        int rowEnd = clipped.Position.Y + clipped.Size.Y;
        for (int row = clipped.Position.Y; row < rowEnd; row++)
        {
            Array.Clear(_treeAlpha, row * _columns + clipped.Position.X, clipped.Size.X);
        }

        foreach (ShadowStamp stamp in _stamps)
        {
            Rect2I overlap = stamp.Bounds.Intersection(clipped);
            if (overlap.Size.X <= 0 || overlap.Size.Y <= 0)
            {
                continue;
            }
            for (int row = overlap.Position.Y; row < overlap.Position.Y + overlap.Size.Y; row++)
            {
                int pixelRow = stamp.TopRow - row;
                if (pixelRow < 0 || pixelRow >= stamp.Height)
                {
                    continue;
                }
                int target = row * _columns + overlap.Position.X;
                int source = (pixelRow * stamp.Width + overlap.Position.X - stamp.Column) * 4 + 3;
                for (int column = overlap.Position.X; column < overlap.Position.X + overlap.Size.X; column++, source += 4, target++)
                {
                    byte alpha = stamp.Pixels[source];
                    if (alpha > _treeAlpha[target])
                    {
                        _treeAlpha[target] = alpha;
                    }
                }
            }
        }

        for (int row = clipped.Position.Y; row < rowEnd; row++)
        {
            int index = row * _columns + clipped.Position.X;
            for (int column = 0; column < clipped.Size.X; column++, index++)
            {
                int trees = _strength <= 0f ? 0 : (int)MathF.Round(_treeAlpha[index] * _strength);
                if (trees > 255)
                {
                    trees = 255;
                }
                _result[index] = (byte)(_base[index] > trees ? _base[index] : trees);
            }
        }
    }
}
