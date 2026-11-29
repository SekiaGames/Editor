using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.Edit;

public static class TerrainHeightImport
{
    public const float HeightRange = 16f;

    public static bool MatchesSize(W3eTerrain terrain, Image image)
    {
        return terrain != null && image != null
            && image.GetWidth() == terrain.Width && image.GetHeight() == terrain.Height;
    }

    public static TerrainEditAction Apply(W3eTerrain terrain, Image image, Action<Rect2I> refresh)
    {
        if (!MatchesSize(terrain, image))
        {
            return null;
        }
        Image source = image;
        if (source.IsCompressed())
        {
            source = (Image)source.Duplicate();
            source.Decompress();
        }
        if (source.GetFormat() != Image.Format.Rgba8 && source.GetFormat() != Image.Format.Rgb8)
        {
            source = (Image)source.Duplicate();
            source.Convert(Image.Format.Rgba8);
        }

        var before = new Dictionary<int, W3eTerrain.Corner>(terrain.Width * terrain.Height);
        for (int y = 0; y < terrain.Height; y++)
        {
            for (int x = 0; x < terrain.Width; x++)
            {
                int index = y * terrain.Width + x;
                W3eTerrain.Corner corner = terrain.Corners[index];
                before[index] = corner;
                float red = source.GetPixel(x, y).R;
                float world = (red * 2f - 1f) * HeightRange;
                ushort raw = (ushort)Math.Clamp(MathF.Round(8192f + world * 512f), 0f, 65535f);
                terrain.SetCorner(x, y, corner with { Height = raw });
            }
        }
        return new TerrainEditAction(terrain, before, "导入高度图", refresh);
    }
}
