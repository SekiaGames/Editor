using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.World;

namespace WorldEdit.Edit;

public sealed class TerrainBrush
{
    private static readonly (int Variation, int Weight)[] VariationWeights =
    {
        (0, 85), (16, 85), (0, 85), (1, 10), (2, 4), (3, 1),
        (4, 85), (5, 10), (6, 4), (7, 1),
        (8, 85), (9, 10), (10, 4), (11, 1),
        (12, 85), (13, 10), (14, 4), (15, 1),
    };

    private readonly W3eTerrain _terrain;
    private readonly TerrainBrushSettings _settings;
    private readonly Action<Rect2I> _refresh;
    private readonly Action<Rect2I> _tilesChanged;
    private readonly Dictionary<int, W3eTerrain.Corner> _before = new();
    private readonly float _waterOffset;
    private readonly int _groundTexture;
    private readonly int _cliffTexture;

    private int _centerX;
    private int _centerY;
    private bool _dirty;
    private int _dirtyMinX;
    private int _dirtyMinY;
    private int _dirtyMaxX;
    private int _dirtyMaxY;

    public TerrainBrush(W3eTerrain terrain, TerrainBrushSettings settings, Vector2I tile, Action<Rect2I> refresh,
        Action<Rect2I> tilesChanged = null)
    {
        _terrain = terrain;
        _settings = settings;
        _refresh = refresh;
        _tilesChanged = tilesChanged;
        _waterOffset = MapWorldBuilder.WaterDisplayOffset(terrain.Tileset);
        _groundTexture = terrain.GroundTextures.IndexOf(settings.GroundTileId);
        _cliffTexture = settings.CliffIndex;
        _centerX = Mathf.Clamp(tile.X, 0, terrain.Width - 1);
        _centerY = Mathf.Clamp(tile.Y, 0, terrain.Height - 1);
    }

    public string Name
    {
        get
        {
            if (_settings.ApplyCliff)
            {
                return $"悬崖：{CliffModeName(_settings.CliffMode)}";
            }
            if (_settings.ApplyHeight)
            {
                return $"地形：{HeightModeName(_settings.HeightMode)}";
            }
            if (_settings.ApplyBlight)
            {
                return "地形：疫病";
            }
            return "地形：纹理";
        }
    }

    public bool HasChanges => _before.Count > 0;

    public void Begin()
    {
        Apply();
    }

    public void Drag(Vector2I tile)
    {
        int x = Mathf.Clamp(tile.X, 0, _terrain.Width - 1);
        int y = Mathf.Clamp(tile.Y, 0, _terrain.Height - 1);
        if (x == _centerX && y == _centerY)
        {
            return;
        }
        _centerX = x;
        _centerY = y;
        Apply();
    }

    public TerrainEditAction Finish()
    {
        if (_before.Count == 0)
        {
            return null;
        }
        return new TerrainEditAction(_terrain, _before, Name, _refresh);
    }

    private void Apply()
    {
        _dirty = false;
        _dirtyMinX = int.MaxValue;
        _dirtyMinY = int.MaxValue;
        _dirtyMaxX = int.MinValue;
        _dirtyMaxY = int.MinValue;

        if (_settings.ApplyTexture || _settings.ApplyBlight)
        {
            ApplyTexture();
        }
        if (_settings.ApplyHeight)
        {
            ApplyHeight();
        }
        if (_settings.ApplyCliff)
        {
            ApplyCliff();
        }

        if (_dirty)
        {
            var area = new Rect2I(
                _dirtyMinX - 1,
                _dirtyMinY - 1,
                _dirtyMaxX - _dirtyMinX + 2,
                _dirtyMaxY - _dirtyMinY + 2);
            _refresh?.Invoke(area);
            _tilesChanged?.Invoke(area);
        }
    }

    private bool InBrush(int x, int y)
    {
        return _settings.Contains(x - _centerX, y - _centerY);
    }

    private bool InBounds(int x, int y)
    {
        return x >= 0 && y >= 0 && x < _terrain.Width && y < _terrain.Height;
    }

