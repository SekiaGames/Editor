using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.World;

public sealed record DoodadShadow(string TextureName, Vector3 Position);

public sealed partial class MapWorldBuilder
{
    public const float CellSize = 128f;

    public const float WaterLevel = 14f;

    public const int ChunkTiles = 16;

    public W3eTerrain Terrain { get; private set; }

    public Node3D Root { get; private set; }

    public float WaterY { get; private set; } = WaterLevel;

    public TerrainShadowMap Shadows { get; private set; }


    public Node3D Build(W3eTerrain terrain, Color waterBaseColor, FogSettings fog,
        IReadOnlyList<DoodadShadow> shadows = null, byte[] bakedShadow = null)
    {
        Terrain = terrain;
        Root = new Node3D
        {
            Name = "MapRoot"
        };
        BuildCliffs(terrain, fog);
        BuildTerrain(terrain, fog);
        BuildWater(terrain, waterBaseColor, fog);
        MapVoidRenderer.TryCreate(Root, terrain,
            (x, z) => Mathf.Max(HeightAt(terrain, 0f - x, z), WaterHeightAt(terrain, 0f - x, z)));
        Shadows = new TerrainShadowMap(terrain, TerrainMaterial, shadows, CliffMaterial, bakedShadow);
        return Root;
    }

    public void TickWater(double delta)
    {
        if (_waterMaterial != null)
        {
            _waterElapsed += Math.Max(0.0, delta);
            int num = Mathf.FloorToInt((float)_waterElapsed * (float)_waterFrameRate) + _waterFrameOffset;
            num %= _waterFrameCount;
            if (num < 0)
            {
                num += _waterFrameCount;
            }
            _waterMaterial.SetShaderParameter("frame", (float)num);
        }
    }

    public static float HeightAt(W3eTerrain terrain, float worldX, float worldZ)
    {
        if (terrain == null)
        {
            return 0f;
        }
        float x = (0f - worldX) / CellSize;
        float y = worldZ / CellSize;
        return InterpolatedHeight(terrain, x, y);
    }

    public static float SurfaceHeightAt(W3eTerrain terrain, float worldX, float worldZ)
    {
        if (terrain == null)
        {
            return 0f;
        }
        float gridX = (0f - worldX) / CellSize;
        float gridZ = worldZ / CellSize;
        int x = Mathf.Clamp(Mathf.FloorToInt(gridX), 0, Mathf.Max(0, terrain.Width - 2));
        int y = Mathf.Clamp(Mathf.FloorToInt(gridZ), 0, Mathf.Max(0, terrain.Height - 2));
        float u = Mathf.Clamp(gridX - x, 0f, 1f);
        float v = Mathf.Clamp(gridZ - y, 0f, 1f);

        float h00 = CornerSurfaceHeight(terrain, x, y);
        float h10 = CornerSurfaceHeight(terrain, x + 1, y);
        float h01 = CornerSurfaceHeight(terrain, x, y + 1);
        float h11 = CornerSurfaceHeight(terrain, x + 1, y + 1);
        return u + v >= 1f
            ? h11 * (u + v - 1f) + h10 * (1f - v) + h01 * (1f - u)
            : h00 * (1f - u - v) + h10 * u + h01 * v;
    }

    public static float PickHeightAt(W3eTerrain terrain, float worldX, float worldZ)
        => WaterHeightAt(terrain, worldX, worldZ);

    public static float CornerSurfaceHeightAt(W3eTerrain terrain, int x, int y)
        => GroundWorld(terrain.Corners[y * terrain.Width + x]) + RampLift(terrain, x, y) * CellSize;

    private static float CornerSurfaceHeight(W3eTerrain terrain, int x, int y)
        => CornerSurfaceHeightAt(terrain, x, y);

    private static readonly Dictionary<char, float> _waterOffsets = new();

    public static float WaterPlaneHeightAt(W3eTerrain terrain, float worldX, float worldZ)
    {
        if (terrain == null)
        {
            return 0f;
        }
        float gridX = Mathf.Clamp((0f - worldX) / CellSize, 0f, Mathf.Max(0, terrain.Width - 1));
        float gridZ = Mathf.Clamp(worldZ / CellSize, 0f, Mathf.Max(0, terrain.Height - 1));
        int x0 = Mathf.Min(Mathf.FloorToInt(gridX), Mathf.Max(0, terrain.Width - 2));
        int z0 = Mathf.Min(Mathf.FloorToInt(gridZ), Mathf.Max(0, terrain.Height - 2));
        int x1 = Mathf.Min(x0 + 1, terrain.Width - 1);
        int z1 = Mathf.Min(z0 + 1, terrain.Height - 1);
        float u = Mathf.Clamp(gridX - x0, 0f, 1f);
        float v = Mathf.Clamp(gridZ - z0, 0f, 1f);
        float w00 = terrain.Corners[z0 * terrain.Width + x0].WaterWorld;
        float w10 = terrain.Corners[z0 * terrain.Width + x1].WaterWorld;
        float w01 = terrain.Corners[z1 * terrain.Width + x0].WaterWorld;
        float w11 = terrain.Corners[z1 * terrain.Width + x1].WaterWorld;
        return Mathf.Lerp(Mathf.Lerp(w00, w10, u), Mathf.Lerp(w01, w11, u), v) * CellSize;
    }

