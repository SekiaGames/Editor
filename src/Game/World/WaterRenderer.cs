using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.World;

public sealed partial class MapWorldBuilder
{
    private const int WaterChunkCells = 8;

    private ShaderMaterial _waterMaterial;

    private int _waterFrameCount = 1;

    private int _waterFrameRate = 1;

    private int _waterFrameOffset;

    private double _waterElapsed;

    private War3WaterConfig _waterConfig;

    private readonly Dictionary<(int X, int Y), MeshInstance3D> _waterChunks = new();

    public ShaderMaterial WaterMaterial => _waterMaterial;

    private void BuildWater(W3eTerrain terrain, Color baseColor, FogSettings fog)
    {
        _waterConfig = War3TerrainConfig.Current?.WaterFor(terrain.Tileset, baseColor)
            ?? War3WaterConfig.Load(terrain.Tileset, baseColor);
        if (_waterConfig == null)
        {
            return;
        }
        ShaderMaterial shaderMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shaders/water_map.gdshader")
        };
        if (_waterConfig.Texture != null)
        {
            shaderMaterial.SetShaderParameter("water_texture", _waterConfig.Texture);
        }
        shaderMaterial.SetShaderParameter("water_lighting", _waterConfig.Lighting);
        fog.Apply(shaderMaterial);
        _waterMaterial = shaderMaterial;
        _waterFrameCount = Mathf.Max(1, _waterConfig.FrameCount);
        _waterFrameRate = Mathf.Max(1, _waterConfig.FrameRate);
        _waterFrameOffset = _waterConfig.FrameOffset;
        _waterChunks.Clear();
        int columns = Math.Max(1, (terrain.Width - 1 + WaterChunkCells - 1) / WaterChunkCells);
        int rows = Math.Max(1, (terrain.Height - 1 + WaterChunkCells - 1) / WaterChunkCells);
        int tiles = 0;
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                tiles += BuildWaterChunk(column, row);
            }
        }
        WaterY = MostCommonLevel(CollectLevels(terrain), _waterConfig);
        if (tiles != 0)
        {
            GD.Print($"[WATER] 水面格 {tiles}，分块 {_waterChunks.Count}，水面 y={WaterY:0.0}，帧数 {_waterConfig.FrameCount}"
                + $"，cells={_waterConfig.TextureCells}，光照 {(_waterConfig.Lighting ? "开" : "关")}"
                + $"，水色 ({_waterConfig.BaseColor.R:0.00},{_waterConfig.BaseColor.G:0.00},"
                + $"{_waterConfig.BaseColor.B:0.00},{_waterConfig.BaseColor.A:0.00})"
                + $"，深度 {_waterConfig.MinimumDepth:0.000}/{_waterConfig.DeepLevel:0.000}/{_waterConfig.MaximumDepth:0.000}"
                + $"，alphaMode {_waterConfig.AlphaMode}"
                + $"，距离雾 {fog.Describe()}");
        }
    }

    private int BuildWaterChunk(int chunkX, int chunkY)
    {
        W3eTerrain terrain = Terrain;
        int width = terrain.Width;
        int height = terrain.Height;
        int startX = chunkX * WaterChunkCells;
        int startY = chunkY * WaterChunkCells;
        int endX = Math.Min(startX + WaterChunkCells, width - 1);
        int endY = Math.Min(startY + WaterChunkCells, height - 1);
        int cells = Mathf.Max(1, _waterConfig.TextureCells);
        SurfaceTool surfaceTool = new SurfaceTool();
        surfaceTool.Begin(Mesh.PrimitiveType.Triangles);
        int num = 0;
        for (int i = startY; i < endY; i++)
        {
            for (int j = startX; j < endX; j++)
            {
                W3eTerrain.Corner corner = terrain.Corners[i * width + j];
                W3eTerrain.Corner corner2 = terrain.Corners[i * width + j + 1];
                W3eTerrain.Corner corner3 = terrain.Corners[(i + 1) * width + j];
                W3eTerrain.Corner corner4 = terrain.Corners[(i + 1) * width + j + 1];
                if (!corner.HasWater && !corner2.HasWater && !corner3.HasWater && !corner4.HasWater)
                {
                    continue;
                }
                float x = (float)j * 128f;
                float x2 = (float)(j + 1) * 128f;
                float z = (float)i * 128f;
                float z2 = (float)(i + 1) * 128f;
                Vector3 position = new Vector3(x, WaterWorld(corner, _waterConfig), z);
                Vector3 position2 = new Vector3(x2, WaterWorld(corner2, _waterConfig), z);
                Vector3 position3 = new Vector3(x, WaterWorld(corner3, _waterConfig), z2);
                Vector3 position4 = new Vector3(x2, WaterWorld(corner4, _waterConfig), z2);
                float u0 = (float)(j % cells) / cells;
                float u1 = (float)(1 + j % cells) / cells;
                float v0 = 1f - (float)(i % cells) / cells;
                float v1 = 1f - (float)(1 + i % cells) / cells;
                Vector2 uv = new Vector2(u0, v0);
                Vector2 uv2 = new Vector2(u1, v0);
                Vector2 uv3 = new Vector2(u0, v1);
                Vector2 uv4 = new Vector2(u1, v1);
                AddWaterVertex(surfaceTool, position, uv, WaterColor(_waterConfig, terrain, j, i));
                AddWaterVertex(surfaceTool, position4, uv4, WaterColor(_waterConfig, terrain, j + 1, i + 1));
                AddWaterVertex(surfaceTool, position2, uv2, WaterColor(_waterConfig, terrain, j + 1, i));
                AddWaterVertex(surfaceTool, position, uv, WaterColor(_waterConfig, terrain, j, i));
                AddWaterVertex(surfaceTool, position3, uv3, WaterColor(_waterConfig, terrain, j, i + 1));
                AddWaterVertex(surfaceTool, position4, uv4, WaterColor(_waterConfig, terrain, j + 1, i + 1));
                num++;
            }
        }
        if (_waterChunks.TryGetValue((chunkX, chunkY), out MeshInstance3D chunk))
        {
            if (num == 0)
            {
                Root.RemoveChild(chunk);
                chunk.QueueFree();
                _waterChunks.Remove((chunkX, chunkY));
                return 0;
            }
            chunk.Mesh = surfaceTool.Commit(null, 0uL);
            return num;
        }
        if (num == 0)
        {
            return 0;
        }
        MeshInstance3D node = new MeshInstance3D
        {
            Mesh = surfaceTool.Commit(null, 0uL),
            MaterialOverride = _waterMaterial,
            Name = $"MapWater_{chunkX}_{chunkY}"
        };
        Root.AddChild(node, forceReadableName: false, Node.InternalMode.Disabled);
        _waterChunks[(chunkX, chunkY)] = node;
        return num;
    }

    private void RebuildWaterChunks(Rect2I region)
    {
        if (_waterConfig == null)
        {
            return;
        }
        int firstColumn = Math.Max(0, region.Position.X) / WaterChunkCells;
        int lastColumn = Math.Max(0, region.Position.X + region.Size.X - 1) / WaterChunkCells;
        int firstRow = Math.Max(0, region.Position.Y) / WaterChunkCells;
        int lastRow = Math.Max(0, region.Position.Y + region.Size.Y - 1) / WaterChunkCells;
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                BuildWaterChunk(column, row);
            }
        }
    }

    private static Dictionary<int, int> CollectLevels(W3eTerrain terrain)
    {
        Dictionary<int, int> levels = new Dictionary<int, int>();
        foreach (W3eTerrain.Corner corner in terrain.Corners)
        {
            CountLevel(levels, corner);
        }
        return levels;
    }

    private static void CountLevel(Dictionary<int, int> levels, W3eTerrain.Corner corner)
    {
        if (corner.HasWater)
        {
            int key = (int)Mathf.Round(corner.WaterWorld * 100f);
            levels[key] = levels.GetValueOrDefault(key) + 1;
        }
    }

    private static float MostCommonLevel(Dictionary<int, int> levels, War3WaterConfig water)
    {
        int num = int.MinValue;
        int num2 = 0;
        foreach (KeyValuePair<int, int> level in levels)
        {
            if (level.Value > num2)
            {
                num2 = level.Value;
                num = level.Key;
            }
        }
        return (num2 == 0) ? WaterLevel : (((float)num / 100f + water.HeightOffset) * 128f);
    }

    private static float WaterWorld(W3eTerrain.Corner corner, War3WaterConfig water)
    {
        return (corner.WaterWorld + water.HeightOffset) * 128f;
    }

    internal static float WaterDepth(W3eTerrain.Corner corner, float groundHeight,
        War3WaterConfig config) => corner.HasWater
            ? config.HeightOffset + corner.WaterWorld - groundHeight
            : 0f;

    private static Color WaterColor(War3WaterConfig water, W3eTerrain terrain, int x, int y)
    {
        W3eTerrain.Corner corner = terrain.Corners[y * terrain.Width + x];
        float depth = Mathf.Clamp(
            WaterDepth(corner, CornerWorld(terrain, x, y) / 128f, water), 0f, 1f);
        if (depth <= water.DeepLevel)
        {
            float shallow = Mathf.Clamp((depth - water.MinimumDepth)
                / Mathf.Max(0.0001f, water.DeepLevel - water.MinimumDepth), 0f, 1f);
            return water.ShallowMin.Lerp(water.ShallowMax, shallow);
        }
        float deep = Mathf.Clamp((depth - water.DeepLevel)
            / Mathf.Max(0.0001f, water.MaximumDepth - water.DeepLevel), 0f, 1f);
        return water.DeepMin.Lerp(water.DeepMax, deep);
    }

    private static void AddWaterVertex(SurfaceTool st, Vector3 position, Vector2 uv, Color color)
    {
        st.SetUV(uv);
        st.SetColor(color);
        st.AddVertex(new Vector3(0f - position.X, position.Y, position.Z));
    }
}