using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;

namespace WorldEdit.World;

public sealed partial class MapWorldBuilder
{
    private static readonly Vector3 CliffLightDirection = new Vector3(-0.6095f, 0.5079f, -0.6095f);

    private bool[,] _cliffTransitions;
    private bool[,] _rampCells;
    private bool[,] _cliffMask;
    private bool[,] _covered;
    private CliffTextureSet _cliffSet;

    private readonly Dictionary<(int X, int Y), MeshInstance3D> _cliffChunks = new();

    public ShaderMaterial CliffMaterial { get; private set; }

    private static List<string> UsedCliffIds(W3eTerrain terrain)
    {
        List<string> list = new List<string>();
        W3eTerrain.Corner[] corners = terrain.Corners;
        foreach (W3eTerrain.Corner corner in corners)
        {
            int cliffTexture = corner.CliffTexture;
            if (cliffTexture >= 0 && cliffTexture < terrain.CliffTextures.Count)
            {
                string item = terrain.CliffTextures[cliffTexture];
                if (!list.Contains(item))
                {
                    list.Add(item);
                }
            }
        }
        return list;
    }

    private bool[,] BuildCliffs(W3eTerrain terrain, FogSettings fog)
    {
        int width = terrain.Width;
        int height = terrain.Height;
        _cliffMask = new bool[width, height];
        for (int i = 0; i < height - 1; i++)
        {
            for (int j = 0; j < width - 1; j++)
            {
                _cliffMask[j, i] = IsCliffTile(terrain, j, i);
            }
        }
        _covered = new bool[width, height];
        _cliffTransitions = new bool[width, height];
        _rampCells = new bool[height, width];
        _cliffSet = CliffTextureSet.Build(UsedCliffIds(terrain));
        ShaderMaterial shaderMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shaders/cliff_map.gdshader")
        };
        fog.Apply(shaderMaterial);
        if (_cliffSet?.Texture != null)
        {
            shaderMaterial.SetShaderParameter("cliff_texture", _cliffSet.Texture);
        }
        CliffMaterial = shaderMaterial;
        _cliffChunks.Clear();
        int columns = ChunkColumns(terrain);
        int rows = ChunkRows(terrain);
        int built = 0;
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                built += BuildCliffChunk(column, row);
            }
        }
        GD.Print($"[CLIFF] 悬崖格 {built}，分块 {_cliffChunks.Count}，贴图集合 {terrain.CliffTextures.Count} 组");
        return _covered;
    }

    private int BuildCliffChunk(int chunkColumn, int chunkRow)
    {
        W3eTerrain terrain = Terrain;
        int width = terrain.Width;
        int height = terrain.Height;
        int startX = chunkColumn * ChunkTiles;
        int startY = chunkRow * ChunkTiles;
        int endX = Math.Min(startX + ChunkTiles, width - 1);
        int endY = Math.Min(startY + ChunkTiles, height - 1);
        SurfaceTool surfaceTool = new SurfaceTool();
        surfaceTool.Begin(Mesh.PrimitiveType.Triangles);
        surfaceTool.SetCustomFormat(0, SurfaceTool.CustomFormat.RgbaFloat);
        int num = 0;
        int transitions = 0;
        Dictionary<string, int> missing = new Dictionary<string, int>();
        for (int k = startX; k < endX; k++)
        {
            for (int l = startY; l < endY; l++)
            {
                if (!_cliffMask[k, l])
                {
                    continue;
                }
                W3eTerrain.Corner corner = terrain.Corners[l * width + k];
                W3eTerrain.Corner corner2 = terrain.Corners[l * width + k + 1];
                W3eTerrain.Corner corner3 = terrain.Corners[(l + 1) * width + k];
                W3eTerrain.Corner corner4 = terrain.Corners[(l + 1) * width + k + 1];
                bool facingDown = corner3.LayerHeight >= corner.LayerHeight && corner4.LayerHeight >= corner2.LayerHeight;
                bool facingLeft = corner2.LayerHeight >= corner.LayerHeight && corner4.LayerHeight >= corner3.LayerHeight;
                bool insideFacingEdge = !((facingDown && l == 0) || (!facingDown && l >= height - 2)
                    || (facingLeft && k == 0) || (!facingLeft && k >= width - 2));
                int num3 = Math.Min(Math.Min(corner.LayerHeight, corner2.LayerHeight), Math.Min(corner3.LayerHeight, corner4.LayerHeight));
                bool verticalRamp = corner.Ramp != corner2.Ramp && corner3.Ramp != corner4.Ramp;
                bool horizontalRamp = corner.Ramp != corner3.Ramp && corner2.Ramp != corner4.Ramp;
                if (insideFacingEdge && (verticalRamp || horizontalRamp))
                {
                    bool rampBlockedByCliff = verticalRamp && CornerFlag(_cliffMask, k, l + (facingDown ? -1 : 1))
                        || horizontalRamp && CornerFlag(_cliffMask, k + (facingLeft ? -1 : 1), l);
                    bool invalidRamp = false;
                    if (rampBlockedByCliff)
                    {
                        invalidRamp = true;
                    }
                    else if (corner3.LayerHeight - num3 > 1)
                    {
                        invalidRamp = true;
                        ClearRampCorner(terrain, k, l + 1);
                    }
                    else if (corner4.LayerHeight - num3 > 1)
                    {
                        invalidRamp = true;
                        ClearRampCorner(terrain, k + 1, l + 1);
                    }
                    else if (corner2.LayerHeight - num3 > 1)
                    {
                        invalidRamp = true;
                        ClearRampCorner(terrain, k + 1, l);
                    }
                    else if (corner.LayerHeight - num3 > 1)
                    {
                        invalidRamp = true;
                        ClearRampCorner(terrain, k, l);
                    }
                    if (!invalidRamp)
                    {
                        string text = string.Concat(RampChar(corner, num3), RampChar(corner3, num3), RampChar(corner4, num3), RampChar(corner2, num3));
                        string rampDirectory = CliffTextureSet.RampModelDirectoryFor(CliffIdOf(terrain, k, l));
                        string text2 = CliffModelLibrary.FindModel(rampDirectory, rampDirectory + text + "0");
                        if (text2 != null)
                        {
                            int placementColumn = k + ((horizontalRamp && facingLeft) ? -1 : 0);
                            int placementRow = l - ((verticalRamp && facingDown) ? 1 : 0);
                            MarkCovered(surfaceTool, terrain, text2, placementColumn, placementRow, num3, _cliffSet, corner, _covered, cullGround: false);
                            _cliffTransitions[k, l] = true;
                            int secondColumn = k + (facingLeft ? -1 : 1) * (horizontalRamp ? 1 : 0);
                            int secondRow = l + (facingDown ? -1 : 1) * (verticalRamp ? 1 : 0);
                            _cliffTransitions[secondColumn, secondRow] = true;
                            _rampCells[l, k] = true;
                            _rampCells[l, k + 1] = true;
                            _rampCells[l + 1, k] = true;
                            _rampCells[l + 1, k + 1] = true;
                            _rampCells[secondRow, secondColumn] = true;
                            num++;
                            transitions++;
                            continue;
                        }
                        missing["CliffTrans" + text] = missing.GetValueOrDefault("CliffTrans" + text) + 1;
                    }
                }
                if (IsRampEntrance(terrain, k, l))
                {
                    continue;
                }
                string text3 = string.Concat(
                    (char)(65 + Math.Min(corner.LayerHeight - num3, 2)),
                    (char)(65 + Math.Min(corner3.LayerHeight - num3, 2)),
                    (char)(65 + Math.Min(corner4.LayerHeight - num3, 2)),
                    (char)(65 + Math.Min(corner2.LayerHeight - num3, 2)));
                if (text3 == "AAAA")
                {
                    continue;
                }
                string cliffId = CliffIdOf(terrain, k, l, out int cliffVariation);
                string cliffDirectory = CliffTextureSet.CliffModelDirectoryFor(cliffId);
                string text4 = CliffModelLibrary.ResolveCliff(cliffDirectory, text3, cliffVariation);
                if (text4 == null)
                {
                    missing[text3] = missing.GetValueOrDefault(text3) + 1;
                    continue;
                }
                MarkCovered(surfaceTool, terrain, text4, k, l, num3, _cliffSet, corner, _covered);
                num++;
            }
        }
        if (missing.Count > 0)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> pair in missing)
            {
                parts.Add($"{pair.Key}x{pair.Value}");
            }
            GD.PushWarning("[CLIFF] 缺少模型（该格按普通悬崖渲染）: " + string.Join(",", parts));
        }
        if (_cliffChunks.TryGetValue((chunkColumn, chunkRow), out MeshInstance3D chunk))
        {
            if (num == 0)
            {
                Root.RemoveChild(chunk);
                chunk.QueueFree();
                _cliffChunks.Remove((chunkColumn, chunkRow));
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
            MaterialOverride = CliffMaterial,
            Name = $"MapCliffs_{chunkColumn}_{chunkRow}"
        };
        Root.AddChild(node, forceReadableName: false, Node.InternalMode.Disabled);
        _cliffChunks[(chunkColumn, chunkRow)] = node;
        return num;
    }

    private void RebuildCliffChunks(Rect2I region)
    {
        int columns = ChunkColumns(Terrain);
        int rows = ChunkRows(Terrain);
        int firstColumn = Math.Max(0, region.Position.X / ChunkTiles - 1);
        int lastColumn = Math.Min(columns - 1, (region.Position.X + region.Size.X) / ChunkTiles + 1);
        int firstRow = Math.Max(0, region.Position.Y / ChunkTiles - 1);
        int lastRow = Math.Min(rows - 1, (region.Position.Y + region.Size.Y) / ChunkTiles + 1);
        ResetCliffState(firstColumn, lastColumn, firstRow, lastRow);
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                BuildCliffChunk(column, row);
            }
        }
    }

    private void ResetCliffState(int firstColumn, int lastColumn, int firstRow, int lastRow)
    {
        if (_covered == null || _cliffTransitions == null || _rampCells == null || _cliffMask == null)
        {
            return;
        }
        W3eTerrain terrain = Terrain;
        int x0 = Math.Clamp(firstColumn * ChunkTiles, 0, terrain.Width - 1);
        int x1 = Math.Clamp((lastColumn + 1) * ChunkTiles, 0, terrain.Width - 1);
        int y0 = Math.Clamp(firstRow * ChunkTiles, 0, terrain.Height - 1);
        int y1 = Math.Clamp((lastRow + 1) * ChunkTiles, 0, terrain.Height - 1);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                _covered[x, y] = false;
                _cliffTransitions[x, y] = false;
                _cliffMask[x, y] = IsCliffTile(terrain, x, y);
                _rampCells[y, x] = false;
            }
        }    }

    private static int ChunkColumns(W3eTerrain terrain)
        => Math.Max(1, (terrain.Width - 1 + ChunkTiles - 1) / ChunkTiles);

    private static int ChunkRows(W3eTerrain terrain)
        => Math.Max(1, (terrain.Height - 1 + ChunkTiles - 1) / ChunkTiles);

    private void MarkCovered(SurfaceTool st, W3eTerrain terrain, string model, int x, int y, int baseLayer, CliffTextureSet cliffSet, W3eTerrain.Corner bl, bool[,] covered, bool cullGround = true)
    {
        CliffGeometry cliffGeometry = CliffModelLibrary.Get(model);
        float x2 = CliffLayer(cliffSet, terrain, bl.CliffTexture);
        Vector3 vector = new Vector3((float)(x + 1) * 128f, 0f, (float)y * 128f);
        bool hasNormals = cliffGeometry.Normals.Length == cliffGeometry.Vertices.Length;
        List<Vector3> list = new List<Vector3>();
        for (int i = 0; i + 2 < cliffGeometry.Indices.Length; i += 3)
        {
            int[] indices = new int[3];
            Vector3[] points = new Vector3[3];
            for (int j = 0; j < 3; j++)
            {
                int num = cliffGeometry.Indices[i + j];
                indices[j] = num;
                Vector3 point = cliffGeometry.Vertices[num] + vector;
                point.Y = GroundSurface(terrain, point.X, point.Z, baseLayer) + cliffGeometry.Vertices[num].Y;
                points[j] = point;
            }

            Vector3 world0 = new Vector3(0f - points[0].X, points[0].Y, points[0].Z);
            Vector3 world1 = new Vector3(0f - points[1].X, points[1].Y, points[1].Z);
            Vector3 world2 = new Vector3(0f - points[2].X, points[2].Y, points[2].Z);
            Vector3 faceNormal = (world1 - world0).Cross(world2 - world0);
            faceNormal = faceNormal.LengthSquared() > 0.000001f ? faceNormal.Normalized() : Vector3.Up;

            for (int j = 0; j < 3; j++)
            {
                int num = indices[j];
                Vector3 normal = hasNormals && cliffGeometry.Normals[num].LengthSquared() > 0.000001f
                    ? cliffGeometry.Normals[num]
                    : faceNormal;
                if (hasNormals)
                {
                    Vector3 local = cliffGeometry.Vertices[num];
                    int column = Mathf.RoundToInt(points[j].X / 128f);
                    int row = Mathf.RoundToInt(points[j].Z / 128f);
                    if (OnCliffGridLine(local.X))
                    {
                        normal.X = SmoothCornerHeight(terrain, column + 1, row) - SmoothCornerHeight(terrain, column - 1, row);
                    }
                    if (OnCliffGridLine(local.Z))
                    {
                        normal.Z = SmoothCornerHeight(terrain, column, row - 1) - SmoothCornerHeight(terrain, column, row + 1);
                    }
                    if (OnCliffGridLine(local.Y))
                    {
                        normal.Y = 2f;
                    }
                }
                normal = normal.LengthSquared() > 0.000001f ? normal.Normalized() : faceNormal;
                float baked = Mathf.Clamp(normal.Dot(CliffLightDirection) + 0.45f, 0f, 1f);
                AddCliffVertex(st, points[j], cliffGeometry.Uvs[num],
                    new Vector4(x2, baked, 0f, 0f), normal);
            }
            list.Add(points[0]);
            list.Add(points[1]);
            list.Add(points[2]);
        }
        if (cullGround)
        {
            MarkFullyCoveredTiles(terrain, list, covered);
        }
    }

    private static bool OnCliffGridLine(float localCoordinate)
    {
        return Mathf.Abs(localCoordinate - Mathf.Round(localCoordinate / 128f) * 128f) < 0.01f;
    }

    private static float SmoothCornerHeight(W3eTerrain terrain, int column, int row)
    {
        int cx = Mathf.Clamp(column, 0, terrain.Width - 1);
        int cy = Mathf.Clamp(row, 0, terrain.Height - 1);
        return terrain.Corners[cy * terrain.Width + cx].HeightWorld;
    }

    private static void AddCliffVertex(SurfaceTool st, Vector3 position, Vector2 uv,
        Vector4 layers, Vector3 normal)
    {
        st.SetUV(uv);
        st.SetNormal(normal);
        st.SetCustom(0, new Color(layers.X, layers.Y, layers.Z, layers.W));
        st.AddVertex(new Vector3(0f - position.X, position.Y, position.Z));
    }

    private static bool IsCliffTile(W3eTerrain terrain, int x, int y)
    {
        if (x < 0 || y < 0 || x >= terrain.Width - 1 || y >= terrain.Height - 1)
        {
            return false;
        }
        int width = terrain.Width;
        int layerHeight = terrain.Corners[y * width + x].LayerHeight;
        int layerHeight2 = terrain.Corners[y * width + x + 1].LayerHeight;
        int layerHeight3 = terrain.Corners[(y + 1) * width + x].LayerHeight;
        int layerHeight4 = terrain.Corners[(y + 1) * width + x + 1].LayerHeight;
        return layerHeight != layerHeight2 || layerHeight != layerHeight3 || layerHeight != layerHeight4;
    }

    private static bool IsRampEntrance(W3eTerrain terrain, int x, int y)
    {
        int width = terrain.Width;
        W3eTerrain.Corner corner = terrain.Corners[y * width + x];
        W3eTerrain.Corner corner2 = terrain.Corners[y * width + x + 1];
        W3eTerrain.Corner corner3 = terrain.Corners[(y + 1) * width + x];
        W3eTerrain.Corner corner4 = terrain.Corners[(y + 1) * width + x + 1];
        return corner.Ramp && corner3.Ramp && corner2.Ramp && corner4.Ramp
            && (corner.LayerHeight != corner4.LayerHeight || corner3.LayerHeight != corner2.LayerHeight);
    }

    private static void ClearRampCorner(W3eTerrain terrain, int x, int y)
    {
        W3eTerrain.Corner corner = terrain.Corners[y * terrain.Width + x];
        terrain.SetCorner(x, y, corner with { TextureFlags = (byte)(corner.TextureFlags & 0xEF) });
    }

    private static float CliffLayer(CliffTextureSet set, W3eTerrain terrain, int cliffTexture)
    {
        if (set == null || cliffTexture < 0 || cliffTexture >= terrain.CliffTextures.Count)
        {
            return 0f;
        }
        return set.LayerOf(terrain.CliffTextures[cliffTexture]);
    }

    private static string CliffIdOf(W3eTerrain terrain, int x, int y)
        => CliffIdOf(terrain, x, y, out _);

    private static string CliffIdOf(W3eTerrain terrain, int x, int y, out int variation)
    {
        variation = 0;
        int width = terrain.Width;
        for (int i = 0; i < 4; i++)
        {
            int cx = x + (i & 1);
            int cy = y + (i >> 1);
            if (cx >= width || cy >= terrain.Height)
            {
                continue;
            }
            W3eTerrain.Corner corner = terrain.Corners[cy * width + cx];
            if (corner.CliffTexture != 15 && corner.CliffTexture >= 0
                && corner.CliffTexture < terrain.CliffTextures.Count)
            {
                variation = corner.CliffVariation;
                return terrain.CliffTextures[corner.CliffTexture];
            }
        }
        for (int cx = Math.Max(0, x - 2); cx <= Math.Min(width - 1, x + 2); cx++)
        {
            for (int cy = Math.Max(0, y - 2); cy <= Math.Min(terrain.Height - 1, y + 2); cy++)
            {
                W3eTerrain.Corner corner = terrain.Corners[cy * width + cx];
                if (corner.CliffTexture != 15 && corner.CliffTexture >= 0
                    && corner.CliffTexture < terrain.CliffTextures.Count)
                {
                    variation = corner.CliffVariation;
                    return terrain.CliffTextures[corner.CliffTexture];
                }
            }
        }
        return null;
    }

    private static bool CornerFlag(bool[,] grid, int x, int y)
    {
        return x >= 0 && y >= 0 && x < grid.GetLength(0) && y < grid.GetLength(1) && grid[x, y];
    }
}