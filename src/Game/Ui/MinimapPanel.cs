using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Core.Map;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.World;

namespace WorldEdit;

public partial class MinimapPanel : PanelContainer
{
    private const int MapTexSize = 256;

    private static readonly Color GroundFallback = new(0.3f, 0.4f, 0.25f);
    private static readonly (int X, int Y)[] TileCorners = { (-1, -1), (-1, 0), (0, -1), (0, 0) };

    private TextureButton _view;
    private W3eTerrain _terrain;
    private Vector2I _mapImageSize = new(MapTexSize, MapTexSize);

    public event Action<Vector2> MapClicked;

    public MinimapPanel()
    {
        CustomMinimumSize = new Vector2(MapTexSize, MapTexSize);
        SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        MouseFilter = Control.MouseFilterEnum.Stop;

        var sb = new StyleBoxFlat
        {
            BgColor = Colors.Black,
            BorderColor = Color.FromHtml("d2d2d2"),
        };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll(0);
        sb.ContentMarginLeft = 1;
        sb.ContentMarginRight = 1;
        sb.ContentMarginTop = 1;
        sb.ContentMarginBottom = 1;
        AddThemeStyleboxOverride("panel", sb);
    }

    public override void _Ready()
    {
        _view = new TextureButton
        {
            TextureNormal = BuildPlaceholder(),
            StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
            IgnoreTextureSize = true,
            TooltipText = "小地图（点击移动相机）",
            CustomMinimumSize = new Vector2(MapTexSize, MapTexSize),
        };
        _view.Pressed += OnPressed;
        AddChild(_view);
    }

    public void LoadMap(MapDocument document)
    {
        if (_view == null || document == null)
        {
            return;
        }

        _terrain = document.Terrain;
        RefreshTerrain();
        if (_terrain != null)
        {
            GD.Print($"[MINIMAP] 地形小地图 {_terrain.Width}x{_terrain.Height} 格点");
        }
    }

    public void RefreshTerrain()
    {
        if (_view == null || _terrain == null)
        {
            return;
        }
        _mapImageSize = new Vector2I(Math.Max(1, _terrain.Width), Math.Max(1, _terrain.Height));
        _view.TextureNormal = BuildFromTerrain(_terrain);
    }

    public void ClearMap()
    {
        if (_view == null)
        {
            return;
        }
        _terrain = null;
        _mapImageSize = new Vector2I(MapTexSize, MapTexSize);
        _view.TextureNormal = BuildPlaceholder();
    }

    private void OnPressed()
    {
        ClickAt(_view.GetLocalMousePosition());
    }

    private void ClickAt(Vector2 local)
    {
        if (_terrain == null || _view == null)
        {
            return;
        }

        Vector2 size = _view.Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        float scale = Mathf.Min(size.X / _mapImageSize.X, size.Y / _mapImageSize.Y);
        var content = new Vector2(_mapImageSize.X * scale, _mapImageSize.Y * scale);
        Vector2 origin = (size - content) * 0.5f;

        float u = Mathf.Clamp((local.X - origin.X) / content.X, 0f, 1f);
        float v = Mathf.Clamp((local.Y - origin.Y) / content.Y, 0f, 1f);

        var tile = new Vector2(
            u * (_terrain.Width - 1),
            (1f - v) * (_terrain.Height - 1));
        MapClicked?.Invoke(tile);
    }

    public static Texture2D BuildFromTerrain(W3eTerrain terrain)
    {
        return ImageTexture.CreateFromImage(BuildTerrainImage(terrain));
    }