    public static float WaterHeightAt(W3eTerrain terrain, float worldX, float worldZ)
    {
        if (terrain == null)
        {
            return 0f;
        }
        int x = Mathf.Clamp(Mathf.FloorToInt((0f - worldX) / CellSize), 0, terrain.Width - 1);
        int y = Mathf.Clamp(Mathf.FloorToInt(worldZ / CellSize), 0, terrain.Height - 1);
        W3eTerrain.Corner corner = terrain.Corners[y * terrain.Width + x];
        if (!corner.HasWater)
        {
            return HeightAt(terrain, worldX, worldZ);
        }
        return (corner.WaterWorld + WaterOffset(terrain.Tileset)) * CellSize;
    }

    public static float WaterDisplayOffset(char tileset)
    {
        return WaterOffset(tileset);
    }

    private static float WaterOffset(char tileset)
    {
        if (_waterOffsets.TryGetValue(tileset, out float offset))
        {
            return offset;
        }
        offset = War3TerrainConfig.Current?.WaterFor(tileset, Colors.White)?.HeightOffset
            ?? War3WaterConfig.LoadHeightOffset(tileset);
        _waterOffsets[tileset] = offset;
        return offset;
    }

    public static int ApplyUnitTextureFilter(Node node)
    {
        int num = 0;
        if (node is MeshInstance3D { Mesh: not null } meshInstance3D)
        {
            for (int i = 0; i < meshInstance3D.Mesh.GetSurfaceCount(); i++)
            {
                Material material = meshInstance3D.MaterialOverride
                    ?? meshInstance3D.GetSurfaceOverrideMaterial(i)
                    ?? meshInstance3D.Mesh.SurfaceGetMaterial(i);
                if (material is BaseMaterial3D baseMaterial3D)
                {
                    baseMaterial3D.TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear;
                    baseMaterial3D.TextureRepeat = false;
                    num++;
                }
            }
        }
        foreach (Node child in node.GetChildren())
        {
            num += ApplyUnitTextureFilter(child);
        }
        return num;
    }

    public void RebuildTerrainRegion(Rect2I tiles)
    {
        int width = Math.Max(0, Terrain.Width - 1);
        int height = Math.Max(0, Terrain.Height - 1);
        Rect2I region = tiles.Intersection(new Rect2I(0, 0, width, height));
        if (region.Size.X <= 0 || region.Size.Y <= 0)
        {
            return;
        }
        RebuildCliffChunks(region);
        RebuildTerrainChunks(region);
        RebuildWaterChunks(region);
        if (_waterConfig != null)
        {
            WaterY = MostCommonLevel(CollectLevels(Terrain), _waterConfig);
        }
    }

    public void SetWaterLighting(bool lighting)
    {
        _waterMaterial?.SetShaderParameter("water_lighting", lighting);
    }

    public void SetShadowEnabled(bool enabled)
    {
        TerrainMaterial?.SetShaderParameter("shadow_enabled", enabled);
        CliffMaterial?.SetShaderParameter("shadow_enabled", enabled);
    }

    public void RebuildAll()
    {
        RebuildTerrainRegion(new Rect2I(0, 0, Math.Max(0, Terrain.Width - 1), Math.Max(0, Terrain.Height - 1)));
    }

    private static bool TriangleHeightAt(List<Vector3> triangles, int start, float x, float z, out float y)
    {
        Vector3 a = triangles[start];
        Vector3 b = triangles[start + 1];
        Vector3 c = triangles[start + 2];
        float area = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
        if (Mathf.Abs(area) < 0.0001f)
        {
            y = 0f;
            return false;
        }
        float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / area;
        float v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / area;
        float w = 1f - u - v;
        if (u < -0.02f || v < -0.02f || w < -0.02f)
        {
            y = 0f;
            return false;
        }
        y = u * a.Y + v * b.Y + w * c.Y;
        return true;
    }
}
