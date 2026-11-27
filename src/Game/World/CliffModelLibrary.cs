using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;

namespace WorldEdit.World;

public sealed class CliffGeometry
{
    public Vector3[] Vertices = Array.Empty<Vector3>();
    public Vector3[] Normals = Array.Empty<Vector3>();
    public Vector2[] Uvs = Array.Empty<Vector2>();
    public int[] Indices = Array.Empty<int>();
}

public static class CliffModelLibrary
{
    private const string TerrainRoot = "Doodads/Terrain/";

    private static readonly Dictionary<string, CliffGeometry> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> Resolved = new(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, int> CliffVariations = ParseVariations(
        "AAAB1 AAAC1 AABA1 AABB2 AABC0 AACA1 AACB0 AACC1 " +
        "ABAA1 ABAB1 ABAC0 ABBA2 ABBB1 ABBC0 ABCA0 ABCB0 ABCC0 " +
        "ACAA1 ACAB0 ACAC1 ACBA0 ACBB0 ACBC0 ACCA1 ACCB0 ACCC1 " +
        "BAAA1 BAAB1 BAAC0 BABA1 BABB1 BABC0 BACA0 BACB0 BACC0 " +
        "BBAA1 BBAB1 BBAC0 BBBA1 BBCA0 BCAA0 BCAB0 BCAC0 BCBA0 BCCA0 " +
        "CAAA1 CAAB0 CAAC1 CABA0 CABB0 CABC0 CACA1 CACB0 CACC1 " +
        "CBAA0 CBAB0 CBAC0 CBBA0 CBCA0 CCAA1 CCAB0 CCAC1 CCBA0 CCCA1");

    private static readonly IReadOnlyDictionary<string, int> CityCliffVariations = ParseVariations(
        "AAAB2 AAAC1 AABA1 AABB3 AABC0 AACA1 AACB0 AACC3 " +
        "ABAA1 ABAB2 ABAC0 ABBA3 ABBB0 ABBC0 ABCA0 ABCB0 ABCC0 " +
        "ACAA1 ACAB0 ACAC2 ACBA0 ACBB0 ACBC0 ACCA3 ACCB0 ACCC1 " +
        "BAAA1 BAAB3 BAAC0 BABA2 BABB0 BABC0 BACA0 BACB0 BACC0 " +
        "BBAA3 BBAB1 BBAC0 BBBA1 BBCA0 BCAA0 BCAB0 BCAC0 BCBA0 BCCA0 " +
        "CAAA1 CAAB0 CAAC3 CABA0 CABB0 CABC0 CACA2 CACB0 CACC1 " +
        "CBAA0 CBAB0 CBAC0 CBBA0 CBCA0 CCAA3 CCAB0 CCAC1 CCBA0 CCCA1");

    private static IReadOnlyDictionary<string, int> ParseVariations(string source)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string entry in source.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            result[entry[..4]] = entry[4] - '0';
        }
        return result;
    }

    public static string FindModel(string directory, string fileName)
    {
        string relative = $"{TerrainRoot}{directory}/{fileName}";
        return ModelLibrary.Exists(relative) ? relative : null;
    }

    public static string ResolveCliff(string directory, string code, int variation)
    {
        string key = directory + "|" + code + "|" + variation;
        if (Resolved.TryGetValue(key, out string cached))
        {
            return cached;
        }

        string result = FindModel(directory, directory + code + SelectedVariation(directory, code, variation));
        Resolved[key] = result;
        return result;
    }

    private static int SelectedVariation(string directory, string code, int variation)
    {
        IReadOnlyDictionary<string, int> table = directory == "Cliffs"
            ? CliffVariations : CityCliffVariations;
        if (!table.TryGetValue(code, out int maximum))
        {
            return variation;
        }
        return variation < maximum ? variation : variation % (maximum + 1);
    }

    public static CliffGeometry Get(string relativePath)
    {
        if (Cache.TryGetValue(relativePath, out CliffGeometry cached))
        {
            return cached;
        }

        var geometry = new CliffGeometry();
        string path = ModelLibrary.Find(relativePath);
        if (path == null)
        {
            GD.PrintErr($"[CLIFF] 找不到模型 {relativePath}");
            Cache[relativePath] = geometry;
            return geometry;
        }

        var packed = GD.Load<PackedScene>(path);
        if (packed == null)
        {
            GD.PrintErr($"[CLIFF] 加载失败 {path}");
            Cache[relativePath] = geometry;
            return geometry;
        }

        Node root = packed.Instantiate();
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        CollectMeshes(root, vertices, normals, uvs, indices);
        if (root is MeshInstance3D rootMesh) rootMesh.Mesh = null;
        foreach (Node child in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is MeshInstance3D mesh) mesh.Mesh = null;
        }
        root.Free();

        if (vertices.Count > 0)
        {
            Vector3 min = vertices[0], max = vertices[0];
            foreach (Vector3 v in vertices) { min = min.Min(v); max = max.Max(v); }
            GD.Print($"[CLIFF] {relativePath} verts={vertices.Count} normals={normals.Count} tris={indices.Count / 3} bbox={min}~{max}");
        }
        else
        {
            GD.Print($"[CLIFF] {relativePath} 没有几何");
        }
        geometry.Vertices = vertices.ToArray();
        geometry.Normals = normals.ToArray();
        geometry.Uvs = uvs.ToArray();
        geometry.Indices = indices.ToArray();
        Cache[relativePath] = geometry;
        return geometry;
    }

    private static void CollectMeshes(Node node, List<Vector3> vertices, List<Vector3> normals,
        List<Vector2> uvs, List<int> indices)
    {
        if (node is MeshInstance3D instance && instance.Mesh != null)
        {
            Mesh mesh = instance.Mesh;
            for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                Godot.Collections.Array arrays = mesh.SurfaceGetArrays(surface);
                var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var vertexNormals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var texture = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var triangles = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();

                int offset = vertices.Count;
                for (int i = 0; i < positions.Length; i++)
                {
                    vertices.Add(new Vector3(positions[i].X, positions[i].Y, -positions[i].Z));
                    normals.Add(i < vertexNormals.Length
                        ? new Vector3(-vertexNormals[i].X, vertexNormals[i].Y, -vertexNormals[i].Z)
                        : Vector3.Up);
                    uvs.Add(i < texture.Length ? texture[i] : Vector2.Zero);
                }
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    indices.Add(offset + triangles[i]);
                    indices.Add(offset + triangles[i + 1]);
                    indices.Add(offset + triangles[i + 2]);
                }
            }
        }

        foreach (Node child in node.GetChildren())
        {
            CollectMeshes(child, vertices, normals, uvs, indices);
        }
    }
}