    private void ApplyTexture()
    {
        int radius = Mathf.CeilToInt(_settings.RadiusCells);
        for (int y = _centerY - radius; y <= _centerY + radius; y++)
        {
            for (int x = _centerX - radius; x <= _centerX + radius; x++)
            {
                if (!InBounds(x, y) || !InBrush(x, y))
                {
                    continue;
                }

                W3eTerrain.Corner corner = _terrain.Corners[y * _terrain.Width + x];
                if (_settings.ApplyBlight)
                {
                    if (CliffNear(x, y))
                    {
                        continue;
                    }
                    SetCorner(x, y, corner with { TextureFlags = (byte)(corner.TextureFlags | 0x20) });
                }
                else if (_groundTexture >= 0 && _groundTexture <= 0x0F)
                {
                    byte flags = (byte)(corner.TextureFlags & ~0x20);
                    flags = (byte)((flags & 0xF0) | (_groundTexture & 0x0F));
                    byte variation = (byte)((corner.Variation & 0xE0) | (RandomVariation() & 0x1F));
                    SetCorner(x, y, corner with { TextureFlags = flags, Variation = variation });
                }
            }
        }
    }

    private void ApplyHeight()
    {
        int radius = Mathf.CeilToInt(_settings.RadiusCells);
        var heights = new Dictionary<int, float>();
        for (int y = _centerY - radius; y <= _centerY + radius; y++)
        {
            for (int x = _centerX - radius; x <= _centerX + radius; x++)
            {
                if (InBounds(x, y))
                {
                    heights[y * _terrain.Width + x] = _terrain.Corners[y * _terrain.Width + x].HeightWorld;
                }
            }
        }

        float centerHeight = _terrain.Corners[_centerY * _terrain.Width + _centerX].HeightWorld;
        float radiusCells = Mathf.Max(0.001f, _settings.RadiusCells);
        for (int y = _centerY - radius; y <= _centerY + radius; y++)
        {
            for (int x = _centerX - radius; x <= _centerX + radius; x++)
            {
                if (!InBounds(x, y) || !InBrush(x, y))
                {
                    continue;
                }

                W3eTerrain.Corner corner = _terrain.Corners[y * _terrain.Width + x];
                float height = corner.HeightWorld;
                float dx = x - _centerX;
                float dy = y - _centerY;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float falloff = Mathf.Max(0f, 1f - distance / radiusCells);
                switch (_settings.HeightMode)
                {
                    case TerrainHeightMode.Raise:
                        height += 0.1f * falloff;
                        break;
                    case TerrainHeightMode.Lower:
                        height -= 0.1f * falloff;
                        break;
                    case TerrainHeightMode.Plateau:
                        height = centerHeight;
                        break;
                    case TerrainHeightMode.Ripple:
                        height += Mathf.Sin(distance / radiusCells * Mathf.Pi * 2f) * 0.12f * falloff;
                        break;
                    case TerrainHeightMode.Smooth:
                        float sum = 0f;
                        int count = 0;
                        for (int ny = y - 1; ny <= y + 1; ny++)
                        {
                            for (int nx = x - 1; nx <= x + 1; nx++)
                            {
                                if ((nx == x && ny == y) || !InBounds(nx, ny))
                                {
                                    continue;
                                }
                                int index = ny * _terrain.Width + nx;
                                sum += heights.TryGetValue(index, out float neighborHeight)
                                    ? neighborHeight
                                    : _terrain.Corners[index].HeightWorld;
                                count++;
                            }
                        }
                        if (count > 0)
                        {
                            height = 0.8f * height + 0.2f * (sum / count);
                        }
                        break;
                }

                height = Mathf.Clamp(height, -16f, 15.98f);
                SetCorner(x, y, corner with { Height = EncodeHeight(height) });
            }
        }
    }

