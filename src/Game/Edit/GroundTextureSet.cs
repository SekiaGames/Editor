using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.World;

namespace WorldEdit.Edit;

public static class GroundTextureCatalog
{
    public const string BlightId = "@blight";

    private static SlkTable _table;
    private static List<(char Letter, string Name)> _tilesets;
    private static readonly Dictionary<char, List<string>> _byTileset = new();

    private static SlkTable Table => _table ??= War3Tables.Terrain();

    public static IReadOnlyList<(char Letter, string Name)> Tilesets()
    {
        if (_tilesets != null)
        {
            return _tilesets;
        }
        _tilesets = new List<(char Letter, string Name)>();
        foreach (int row in Table.DataRows)
        {
            string id = (Table.Get(row, "tileID") ?? "").Trim();
            if (id.Length < 4 || id == BlightId)
            {
                continue;
            }
            char letter = char.ToUpperInvariant(id[0]);
            if (_tilesets.Exists(entry => entry.Letter == letter))
            {
                continue;
            }
            _tilesets.Add((letter, TilesetName(letter)));
        }
        return _tilesets;
    }

    public static IReadOnlyList<string> Tiles(char letter)
    {
        char key = char.ToUpperInvariant(letter);
        if (_byTileset.TryGetValue(key, out List<string> cached))
        {
            return cached;
        }
        var ids = new List<string>();
        foreach (int row in Table.DataRows)
        {
            string id = (Table.Get(row, "tileID") ?? "").Trim();
            if (id.Length == 4 && char.ToUpperInvariant(id[0]) == key)
            {
                ids.Add(id);
            }
        }
        _byTileset[key] = ids;
        return ids;
    }

    public static string TilesetName(char letter)
    {
        char key = char.ToUpperInvariant(letter);
        if (!War3Texts.TryGet("UIWorldEditData", "TileSets." + key, out string raw) || string.IsNullOrWhiteSpace(raw))
        {
            return key.ToString();
        }
        int comma = raw.IndexOf(',');
        string name = (comma >= 0 ? raw[..comma] : raw).Trim();
        if (War3Texts.TryGet("UIWorldEditStrings", name, out string localized) && !string.IsNullOrWhiteSpace(localized))
        {
            return localized;
        }
        if (War3Texts.TryGet("UIWorldEditGameStrings", name, out localized) && !string.IsNullOrWhiteSpace(localized))
        {
            return localized;
        }
        if (War3Texts.TryGet("UIWorldEditGameStrings", "WorldEditStrings." + name, out localized)
            && !string.IsNullOrWhiteSpace(localized))
        {
            return localized;
        }
        return name.StartsWith("WESTRING", StringComparison.OrdinalIgnoreCase) ? key.ToString() : name;
    }

    public static string NameOf(string tileId)
    {
        if (tileId == BlightId)
        {
            return "腐地";
        }
        string name = TerrainTextureLoader.NameFor(tileId);
        return string.IsNullOrWhiteSpace(name) ? tileId : $"{name}（{tileId}）";
    }

    public static Texture2D Icon(string tileId)
    {
        if (tileId == BlightId)
        {
            return null;
        }
        Image image = new TerrainTextureLoader().Get(tileId);
        if (image == null)
        {
            return null;
        }
        int size = image.GetHeight() / 4;
        if (size > 0 && image.GetWidth() >= size)
        {
            image = image.GetRegion(new Rect2I(0, 0, size, size));
        }
        return ImageTexture.CreateFromImage(image);
    }
}

public sealed class GroundTextureSetEditAction : IMapEditAction
{
    private readonly W3eTerrain _terrain;
    private readonly string[] _beforeTextures;
    private readonly string[] _afterTextures;
    private readonly W3eTerrain.Corner[] _beforeCorners;
    private readonly W3eTerrain.Corner[] _afterCorners;
    private readonly Rect2I _area;
    private readonly Action<Rect2I> _refresh;

    public GroundTextureSetEditAction(W3eTerrain terrain, string[] beforeTextures,
        W3eTerrain.Corner[] beforeCorners, Action<Rect2I> refresh)
    {
        _terrain = terrain;
        _beforeTextures = beforeTextures;
        _beforeCorners = beforeCorners;
        _afterTextures = terrain.GroundTextures.ToArray();
        _afterCorners = (W3eTerrain.Corner[])terrain.Corners.Clone();
        _area = new Rect2I(0, 0, Math.Max(terrain.Width - 1, 1), Math.Max(terrain.Height - 1, 1));
        _refresh = refresh;
    }

    public string Name => "更换地形集";

    public void Undo()
    {
        Apply(_beforeTextures, _beforeCorners);
    }

    public void Redo()
    {
        Apply(_afterTextures, _afterCorners);
    }

    private void Apply(string[] textures, W3eTerrain.Corner[] corners)
    {
        _terrain.GroundTextures.Clear();
        _terrain.GroundTextures.AddRange(textures);
        for (int index = 0; index < corners.Length && index < _terrain.Corners.Length; index++)
        {
            _terrain.Corners[index] = corners[index];
        }
        _refresh?.Invoke(_area);
    }
}

public static class GroundTextureSet
{
    public static GroundTextureSetEditAction Apply(W3eTerrain terrain, IReadOnlyList<string> textures,
        IReadOnlyList<int> oldToNew, Action<Rect2I> refresh)
    {
        if (terrain == null || textures == null || textures.Count == 0 || oldToNew == null)
        {
            return null;
        }
        string[] beforeTextures = terrain.GroundTextures.ToArray();
        var beforeCorners = (W3eTerrain.Corner[])terrain.Corners.Clone();

        for (int y = 0; y < terrain.Height; y++)
        {
            for (int x = 0; x < terrain.Width; x++)
            {
                int index = y * terrain.Width + x;
                W3eTerrain.Corner corner = terrain.Corners[index];
                int old = corner.GroundTexture;
                int mapped = old >= 0 && old < oldToNew.Count ? oldToNew[old] : 0;
                mapped = Math.Clamp(mapped, 0, 15);
                terrain.SetCorner(x, y, corner with
                {
                    TextureFlags = (byte)((corner.TextureFlags & 0xF0) | (mapped & 0x0F)),
                });
            }
        }

        terrain.GroundTextures.Clear();
        foreach (string tile in textures)
        {
            if (terrain.GroundTextures.Count >= 16)
            {
                break;
            }
            terrain.GroundTextures.Add(tile);
        }

        return new GroundTextureSetEditAction(terrain, beforeTextures, beforeCorners, refresh);
    }
}
