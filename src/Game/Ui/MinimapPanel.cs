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

    private TextureButton _view;
    private W3eTerrain _terrain;
    private Rect2 _contentUv = new(0f, 0f, 1f, 1f);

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
            StretchMode = TextureButton.StretchModeEnum.Scale,
            IgnoreTextureSize = false,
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
        Image image = LoadMinimapImage(document);
        if (image != null)
        {
            if (image.GetFormat() != Image.Format.Rgba8)
            {
                image.Convert(Image.Format.Rgba8);
            }
            _contentUv = ContentUv(image);
            _view.TextureNormal = ImageTexture.CreateFromImage(image);
            GD.Print($"[MINIMAP] 底图 {image.GetWidth()}x{image.GetHeight()} 有效区 {_contentUv}");
            return;
        }

        _contentUv = new Rect2(0f, 0f, 1f, 1f);
        _view.TextureNormal = _terrain != null ? BuildFromTerrain(_terrain) : BuildPlaceholder();
        GD.PushWarning("[MINIMAP] 包内没有 war3mapMap.png，使用地形色块");
    }

    public void RefreshTerrain()
    {
        if (_view == null || _terrain == null)
        {
            return;
        }
        _contentUv = new Rect2(0f, 0f, 1f, 1f);
        _view.TextureNormal = BuildFromTerrain(_terrain);
    }

    public void ClearMap()
    {
        if (_view == null)
        {
            return;
        }
        _terrain = null;
        _contentUv = new Rect2(0f, 0f, 1f, 1f);
        _view.TextureNormal = BuildPlaceholder();
    }

    private static Image LoadMinimapImage(MapDocument document)
    {
        foreach (string name in new[] { "war3mapMap.png", "war3mapPreview.png" })
        {
            byte[] data = document.Find(name);
            if (data == null)
            {
                continue;
            }
            var image = new Image();
            if (image.LoadPngFromBuffer(data) != Error.Ok)
            {
                continue;
            }
            if (image.GetWidth() > 0 && image.GetHeight() > 0)
            {
                return image;
            }
        }
        return null;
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

        float u = (local.X / size.X - _contentUv.Position.X) / Mathf.Max(0.0001f, _contentUv.Size.X);
        float v = (local.Y / size.Y - _contentUv.Position.Y) / Mathf.Max(0.0001f, _contentUv.Size.Y);
        u = Mathf.Clamp(u, 0f, 1f);
        v = Mathf.Clamp(v, 0f, 1f);

        var tile = new Vector2(
            u * (_terrain.Width - 1),
            (1f - v) * (_terrain.Height - 1));
        MapClicked?.Invoke(tile);
    }

    public static Texture2D BuildFromTerrain(W3eTerrain terrain)
    {
        if (War3TerrainConfig.Current == null)
        {
            War3TerrainConfig.SetCurrent(War3TerrainConfig.Load(terrain));
            TerrainTextureLoader.SetBlightTileset(terrain.Tileset);
        }
        int tilesX = Mathf.Max(1, terrain.Width - 1);
        int tilesY = Mathf.Max(1, terrain.Height - 1);
        var image = Image.CreateEmpty(MapTexSize, MapTexSize, false, Image.Format.Rgb8);
        image.Fill(Colors.Black);

        float scale = Mathf.Min(MapTexSize / (float)tilesX, MapTexSize / (float)tilesY);
        int drawW = Mathf.Max(1, (int)(tilesX * scale));
        int drawH = Mathf.Max(1, (int)(tilesY * scale));
        int offsetX = (MapTexSize - drawW) / 2;
        int offsetY = (MapTexSize - drawH) / 2;

        var palette = new Dictionary<string, Color>();
        Color TileColor(string tileId)
        {
            if (palette.TryGetValue(tileId, out Color cached))
            {
                return cached;
            }
            Color color = new(0.3f, 0.4f, 0.25f);
            string path = War3TerrainConfig.Current?.Ground(tileId)?.TexturePath;
            Image source = path != null ? War3Assets.LoadImageOrNull(path) : null;
            if (source != null)
            {
                Image small = (Image)source.Duplicate();
                small.Resize(1, 1, Image.Interpolation.Bilinear);
                color = small.GetPixel(0, 0);
            }
            palette[tileId] = color;
            return color;
        }

        var water = new Color(0.12f, 0.28f, 0.45f);
        var counts = new Dictionary<string, int>();

        for (int py = 0; py < drawH; py++)
        {
            int ty = (drawH - 1 - py) * tilesY / drawH;
            if (ty >= tilesY)
            {
                ty = tilesY - 1;
            }
            for (int px = 0; px < drawW; px++)
            {
                int tx = px * tilesX / drawW;
                W3eTerrain.Corner c00 = terrain.Corners[ty * terrain.Width + tx];
                W3eTerrain.Corner c10 = terrain.Corners[ty * terrain.Width + tx + 1];
                W3eTerrain.Corner c01 = terrain.Corners[(ty + 1) * terrain.Width + tx];
                W3eTerrain.Corner c11 = terrain.Corners[(ty + 1) * terrain.Width + tx + 1];

                int wet = (c00.HasWater ? 1 : 0) + (c10.HasWater ? 1 : 0) + (c01.HasWater ? 1 : 0) + (c11.HasWater ? 1 : 0);
                Color color;
                if (wet >= 3)
                {
                    color = water;
                }
                else
                {
                    counts.Clear();
                    Count(counts, terrain, c00.GroundTexture);
                    Count(counts, terrain, c10.GroundTexture);
                    Count(counts, terrain, c01.GroundTexture);
                    Count(counts, terrain, c11.GroundTexture);

                    string best = null;
                    int bestCount = 0;
                    foreach (KeyValuePair<string, int> pair in counts)
                    {
                        if (pair.Value > bestCount)
                        {
                            bestCount = pair.Value;
                            best = pair.Key;
                        }
                    }
                    color = best != null ? TileColor(best) : water;
                }

                image.SetPixel(offsetX + px, offsetY + py, color);
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private static void Count(Dictionary<string, int> counts, W3eTerrain terrain, int groundTexture)
    {
        if (groundTexture < 0 || groundTexture >= terrain.GroundTextures.Count)
        {
            return;
        }
        string id = terrain.GroundTextures[groundTexture];
        counts[id] = counts.GetValueOrDefault(id) + 1;
    }

    private static Rect2 ContentUv(Image image)
    {
        int width = image.GetWidth();
        int height = image.GetHeight();
        byte[] pixels = image.GetData();
        int channels = image.GetFormat() == Image.Format.Rgba8 ? 4 : 3;
        int top = 0, bottom = height - 1, left = 0, right = width - 1;

        while (top < height && RowIsBlank(pixels, width, channels, top)) top++;
        while (bottom > top && RowIsBlank(pixels, width, channels, bottom)) bottom--;
        while (left < width && ColumnIsBlank(pixels, width, height, channels, left)) left++;
        while (right > left && ColumnIsBlank(pixels, width, height, channels, right)) right--;
        if (right <= left || bottom <= top)
        {
            return new Rect2(0f, 0f, 1f, 1f);
        }
        return new Rect2(
            left / (float)width,
            top / (float)height,
            (right - left + 1) / (float)width,
            (bottom - top + 1) / (float)height);
    }

    private static bool RowIsBlank(byte[] pixels, int width, int channels, int row)
    {
        int start = row * width * channels;
        for (int x = 0; x < width; x++)
        {
            int index = start + x * channels;
            if (pixels[index] > 8 || pixels[index + 1] > 8 || pixels[index + 2] > 8)
            {
                return false;
            }
        }
        return true;
    }

    private static bool ColumnIsBlank(byte[] pixels, int width, int height, int channels, int column)
    {
        for (int y = 0; y < height; y++)
        {
            int index = (y * width + column) * channels;
            if (pixels[index] > 8 || pixels[index + 1] > 8 || pixels[index + 2] > 8)
            {
                return false;
            }
        }
        return true;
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