    private void ApplyCliff()
    {
        int layer = _terrain.Corners[_centerY * _terrain.Width + _centerX].LayerHeight;
        switch (_settings.CliffMode)
        {
            case TerrainCliffMode.LowerTwo:
                layer -= 2;
                break;
            case TerrainCliffMode.LowerOne:
                layer -= 1;
                break;
            case TerrainCliffMode.RaiseOne:
                layer += 1;
                break;
            case TerrainCliffMode.RaiseTwo:
                layer += 2;
                break;
            case TerrainCliffMode.ShallowWater:
                if (!_terrain.Corners[_centerY * _terrain.Width + _centerX].HasWater)
                {
                    layer -= 1;
                }
                else if (WaterDisplay(_centerX, _centerY) > GroundDisplay(_centerX, _centerY) + 1f)
                {
                    layer += 1;
                }
                break;
            case TerrainCliffMode.DeepWater:
                if (!_terrain.Corners[_centerY * _terrain.Width + _centerX].HasWater)
                {
                    layer -= 2;
                }
                else if (WaterDisplay(_centerX, _centerY) < GroundDisplay(_centerX, _centerY) + 1f)
                {
                    layer -= 1;
                }
                break;
        }
        layer = Mathf.Clamp(layer, 0, 15);

        int radius = Mathf.CeilToInt(_settings.RadiusCells);
        for (int y = _centerY - radius; y <= _centerY + radius; y++)
        {
            for (int x = _centerX - radius; x <= _centerX + radius; x++)
            {
                if (!InBounds(x, y) || !InBrush(x, y))
                {
                    continue;
                }

                W3eTerrain.Corner corner = _terrain.Corners[y * _terrain.Width + x];
                byte flags = (byte)(corner.TextureFlags & ~0x10);
                byte misc = (byte)((corner.Misc & 0xF0) | (layer & 0x0F));
                ushort waterAndEdge = corner.WaterAndEdge;

                switch (_settings.CliffMode)
                {
                    case TerrainCliffMode.ShallowWater:
                        flags = (byte)(flags | 0x40);
                        waterAndEdge = EncodeWaterAndEdge(layer - 1f, corner.WaterAndEdge);
                        break;
                    case TerrainCliffMode.DeepWater:
                        flags = (byte)(flags | 0x40);
                        waterAndEdge = EncodeWaterAndEdge(layer, corner.WaterAndEdge);
                        break;
                    default:
                        if (corner.HasWater && _settings.EnforceWaterHeightLimit
                            && (corner.WaterWorld + _waterOffset) < (corner.HeightWorld + layer - 2f))
                        {
                            flags = (byte)(flags & ~0x40);
                        }
                        break;
                }

                SetCorner(x, y, corner with
                {
                    TextureFlags = flags,
                    WaterAndEdge = waterAndEdge,
                    Misc = misc,
                });
            }
        }

        RelaxLayerHeights(radius);

        if (_settings.CliffMode != TerrainCliffMode.Ramp && _cliffTexture >= 0 && _cliffTexture < _terrain.CliffTextures.Count && _cliffTexture <= 0x0F)
        {
            for (int y = _centerY - radius; y <= _centerY + radius; y++)
            {
                for (int x = _centerX - radius; x <= _centerX + radius; x++)
                {
                    if (!InBounds(x, y) || !InBrush(x, y))
                    {
                        continue;
                    }
                    W3eTerrain.Corner corner = _terrain.Corners[y * _terrain.Width + x];
                    byte misc = (byte)((corner.Misc & 0x0F) | ((_cliffTexture & 0x0F) << 4));
                    SetCorner(x, y, corner with { Misc = misc });
                }
            }
        }
    }

