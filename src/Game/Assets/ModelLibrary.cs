using Godot;
using System;
using System.Collections.Generic;

namespace WorldEdit.Assets;

public static class ModelLibrary
{
    public const string Root = War3Assets.ConvertedRoot;

    private static readonly Dictionary<string, Dictionary<string, string>> DirCache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> SceneCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static string Find(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }
        if (SceneCache.TryGetValue(name, out string cached))
        {
            return cached;
        }

        string key = Normalize(name);
        string result = string.IsNullOrEmpty(key)
            ? null
            : ResourceFile(key, ".tscn") ?? ResourceFile(key, ".glb");
        SceneCache[name] = result;
        return result;
    }

    public static bool Exists(string name)
    {
        return Find(name) != null;
    }

    public static string FindImage(string name)
    {
        string key = Normalize(name);
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }
        return ResourceFile(key, ".png") ?? ResourceFile(name.Replace('\\', '/').Trim('/'), ".png");
    }

    public static int ApplyMissingMaterials(Node root, string scenePath)
    {
        if (string.IsNullOrEmpty(scenePath))
        {
            return 0;
        }

        string materialsDirectory = scenePath.GetBaseDir() + "/materials";
        if (!DirAccess.DirExistsAbsolute(materialsDirectory))
        {
            return 0;
        }

        var files = new List<string>();
        using (DirAccess access = DirAccess.Open(materialsDirectory))
        {
            if (access == null)
            {
                return 0;
            }
            access.ListDirBegin();
            string entry = access.GetNext();
            while (!string.IsNullOrEmpty(entry))
            {
                string logical = LogicalName(entry);
                if (!access.CurrentIsDir() && logical.EndsWith(".tres", StringComparison.OrdinalIgnoreCase))
                {
                    files.Add(materialsDirectory + "/" + logical);
                }
                entry = access.GetNext();
            }
            access.ListDirEnd();
        }
        if (files.Count == 0)
        {
            return 0;
        }
        files.Sort(StringComparer.Ordinal);

        int index = 0;
        int applied = 0;
        foreach (Node node in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            if (mesh.GetSurfaceOverrideMaterial(0) == null && index < files.Count)
            {
                string candidate = files[index];
                try
                {
                    if (ResourceLoader.Exists(candidate) && ResourceLoader.Load(candidate) is Material material)
                    {
                        mesh.SetSurfaceOverrideMaterial(0, material);
                        applied++;
                    }
                }
                catch (Exception error)
                {
                    GD.PushWarning($"[UNIT] 材质兜底失败 {candidate}: {error.Message}");
                }
            }
            index++;
        }
        return applied;
    }

    private static string ResourceFile(string relative, string extension)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        string[] segments = relative.Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        string directory = Root.TrimEnd('/');
        for (int i = 0; i < segments.Length - 1; i++)
        {
            string match = MatchDir(directory, segments[i]);
            if (match == null)
            {
                return null;
            }
            directory += "/" + match;
        }

        string file = segments[^1];
        string actual = MatchFile(directory, file + extension);
        return actual == null ? null : directory + "/" + actual;
    }

    private static Dictionary<string, string> Listing(string directory)
    {
        if (DirCache.TryGetValue(directory, out Dictionary<string, string> cached))
        {
            return cached;
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using DirAccess dir = DirAccess.Open(directory);
        if (dir != null)
        {
            foreach (string name in dir.GetDirectories())
            {
                map["dir:" + name] = name;
            }
            foreach (string name in dir.GetFiles())
            {
                string logical = LogicalName(name);
                map["file:" + logical] = logical;
            }
        }
        DirCache[directory] = map;
        return map;
    }

    private static string LogicalName(string name)
    {
        if (name.EndsWith(".remap", StringComparison.OrdinalIgnoreCase))
        {
            return name[..^6];
        }
        if (name.EndsWith(".import", StringComparison.OrdinalIgnoreCase))
        {
            return name[..^7];
        }
        return name;
    }

    private static string MatchDir(string directory, string segment)
    {
        return Listing(directory).TryGetValue("dir:" + segment, out string actual) ? actual : null;
    }

    private static string MatchFile(string directory, string name)
    {
        return Listing(directory).TryGetValue("file:" + name, out string actual) ? actual : null;
    }

    private static string Normalize(string name)
    {
        string key = name.Replace('\\', '/').Trim('/');
        int slash = key.LastIndexOf('/');
        int dot = key.LastIndexOf('.');
        return dot > slash && dot > 0 ? key[..dot] : key;
    }
}
