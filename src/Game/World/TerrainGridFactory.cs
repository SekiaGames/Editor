using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;

namespace WorldEdit.World;

public sealed partial class MapWorldBuilder
{
    private TerrainTextureSet _groundLayers;
    private List<string> _groundOrder = new List<string>();
    private W3eTerrain _terrain;
    private MeshInstance3D[] _terrainChunks;
    private int _chunkColumns;
    private int _chunkRows;

    public ShaderMaterial TerrainMaterial { get; private set; }

    public ScoutedBlight Blight { get; private set; }

    private FogSettings _fog = FogSettings.None;

    private void BuildTerrain(W3eTerrain terrain, FogSettings fog)
    {
        _terrain = terrain;
        _fog = fog;
        BuildGroundLayers();
        Blight = new ScoutedBlight(terrain);

        _chunkColumns = Math.Max(1, (terrain.Width - 1 + ChunkTiles - 1) / ChunkTiles);
        _chunkRows = Math.Max(1, (terrain.Height - 1 + ChunkTiles - 1) / ChunkTiles);
        _terrainChunks = new MeshInstance3D[_chunkColumns * _chunkRows];
        int num = 0;
        for (int row = 0; row < _chunkRows; row++)
        {
            for (int column = 0; column < _chunkColumns; column++)
            {
                num += BuildTerrainChunk(column, row);
            }
        }
        GD.Print($"[MAP] 地形 {_chunkColumns}x{_chunkRows} 块，地面格抠掉 {num}（悬崖+斜坡过渡），"
            + $"腐地角点 {Blight.BlightedCells}");
    }

    public void RefreshGroundTextures()
    {
        if (_terrain == null)
        {
            return;
        }
        BuildGroundLayers();
        Blight = new ScoutedBlight(_terrain);
        RebuildAll();
    }