    private void RelaxLayerHeights(int radius)
    {
        var queue = new Queue<int>();
        for (int y = _centerY - radius; y <= _centerY + radius; y++)
        {
            for (int x = _centerX - radius; x <= _centerX + radius; x++)
            {
                if (InBounds(x, y) && InBrush(x, y))
                {
                    queue.Enqueue(y * _terrain.Width + x);
                }
            }
        }

        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            int x = index % _terrain.Width;
            int y = index / _terrain.Width;
            int layer = _terrain.Corners[index].LayerHeight;
            for (int ny = y - 1; ny <= y + 1; ny++)
            {
                for (int nx = x - 1; nx <= x + 1; nx++)
                {
                    if ((nx == x && ny == y) || !InBounds(nx, ny))
                    {
                        continue;
                    }
                    int neighborIndex = ny * _terrain.Width + nx;
                    W3eTerrain.Corner neighbor = _terrain.Corners[neighborIndex];
                    int difference = layer - neighbor.LayerHeight;
                    if (Mathf.Abs(difference) <= 2)
                    {
                        continue;
                    }
                    int adjusted = Mathf.Clamp(layer - Math.Clamp(difference, -2, 2), 0, 15);
                    byte misc = (byte)((neighbor.Misc & 0xF0) | (adjusted & 0x0F));
                    SetCorner(nx, ny, neighbor with
                    {
                        Misc = misc,
                        TextureFlags = (byte)(neighbor.TextureFlags & ~0x10),
                    });
                    queue.Enqueue(neighborIndex);
                }
            }
        }
    }

    private void SetCorner(int x, int y, W3eTerrain.Corner corner)
    {
        int index = y * _terrain.Width + x;
        W3eTerrain.Corner current = _terrain.Corners[index];
        if (current.Equals(corner))
        {
            return;
        }
        if (!_before.ContainsKey(index))
        {
            _before[index] = current;
        }
        _terrain.Corners[index] = corner;

        _dirty = true;
        _dirtyMinX = Mathf.Min(_dirtyMinX, x);
        _dirtyMinY = Mathf.Min(_dirtyMinY, y);
        _dirtyMaxX = Mathf.Max(_dirtyMaxX, x);
        _dirtyMaxY = Mathf.Max(_dirtyMaxY, y);
    }

    private float GroundDisplay(int x, int y)
    {
        W3eTerrain.Corner corner = _terrain.Corners[y * _terrain.Width + x];
        return corner.HeightWorld + corner.LayerHeight - 2f;
    }

    private float WaterDisplay(int x, int y)
    {
        W3eTerrain.Corner corner = _terrain.Corners[y * _terrain.Width + x];
        return corner.WaterWorld + _waterOffset;
    }

    private bool CliffNear(int x, int y)
    {
        for (int dy = -1; dy <= 0; dy++)
        {
            for (int dx = -1; dx <= 0; dx++)
            {
                int tileX = x + dx;
                int tileY = y + dy;
                if (tileX >= 0 && tileY >= 0 && tileX < _terrain.Width - 1 && tileY < _terrain.Height - 1 && IsCliffTile(tileX, tileY))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool IsCliffTile(int x, int y)
    {
        int width = _terrain.Width;
        int layer = _terrain.Corners[y * width + x].LayerHeight;
        return layer != _terrain.Corners[y * width + x + 1].LayerHeight
            || layer != _terrain.Corners[(y + 1) * width + x].LayerHeight
            || layer != _terrain.Corners[(y + 1) * width + x + 1].LayerHeight;
    }

    private static ushort EncodeHeight(float height)
    {
        return (ushort)Mathf.Clamp(Mathf.RoundToInt(height * 512f + 8192f), 0, 16383);
    }

    private ushort EncodeWaterAndEdge(float displayHeight, ushort original)
    {
        int raw = Mathf.Clamp(Mathf.RoundToInt((displayHeight - _waterOffset) * 512f + 8192f), 0, 0x3FFF);
        return (ushort)(raw | (original & 0x4000));
    }

    private static int RandomVariation()
    {
        int roll = Random.Shared.Next(570);
        foreach ((int variation, int weight) in VariationWeights)
        {
            roll -= weight;
            if (roll < 0)
            {
                return variation;
            }
        }
        return 0;
    }

    private static string HeightModeName(TerrainHeightMode mode)
    {
        return mode switch
        {
            TerrainHeightMode.Lower => "降低",
            TerrainHeightMode.Ripple => "波纹",
            TerrainHeightMode.Plateau => "平台",
            TerrainHeightMode.Smooth => "平滑",
            _ => "抬高",
        };
    }

    private static string CliffModeName(TerrainCliffMode mode)
    {
        return mode switch
        {
            TerrainCliffMode.LowerTwo => "下降两级",
            TerrainCliffMode.LowerOne => "下降一级",
            TerrainCliffMode.RaiseOne => "上升一级",
            TerrainCliffMode.RaiseTwo => "上升两级",
            TerrainCliffMode.DeepWater => "深水",
            TerrainCliffMode.ShallowWater => "浅水",
            TerrainCliffMode.Ramp => "坡道",
            _ => "压平",
        };
    }
}