    public static Image BuildTerrainImage(W3eTerrain terrain)
    {
        if (War3TerrainConfig.Current == null)
        {
            War3TerrainConfig.SetCurrent(War3TerrainConfig.Load(terrain));
            TerrainTextureLoader.SetBlightTileset(terrain.Tileset);
        }

        War3TerrainConfig config = War3TerrainConfig.Current;
        int columns = Math.Max(1, terrain.Width);
        int rows = Math.Max(1, terrain.Height);
        int tilesX = Math.Max(1, terrain.Width - 1);
        int tilesY = Math.Max(1, terrain.Height - 1);

        var cliff = new bool[tilesX * tilesY];
        for (int y = 0; y < tilesY; y++)
        {
            for (int x = 0; x < tilesX; x++)
            {
                int layer = Corner(terrain, x, y).LayerHeight;
                cliff[y * tilesX + x] = layer != Corner(terrain, x + 1, y).LayerHeight
                    || layer != Corner(terrain, x, y + 1).LayerHeight
                    || layer != Corner(terrain, x + 1, y + 1).LayerHeight;
            }
        }

        var palette = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        float waterOffset = MapWorldBuilder.WaterDisplayOffset(terrain.Tileset);
        var image = Image.CreateEmpty(columns, rows, false, Image.Format.Rgba8);

        for (int y = 0; y < rows; y++)
        {
            int py = rows - 1 - y;
            for (int x = 0; x < columns; x++)
            {
                W3eTerrain.Corner corner = Corner(terrain, x, y);
                Color color = IsCliffPixel(cliff, tilesX, tilesY, x, y)
                    ? CliffColor(config, terrain, corner.CliffTexture, palette)
                    : GroundColor(config, terrain, RealTileTexture(terrain, cliff, tilesX, tilesY, x, y), palette);

                float groundHeight = corner.HeightWorld + corner.LayerHeight - 2f;
                float waterHeight = corner.WaterWorld + waterOffset;
                if (corner.HasWater && waterHeight > groundHeight)
                {
                    if (waterHeight - groundHeight > 0.5f)
                    {
                        color = color * 0.5625f + new Color(0f, 0f, 80f / 255f, 112f / 255f);
                    }
                    else
                    {
                        color = color * 0.75f + new Color(0f, 0f, 48f / 255f, 64f / 255f);
                    }
                }
                image.SetPixel(x, py, color);
            }
        }

        return image;
    }

    public static byte[] BuildMapPreviewPng(W3eTerrain terrain)
    {
        const int canvasSize = 256;
        Image content = BuildTerrainImage(terrain);
        int tileWidth = Math.Max(1, terrain.Width - 1);
        int tileHeight = Math.Max(1, terrain.Height - 1);
        int span = Math.Max(tileWidth, tileHeight);
        int contentWidth = Math.Max(1, (int)MathF.Round(tileWidth * (float)canvasSize / span));
        int contentHeight = Math.Max(1, (int)MathF.Round(tileHeight * (float)canvasSize / span));
        content.Resize(contentWidth, contentHeight, Image.Interpolation.Bilinear);

        var canvas = Image.CreateEmpty(canvasSize, canvasSize, false, Image.Format.Rgba8);
        canvas.Fill(Colors.Black);
        canvas.BlitRect(content, new Rect2I(0, 0, contentWidth, contentHeight),
            new Vector2I((canvasSize - contentWidth) / 2, (canvasSize - contentHeight) / 2));
        return canvas.SavePngToBuffer();
    }

    private static W3eTerrain.Corner Corner(W3eTerrain terrain, int x, int y)
        => terrain.Corners[y * terrain.Width + x];

    private static bool CliffAt(bool[] cliff, int tilesX, int tilesY, int x, int y)
        => x >= 0 && y >= 0 && x < tilesX && y < tilesY && cliff[y * tilesX + x];

    private static bool IsCliffPixel(bool[] cliff, int tilesX, int tilesY, int x, int y)
        => CliffAt(cliff, tilesX, tilesY, x, y)
            || CliffAt(cliff, tilesX, tilesY, x - 1, y)
            || CliffAt(cliff, tilesX, tilesY, x, y - 1)
            || CliffAt(cliff, tilesX, tilesY, x - 1, y - 1);

    private static int RealTileTexture(W3eTerrain terrain, bool[] cliff, int tilesX, int tilesY, int x, int y)
    {
        foreach ((int dx, int dy) in TileCorners)
        {
            int nx = x + dx;
            int ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= terrain.Width || ny >= terrain.Height)
            {
                continue;
            }
            bool cliffCell = CliffAt(cliff, tilesX, tilesY, nx, ny);
            if (cliffCell && IsRampEntrance(terrain, nx, ny))
            {
                break;
            }
            W3eTerrain.Corner corner = Corner(terrain, nx, ny);
            if (corner.Ramp || cliffCell)
            {
                return CliffGroundTexture(War3TerrainConfig.Current, terrain, corner.CliffTexture,
                    Corner(terrain, x, y).GroundTexture);
            }
        }