    private void BuildGroundLayers()
    {
        W3eTerrain terrain = _terrain;
        War3TerrainConfig.SetCurrent(War3TerrainConfig.Load(terrain));
        TerrainTextureLoader.SetBlightTileset(terrain.Tileset);
        List<string> list = new List<string>();
        {
            HashSet<string> hashSet = new HashSet<string>();
            W3eTerrain.Corner[] corners = terrain.Corners;
            foreach (W3eTerrain.Corner corner in corners)
            {
                int groundTexture = corner.GroundTexture;
                if (groundTexture >= 0 && groundTexture < terrain.GroundTextures.Count)
                {
                    hashSet.Add(terrain.GroundTextures[groundTexture]);
                }
            }
            foreach (string groundTexture2 in terrain.GroundTextures)
            {
                if (hashSet.Contains(groundTexture2))
                {
                    list.Add(groundTexture2);
                }
            }
        }
        foreach (string cliffTexture in terrain.CliffTextures)
        {
            AddGroundTile(CliffTextureSet.GroundTileFor(cliffTexture));
            AddGroundTile(CliffTextureSet.UpperTileFor(cliffTexture));
        }
        AddGroundTile(TerrainTextureLoader.BlightId);
        void AddGroundTile(string id)
        {
            if (!string.IsNullOrEmpty(id) && !list.Contains(id))
            {
                list.Add(id);
            }
        }
        TerrainTextureLoader tiles = new TerrainTextureLoader();
        List<string> list2 = new List<string>();
        TerrainTextureSet terrainTextureSet = TerrainTextureSet.Build(tiles, list, list2);
        GD.Print($"[MAP] 地表贴图 {list2.Count}/{list.Count}: {string.Join(",", list2)}");
        ShaderMaterial shaderMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shaders/terrain_map.gdshader")
        };
        _fog.Apply(shaderMaterial);
        if (terrainTextureSet?.Texture != null)
        {
            shaderMaterial.SetShaderParameter("ground_texture", terrainTextureSet.Texture);
        }
        TerrainMaterial = shaderMaterial;
        _groundLayers = terrainTextureSet;
        _groundOrder = list2;
    }

    private int BuildTerrainChunk(int chunkColumn, int chunkRow)
    {
        int width = _terrain.Width;
        int startX = chunkColumn * ChunkTiles;
        int startY = chunkRow * ChunkTiles;
        int endX = Math.Min(startX + ChunkTiles, width - 1);
        int endY = Math.Min(startY + ChunkTiles, _terrain.Height - 1);

        SurfaceTool surfaceTool = new SurfaceTool();
        surfaceTool.Begin(Mesh.PrimitiveType.Triangles);
        surfaceTool.SetCustomFormat(0, SurfaceTool.CustomFormat.RgbaFloat);
        int num = 0;
        for (int j = startY; j < endY; j++)
        {
            for (int k = startX; k < endX; k++)
            {
                if (IsGroundCellHidden(k, j))
                {
                    num++;
                    continue;
                }
                W3eTerrain.Corner c2 = _terrain.Corners[j * width + k];
                Vector4 layers = TileLayers(TileTextureAt(k, j), TileTextureAt(k + 1, j), TileTextureAt(k, j + 1), TileTextureAt(k + 1, j + 1), c2);
                float x = (float)k * 128f;
                float x2 = (float)(k + 1) * 128f;
                float z = (float)j * 128f;
                float z2 = (float)(j + 1) * 128f;
                Vector3 position = new Vector3(x, CornerWorld(_terrain, k, j), z);
                Vector3 position2 = new Vector3(x2, CornerWorld(_terrain, k + 1, j), z);
                Vector3 position3 = new Vector3(x, CornerWorld(_terrain, k, j + 1), z2);
                Vector3 position4 = new Vector3(x2, CornerWorld(_terrain, k + 1, j + 1), z2);
                Vector3 normal = CornerNormal(_terrain, k, j);
                Vector3 normal2 = CornerNormal(_terrain, k + 1, j);
                Vector3 normal3 = CornerNormal(_terrain, k, j + 1);
                Vector3 normal4 = CornerNormal(_terrain, k + 1, j + 1);
                Vector2 uv = new Vector2(0f, 1f);
                Vector2 uv2 = new Vector2(1f, 1f);
                Vector2 uv3 = new Vector2(1f, 0f);
                Vector2 uv4 = new Vector2(0f, 0f);
                AddVertex(surfaceTool, position4, uv3, layers, normal4);
                AddVertex(surfaceTool, position2, uv2, layers, normal2);
                AddVertex(surfaceTool, position3, uv4, layers, normal3);
                AddVertex(surfaceTool, position3, uv4, layers, normal3);
                AddVertex(surfaceTool, position2, uv2, layers, normal2);
                AddVertex(surfaceTool, position, uv, layers, normal);
            }
        }

        int chunkIndex = chunkRow * _chunkColumns + chunkColumn;
        MeshInstance3D chunk = _terrainChunks[chunkIndex];
        if (chunk == null)
        {
            chunk = new MeshInstance3D
            {
                Name = $"MapTerrain_{chunkColumn}_{chunkRow}",
                MaterialOverride = TerrainMaterial
            };
            Root.AddChild(chunk, forceReadableName: false, Node.InternalMode.Disabled);
            _terrainChunks[chunkIndex] = chunk;
        }
        chunk.Mesh = surfaceTool.Commit(null, 0uL);
        return num;
    }

    private bool IsGroundCellHidden(int column, int row)
    {
        if (IsRampEntrance(_terrain, column, row)) return false;
        return IsCliffTile(_terrain, column, row) || _cliffTransitions[column, row] || _covered[column, row];
    }

    private string TileTextureAt(int x, int y)
    {
        if (Blight != null && Blight.IsBlighted(x, y))
        {
            return TerrainTextureLoader.BlightId;
        }
        return RealTileTexture(_terrain, x, y);
    }

    private void RebuildTerrainChunks(Rect2I region)
    {
        int firstColumn = Math.Max(0, region.Position.X) / ChunkTiles;
        int lastColumn = Math.Min(_terrain.Width - 2, region.Position.X + region.Size.X - 1) / ChunkTiles;
        int firstRow = Math.Max(0, region.Position.Y) / ChunkTiles;
        int lastRow = Math.Min(_terrain.Height - 2, region.Position.Y + region.Size.Y - 1) / ChunkTiles;
        int rebuilt = 0;
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                BuildTerrainChunk(column, row);
                rebuilt++;
            }
        }
        GD.Print($"[TERRAIN] 重建 {rebuilt} 块，区域 {region}");
    }

    private Vector4 TileLayers(string t00, string t10, string t01, string t11, W3eTerrain.Corner c00)
    {
        int bl = TextureIndex(_groundOrder, t00);
        int br = TextureIndex(_groundOrder, t10);
        int tl = TextureIndex(_groundOrder, t01);
        int tr = TextureIndex(_groundOrder, t11);
        List<int> list = new List<int> { bl, br, tl, tr };
        list.Sort();
        List<int> list2 = new List<int>();
        foreach (int item in list)
        {
            if (!list2.Contains(item))
            {
                list2.Add(item);
            }
        }
        int textureIndex = list2[0];
        float x = LayerOf(c00, textureIndex);
        float y = ((list2.Count > 1) ? LayerWithMask(list2[1]) : 0f);
        float z = ((list2.Count > 2) ? LayerWithMask(list2[2]) : 0f);
        float w = ((list2.Count > 3) ? LayerWithMask(list2[3]) : 0f);
        return new Vector4(x, y, z, w);
        float LayerWithMask(int textureId)
        {
            int num = 0;
            if (br == textureId)
            {
                num |= 1;
            }
            if (bl == textureId)
            {
                num |= 2;
            }
            if (tr == textureId)
            {
                num |= 4;
            }
            if (tl == textureId)
            {
                num |= 8;
            }
            return BaseLayerOf(textureId) + (float)num;
        }
    }

    private float BaseLayerOf(int textureIndex)
    {
        if (_groundLayers == null || textureIndex < 0 || textureIndex >= _groundOrder.Count)
        {
            return 0f;
        }
        return _groundLayers.BaseLayer[_groundOrder[textureIndex]];
    }

    private float LayerOf(W3eTerrain.Corner corner, int textureIndex)
    {
        if (_groundLayers == null || textureIndex < 0 || textureIndex >= _groundOrder.Count)
        {
            return 0f;
        }
        return _groundLayers.LayerOf(_groundOrder[textureIndex], corner.VariationIndex);
    }

    private string RealTileTexture(W3eTerrain terrain, int x, int y)
    {
        int width = terrain.Width;
        int height = terrain.Height;
        int authoredIndex = terrain.Corners[y * width + x].GroundTexture;
        string authored = authoredIndex >= 0 && authoredIndex < terrain.GroundTextures.Count
            ? terrain.GroundTextures[authoredIndex] : null;

        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < 4; i++)
            {
                int cellX = x - (i & 1);
                int cellY = y - (i >> 1);
                if (cellX < 0 || cellY < 0 || cellX >= width - 1 || cellY >= height - 1) continue;
                if (pass == 0 ? !IsRampCell(cellX, cellY) : !IsCliffTile(terrain, cellX, cellY)) continue;
                if (pass == 1 && IsRampEntrance(terrain, cellX, cellY)
                    && !IsRampCell(cellX, cellY) && !IsRampCell(cellX + 1, cellY)
                    && !IsRampCell(cellX, cellY + 1) && !IsRampCell(cellX + 1, cellY + 1))
                {
                    return authored;
                }

                string cliffId = CliffIdOf(terrain, cellX, cellY);
                if (cliffId == null) return authored;
                int minimum = Math.Min(Math.Min(
                        terrain.Corners[cellY * width + cellX].LayerHeight,
                        terrain.Corners[cellY * width + cellX + 1].LayerHeight),
                    Math.Min(
                        terrain.Corners[(cellY + 1) * width + cellX].LayerHeight,
                        terrain.Corners[(cellY + 1) * width + cellX + 1].LayerHeight));
                bool ground = pass == 0 || terrain.Corners[y * width + x].LayerHeight == minimum;
                string selected = ground
                    ? CliffTextureSet.GroundTileFor(cliffId)
                    : CliffTextureSet.UpperTileFor(cliffId);
                return string.IsNullOrEmpty(selected) ? authored : selected;
            }
        }
        return authored;
    }

    private bool IsRampCell(int x, int y)
        => _rampCells != null && x >= 0 && y >= 0
            && x < _rampCells.GetLength(1) && y < _rampCells.GetLength(0) && _rampCells[y, x];

    private static float GroundWorld(W3eTerrain.Corner corner)
    {
        return (corner.HeightWorld + (float)corner.LayerHeight - 2f) * 128f;
    }

    private static float CornerWorld(W3eTerrain terrain, int x, int y)
    {
        return GroundWorld(terrain.Corners[y * terrain.Width + x]) + RampLift(terrain, x, y) * 128f;
    }

    private static float RampLift(W3eTerrain terrain, int x, int y)
    {
        int width = terrain.Width;
        int height = terrain.Height;
        int layerHeight = terrain.Corners[y * width + x].LayerHeight;
        for (int i = -1; i <= 0; i++)
        {
            for (int j = -1; j <= 0; j++)
            {
                int num = x + i;
                int num2 = y + j;
                if (num >= 0 && num2 >= 0 && num < width - 1 && num2 < height - 1 && IsRampEntrance(terrain, num, num2))
                {
                    int num3 = Math.Min(Math.Min(terrain.Corners[num2 * width + num].LayerHeight, terrain.Corners[num2 * width + num + 1].LayerHeight), Math.Min(terrain.Corners[(num2 + 1) * width + num].LayerHeight, terrain.Corners[(num2 + 1) * width + num + 1].LayerHeight));
                    if (layerHeight == num3)
                    {
                        return 0.5f;
                    }
                }
            }
        }
        return 0f;
    }

    private static void AddVertex(SurfaceTool st, Vector3 position, Vector2 uv, Vector4 layers, Vector3 normal)
    {
        st.SetUV(uv);
        st.SetNormal(new Vector3(0f - normal.X, normal.Y, normal.Z));
        st.SetCustom(0, new Color(layers.X, layers.Y, layers.Z, layers.W));
        st.AddVertex(new Vector3(0f - position.X, position.Y, position.Z));
    }

    private static Vector3 CornerNormal(W3eTerrain terrain, int x, int y)
    {
        int width = terrain.Width;
        int height = terrain.Height;
        int num = Mathf.Max(0, x - 1);
        int num2 = Mathf.Min(width - 1, x + 1);
        int num3 = Mathf.Max(0, y - 1);
        int num4 = Mathf.Min(height - 1, y + 1);
        float x2 = terrain.Corners[y * width + num].HeightWorld - terrain.Corners[y * width + num2].HeightWorld;
        float z = terrain.Corners[num3 * width + x].HeightWorld - terrain.Corners[num4 * width + x].HeightWorld;
        return new Vector3(x2, 2f, z).Normalized();
    }

    private static int TextureIndex(List<string> used, string tileId)
    {
        if (string.IsNullOrEmpty(tileId))
        {
            return 0;
        }
        int num = used.IndexOf(tileId);
        return (num >= 0) ? num : 0;
    }

    private static float InterpolatedHeight(W3eTerrain terrain, float x, float y)
    {
        int width = terrain.Width;
        int height = terrain.Height;
        float num = Mathf.Clamp(x, 0f, (float)width - 1.01f);
        float num2 = Mathf.Clamp(y, 0f, (float)height - 1.01f);
        int num3 = (int)num;
        int num4 = (int)num2;
        int num5 = Mathf.Min(num3 + 1, width - 1);
        int num6 = Mathf.Min(num4 + 1, height - 1);
        float weight = num - (float)num3;
        float weight2 = num2 - (float)num4;
        float from = GroundWorld(terrain.Corners[num4 * width + num3]);
        float to = GroundWorld(terrain.Corners[num4 * width + num5]);
        float from2 = GroundWorld(terrain.Corners[num6 * width + num3]);
        float to2 = GroundWorld(terrain.Corners[num6 * width + num5]);
        return Mathf.Lerp(Mathf.Lerp(from, to, weight), Mathf.Lerp(from2, to2, weight), weight2);
    }

    private static float GroundSurface(W3eTerrain terrain, float worldX, float worldZ, int baseLayer)
    {
        float gx = worldX / 128f;
        float gz = worldZ / 128f;
        int left = Mathf.FloorToInt(gx);
        int down = Mathf.FloorToInt(gz);
        float num = Mathf.Clamp(gx - left, 0f, 1f);
        float num2 = Mathf.Clamp(gz - down, 0f, 1f);
        left = Mathf.Clamp(left, 0, terrain.Width - 2);
        down = Mathf.Clamp(down, 0, terrain.Height - 2);
        float num3 = Corner(left, down);
        float num4 = Corner(left + 1, down);
        float num5 = Corner(left, down + 1);
        float num6 = Corner(left + 1, down + 1);
        if (num + num2 >= 1f)
        {
            return num6 * (num + num2 - 1f) + num4 * (1f - num2) + num5 * (1f - num);
        }
        return num3 * (1f - num - num2) + num4 * num + num5 * num2;
        float Corner(int cx, int cz)
        {
            return (terrain.Corners[cz * terrain.Width + cx].HeightWorld + (float)baseLayer - 2f) * 128f;
        }
    }

    private static char RampChar(W3eTerrain.Corner corner, int baseLayer)
    {
        int num = corner.LayerHeight - baseLayer;
        if (!corner.Ramp)
        {
            return (char)(65 + num);
        }
        if (1 == 0)
        {
        }
        char result = num switch
        {
            0 => 'L',
            1 => 'H',
            _ => 'X',
        };
        if (1 == 0)
        {
        }
        return result;
    }

    private static void MarkFullyCoveredTiles(W3eTerrain terrain, List<Vector3> triangles, bool[,] covered)
    {
        if (triangles.Count == 0)
        {
            return;
        }
        int width = terrain.Width;
        int height = terrain.Height;
        float num = float.MaxValue;
        float num2 = float.MinValue;
        float num3 = float.MaxValue;
        float num4 = float.MinValue;
        foreach (Vector3 triangle in triangles)
        {
            num = Mathf.Min(num, triangle.X);
            num2 = Mathf.Max(num2, triangle.X);
            num3 = Mathf.Min(num3, triangle.Z);
            num4 = Mathf.Max(num4, triangle.Z);
        }
        int num5 = Mathf.Max(0, Mathf.FloorToInt(num / 128f));
        int num6 = Mathf.Min(width - 2, Mathf.FloorToInt(num2 / 128f - 0.001f));
        int num7 = Mathf.Max(0, Mathf.FloorToInt(num3 / 128f));
        int num8 = Mathf.Min(height - 2, Mathf.FloorToInt(num4 / 128f - 0.001f));
        for (int i = num7; i <= num8; i++)
        {
            for (int j = num5; j <= num6; j++)
            {
                if (covered[j, i])
                {
                    continue;
                }
                bool flag = true;
                for (int k = 1; k <= 4 && flag; k++)
                {
                    for (int l = 1; l <= 4 && flag; l++)
                    {
                        float num9 = ((float)j + (float)l * 0.2f) * 128f;
                        float num10 = ((float)i + (float)k * 0.2f) * 128f;
                        float num11 = InterpolatedHeight(terrain, num9 / 128f, num10 / 128f);
                        bool flag2 = false;
                        for (int m = 0; m + 2 < triangles.Count; m += 3)
                        {
                            if (TriangleHeightAt(triangles, m, num9, num10, out var y) && y >= num11 - 2f)
                            {
                                flag2 = true;
                                break;
                            }
                        }
                        flag = flag2;
                    }
                }
                covered[j, i] = flag;
            }
        }
    }
}
