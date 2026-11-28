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
    private readonly List<ShadowStamp> _stamps = new();
    private float _strength = 1f;

    public TerrainShadowMap(W3eTerrain terrain, ShaderMaterial material,
        IReadOnlyList<DoodadShadow> shadows, ShaderMaterial cliffMaterial, byte[] bakedShadow,
        float dayHour = MapStartHour)
    {
        _strength = SunShadowStrength(dayHour);
        _columns = Math.Max(1, (terrain.Width - 1) * 4);
        _rows = Math.Max(1, (terrain.Height - 1) * 4);
        _base = new byte[_columns * _rows];
        _treeAlpha = new byte[_base.Length];
        _result = new byte[_base.Length];

        int bakedBytes = ReadBakedShadow(bakedShadow);
        int missingTextures = AddStamps(shadows);

        Compose();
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
        Compose();
        _image.SetData(_columns, _rows, false, Image.Format.L8, _result);
        _texture.Update(_image);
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

        var textures = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        int missing = 0;
        foreach (DoodadShadow shadow in shadows)
        {
            if (string.IsNullOrWhiteSpace(shadow.TextureName))
            {
                continue;
            }
            string name = shadow.TextureName.Trim();
            if (!textures.TryGetValue(name, out Image image))
            {
                image = War3Assets.LoadImageOrNull(ShadowTexturePath(name));
                textures[name] = image;
            }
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
        }
        return missing;
    }

    private static string ShadowTexturePath(string name)
    {
        string path = name.Replace('/', '\\');
        if (!path.StartsWith("ReplaceableTextures", StringComparison.OrdinalIgnoreCase))
        {
            path = "ReplaceableTextures\\Shadows\\" + path;
        }
        return System.IO.Path.HasExtension(path) ? path : path + ".blp";
    }

    private Rect2I StampBounds(ShadowStamp stamp)
    {
        int left = Math.Max(0, stamp.Column);
        int right = Math.Min(_columns, stamp.Column + stamp.Width);
        int top = Math.Max(0, stamp.TopRow - stamp.Height + 1);
        int bottom = Math.Min(_rows, stamp.TopRow + 1);
        return new Rect2I(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    private void Compose()
    {
        Array.Clear(_treeAlpha, 0, _treeAlpha.Length);
        foreach (ShadowStamp stamp in _stamps)
        {
            int columnStart = Math.Max(0, stamp.Column);
            int columnEnd = Math.Min(_columns, stamp.Column + stamp.Width);
            int rowStart = Math.Max(0, stamp.TopRow - stamp.Height + 1);
            int rowEnd = Math.Min(_rows, stamp.TopRow + 1);
            for (int row = rowStart; row < rowEnd; row++)
            {
                int pixelRow = stamp.TopRow - row;
                if (pixelRow < 0 || pixelRow >= stamp.Height)
                {
                    continue;
                }
                int target = row * _columns + columnStart;
                int source = (pixelRow * stamp.Width + columnStart - stamp.Column) * 4 + 3;
                for (int column = columnStart; column < columnEnd; column++, source += 4, target++)
                {
                    byte alpha = stamp.Pixels[source];
                    if (alpha > _treeAlpha[target])
                    {
                        _treeAlpha[target] = alpha;
                    }
                }
            }
        }
        for (int i = 0; i < _result.Length; i++)
        {
            int trees = _strength <= 0f ? 0 : (int)MathF.Round(_treeAlpha[i] * _strength);
            if (trees > 255)
            {
                trees = 255;
            }
            _result[i] = (byte)(_base[i] > trees ? _base[i] : trees);
        }
    }
}