        W3eTerrain.Corner baseCorner = Corner(terrain, x, y);
        return baseCorner.Blight ? -1 : baseCorner.GroundTexture;
    }

    private static bool IsRampEntrance(W3eTerrain terrain, int x, int y)
    {
        if (x >= terrain.Width - 1 || y >= terrain.Height - 1)
        {
            return false;
        }
        W3eTerrain.Corner bottomLeft = Corner(terrain, x, y);
        W3eTerrain.Corner bottomRight = Corner(terrain, x + 1, y);
        W3eTerrain.Corner topLeft = Corner(terrain, x, y + 1);
        W3eTerrain.Corner topRight = Corner(terrain, x + 1, y + 1);
        return bottomLeft.Ramp && topLeft.Ramp && bottomRight.Ramp && topRight.Ramp
            && !(bottomLeft.LayerHeight == topRight.LayerHeight
                && topLeft.LayerHeight == bottomRight.LayerHeight);
    }

    private static int CliffGroundTexture(War3TerrainConfig config, W3eTerrain terrain, int cliffIndex,
        int fallback)
    {
        if (config == null || terrain.CliffTextures.Count == 0)
        {
            return fallback;
        }
        int index = cliffIndex == 15 ? 1 : cliffIndex;
        index = Math.Clamp(index, 0, terrain.CliffTextures.Count - 1);
        string groundId = config.Cliff(terrain.CliffTextures[index])?.GroundTile;
        if (string.IsNullOrEmpty(groundId))
        {
            return fallback;
        }
        for (int i = 0; i < terrain.GroundTextures.Count; i++)
        {
            if (string.Equals(terrain.GroundTextures[i], groundId, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return fallback;
    }

    private static Color GroundColor(War3TerrainConfig config, W3eTerrain terrain, int groundIndex,
        Dictionary<string, Color> palette)
    {
        if (groundIndex < 0)
        {
            return TextureColor(palette, config?.BlightTexturePath);
        }
        if (groundIndex >= terrain.GroundTextures.Count)
        {
            return TextureColor(palette, null);
        }
        return TextureColor(palette, config?.Ground(terrain.GroundTextures[groundIndex])?.TexturePath);
    }

    private static Color CliffColor(War3TerrainConfig config, W3eTerrain terrain, int cliffIndex,
        Dictionary<string, Color> palette)
    {
        if (terrain.CliffTextures.Count == 0)
        {
            return TextureColor(palette, null);
        }
        int index = Math.Clamp(Math.Min(1, cliffIndex), 0, terrain.CliffTextures.Count - 1);
        return TextureColor(palette, config?.Cliff(terrain.CliffTextures[index])?.TexturePath);
    }

    private static Color TextureColor(Dictionary<string, Color> palette, string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return GroundFallback;
        }
        if (palette.TryGetValue(path, out Color cached))
        {
            return cached;
        }
        Color color = GroundFallback;
        Image source = War3Assets.LoadImageOrNull(path);
        if (source != null)
        {
            int size = Math.Max(1, Math.Min(source.GetHeight() / 4, source.GetWidth()));
            Image region = source.GetRegion(new Rect2I(0, 0, size, size));
            region.Resize(1, 1, Image.Interpolation.Bilinear);
            color = region.GetPixel(0, 0);
        }
        palette[path] = color;
        return color;
    }

    private static Texture2D BuildPlaceholder()
    {
        var image = Image.CreateEmpty(MapTexSize, MapTexSize, false, Image.Format.Rgb8);
        image.Fill(new Color(0.08f, 0.09f, 0.08f));
        var grid = new Color(0.16f, 0.17f, 0.16f);
        for (int i = 1; i < 8; i++)
        {
            int p = i * MapTexSize / 8;
            for (int k = 0; k < MapTexSize; k++)
            {
                image.SetPixel(p, k, grid);
                image.SetPixel(k, p, grid);
            }
        }
        return ImageTexture.CreateFromImage(image);
    }
}