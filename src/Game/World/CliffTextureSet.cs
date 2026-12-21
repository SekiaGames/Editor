using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;

namespace WorldEdit.World;

public sealed class CliffTextureSet
{

    private static SlkTable _table;
    private readonly Dictionary<string, int> _layer = new(StringComparer.OrdinalIgnoreCase);

    private static SlkTable Table => _table ??= War3Tables.CliffTypes();

    public Texture2DArray Texture { get; private set; }
    public int Count => _layer.Count;

    public static CliffTextureSet Build(IReadOnlyList<string> cliffIds)
    {
        var set = new CliffTextureSet();
        var images = new Godot.Collections.Array<Image>();
        int width = 0;
        int height = 0;

        foreach (string id in cliffIds)
        {
            string relative = PathFor(id);
            if (relative == null)
            {
                GD.PushWarning($"[CLIFF] CliffTypes.slk 里找不到 {id}");
                continue;
            }
            Image image;
            try
            {
                image = War3Assets.LoadImage(relative);
            }
            catch (Exception e)
            {
                GD.PushWarning($"[CLIFF] 载入 {relative} 失败: {e.Message}");
                continue;
            }
            if (image == null)
            {
                GD.PushWarning($"[CLIFF] 找不到贴图 {relative}");
                continue;
            }

            if (images.Count == 0)
            {
                width = image.GetWidth();
                height = image.GetHeight();
            }
            if (image.GetWidth() != width || image.GetHeight() != height)
            {
                GD.PushWarning($"[CLIFF] 尺寸不一致，跳过 {id}: {image.GetWidth()}x{image.GetHeight()}");
                continue;
            }
            if (image.GetFormat() != Image.Format.Rgba8)
            {
                image.Convert(Image.Format.Rgba8);
            }
            image.GenerateMipmaps();
            set._layer[id] = images.Count;
            images.Add(image);
        }

        if (images.Count == 0)
        {
            return null;
        }

        set.Texture = new Texture2DArray();
        set.Texture.CreateFromImages(images);
        return set;
    }

    public static string PathFor(string cliffId)
        => War3TerrainConfig.Current?.Cliff(cliffId)?.TexturePath ?? SlkPathFor(cliffId);

    public static string GroundTileFor(string cliffId)
        => War3TerrainConfig.Current?.Cliff(cliffId)?.GroundTile ?? SlkGroundTileFor(cliffId);

    public static string UpperTileFor(string cliffId)
        => War3TerrainConfig.Current?.Cliff(cliffId)?.UpperTile ?? SlkUpperTileFor(cliffId);

    public static string CliffModelDirectoryFor(string cliffId)
        => War3TerrainConfig.Current?.Cliff(cliffId)?.CliffModelDirectory
            ?? DirectoryFor(cliffId, "cliffModelDir");

    public static string RampModelDirectoryFor(string cliffId)
        => War3TerrainConfig.Current?.Cliff(cliffId)?.RampModelDirectory
            ?? DirectoryFor(cliffId, "rampModelDir");

    private static string SlkPathFor(string cliffId)
    {
        int row = Table.FindRow("cliffID", cliffId);
        if (row < 0)
        {
            return null;
        }
        string dir = Table.Get(row, "texDir");
        string file = Table.Get(row, "texFile");
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file))
        {
            return null;
        }
        return dir.Replace('\\', '/').TrimEnd('/') + "/" + file + ".png";
    }

    private static string SlkGroundTileFor(string cliffId)
    {
        int row = Table.FindRow("cliffID", cliffId);
        return row < 0 ? null : Table.Get(row, "groundTile");
    }

    private static string SlkUpperTileFor(string cliffId)
    {
        int row = Table.FindRow("cliffID", cliffId);
        if (row < 0)
        {
            return null;
        }
        string ground = Table.Get(row, "groundTile");
        string upper = Table.Get(row, "upperTile");
        if (string.IsNullOrWhiteSpace(upper) || upper.StartsWith('_'))
        {
            return ground;
        }
        return upper;
    }

    static string DirectoryFor(string cliffId, string column)
    {
        int row = Table.FindRow("cliffID", cliffId);
        if (row < 0)
        {
            return null;
        }
        string value = Table.Get(row, column);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public int LayerOf(string cliffId)
    {
        return cliffId != null && _layer.TryGetValue(cliffId, out int layer) ? layer : 0;
    }
}
