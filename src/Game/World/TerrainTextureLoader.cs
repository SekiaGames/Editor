using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;

namespace WorldEdit.World;

public sealed class TerrainTextureLoader
{

    public const string BlightId = "@blight";

    private static char _tileset = 'A';

    public static void SetBlightTileset(char tileset) => _tileset = tileset;

    public static string BlightPath => War3TerrainConfig.Current?.BlightTexturePath
        ?? War3TerrainConfig.BlightPathFor(_tileset);

    private static SlkTable _slk;
    private readonly Dictionary<string, Image> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _paths = new(StringComparer.OrdinalIgnoreCase);

    private static SlkTable Table => _slk ??= War3Tables.Terrain();

    public static string PathFor(string tileId)
        => War3TerrainConfig.Current?.Ground(tileId)?.TexturePath ?? SlkPathFor(tileId);

    public static string NameFor(string tileId)
        => War3TerrainConfig.Current?.Ground(tileId)?.Name ?? SlkNameFor(tileId);

    private static string SlkPathFor(string tileId)
    {
        int row = Table.FindRow("tileID", tileId);
        if (row < 0) return null;
        string dir = Table.Get(row, "dir");
        string file = Table.Get(row, "file");
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file)) return null;
        return dir.Replace('\\', '/').TrimEnd('/') + "/" + file + ".png";
    }

    private static string SlkNameFor(string tileId)
    {
        int row = Table.FindRow("tileID", tileId);
        return row < 0 ? tileId : Table.Get(row, "comment") ?? tileId;
    }

    public Image Get(string tileId)
    {
        if (_images.TryGetValue(tileId, out Image cached))
        {
            return cached;
        }

        string relative = tileId == BlightId ? BlightPath : PathFor(tileId);
        if (relative == null || !War3Assets.Exists(relative))
        {
            GD.PushWarning($"[TEX] 找不到瓦片贴图: {tileId} -> {relative}");
            return null;
        }

        Image image = War3Assets.LoadImage(relative);
        _images[tileId] = image;
        _paths[tileId] = relative;
        return image;
    }

    public string PathOf(string tileId)
    {
        Get(tileId);
        return _paths.GetValueOrDefault(tileId);
    }
}
