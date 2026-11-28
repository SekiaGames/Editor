using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit.Assets;

public sealed class DoodadDefinition
{
    public string File = "";
    public string TextureFile = "";
    public int Variations = 1;
    public float BaseScale = 1f;
    public float MinScale = 1f;
    public float MaxScale = 1f;
    public float FixedRotation = -1f;
    public string Shadow = "";
    public string Name = "";
    public string EditorSuffix = "";
    public string Category = "";
    public string Tilesets = "";
    public string PathTex = "";
    public string PathTexDeath = "";
    public bool CanPlaceRandomScale;
    public bool UseClickHelper;
    public int SelectionSize;
    public bool IsDestructable;
    public bool IsTree;
}

public sealed class DoodadModel
{
    public PackedScene Scene;
    public string ScenePath = "";
    public float BaseScale = 1f;
    public string TextureFile = "";
    public string Shadow = "";
}

public static class DoodadMeshLibrary
{
    private static readonly Dictionary<string, DoodadModel> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, DoodadDefinition> Definitions = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> TextureApplied = new(StringComparer.OrdinalIgnoreCase);

    public static int Count => Cache.Count;

    public static DoodadDefinition Describe(string id)
    {
        if (Definitions.TryGetValue(id, out DoodadDefinition cached))
        {
            return cached;
        }

        DoodadDefinition definition = Resolve(id);
        Definitions[id] = definition;
        return definition;
    }

    public static DoodadModel Get(string id, uint variation)
    {
        string key = id + ":" + variation;
        if (Cache.TryGetValue(key, out DoodadModel cached))
        {
            return cached;
        }

        DoodadModel model = Load(id, variation);
        Cache[key] = model;
        return model;
    }

    public static int ApplyReplaceableTexture(Node instance, DoodadModel model)
    {
        if (string.IsNullOrEmpty(model.TextureFile) || !TextureApplied.Add(model.ScenePath))
        {
            return 0;
        }

        string path = ModelLibrary.FindImage(model.TextureFile);
        if (path == null)
        {
            GD.PushWarning($"[DOODAD] 缺少替换贴图 {model.TextureFile}");
            return 0;
        }

        var texture = GD.Load<Texture2D>(path);
        if (texture == null)
        {
            GD.PushWarning($"[DOODAD] 贴图加载失败 {path}");
            return 0;
        }

        int changed = 0;
        foreach (Node node in instance.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                Material material = mesh.MaterialOverride
                    ?? mesh.GetSurfaceOverrideMaterial(surface)
                    ?? mesh.Mesh.SurfaceGetMaterial(surface);
                if (material is not ShaderMaterial shader)
                {
                    continue;
                }
                if (shader.GetShaderParameter("use_base_texture").AsBool())
                {
                    continue;
                }
                shader.SetShaderParameter("base_texture", texture);
                shader.SetShaderParameter("use_base_texture", true);
                changed++;
            }
        }
        return changed;
    }

    private static DoodadDefinition Resolve(string id)
    {
        SlkTable destructables = Generated.War3Tables.DestructableData();
        int row = destructables.FindRow("DestructableID", id);
        if (row >= 0)
        {
            var definition = new DoodadDefinition
            {
                File = destructables.Get(row, "file"),
                TextureFile = destructables.Get(row, "texFile"),
                Shadow = ShadowName(destructables.Get(row, "shadow")),
                IsDestructable = true,
                IsTree = string.Equals(destructables.Get(row, "targType"), "tree", StringComparison.OrdinalIgnoreCase),
                Category = destructables.Get(row, "category") ?? "",
                Tilesets = destructables.Get(row, "tilesets") ?? "",
                Name = ResolveName(destructables.Get(row, "Name")),
                EditorSuffix = ResolveName(destructables.Get(row, "EditorSuffix")),
                PathTex = PathTextureName(destructables.Get(row, "pathTex")),
                PathTexDeath = PathTextureName(destructables.Get(row, "pathTexDeath")),
                CanPlaceRandomScale = destructables.GetInt(row, "canPlaceRandScale", 1) != 0,
                UseClickHelper = destructables.GetInt(row, "useClickHelper", 0) != 0,
                SelectionSize = destructables.GetInt(row, "selSize", 0),
                MinScale = ParseFloat(destructables.Get(row, "minScale"), 1f),
                MaxScale = ParseFloat(destructables.Get(row, "maxScale"), 1f),
                FixedRotation = ParseFloatAllowNegative(destructables.Get(row, "fixedRot"), -1f),
            };
            definition.Variations = ParseInt(destructables.Get(row, "numVar"), 1);
            if (definition.TextureFile == "_")
            {
                definition.TextureFile = "";
            }
            if (string.IsNullOrEmpty(definition.Name))
            {
                definition.Name = destructables.Get(row, "comment") ?? id;
            }
            return definition;
        }

        SlkTable doodads = Generated.War3Tables.Doodads();
        row = doodads.FindRow("doodID", id);
        if (row < 0)
        {
            return null;
        }

        var doodad = new DoodadDefinition
        {
            File = doodads.Get(row, "file"),
            BaseScale = ParseFloat(doodads.Get(row, "defScale"), 1f),
            Shadow = ShadowName(doodads.Get(row, "shadow")),
            Category = doodads.Get(row, "category") ?? "",
            Tilesets = doodads.Get(row, "tilesets") ?? "",
            Name = ResolveName(doodads.Get(row, "Name")),
            PathTex = PathTextureName(doodads.Get(row, "pathTex")),
            CanPlaceRandomScale = doodads.GetInt(row, "canPlaceRandScale", 1) != 0,
            UseClickHelper = doodads.GetInt(row, "useClickHelper", 0) != 0,
            SelectionSize = doodads.GetInt(row, "selSize", 0),
            MinScale = ParseFloat(doodads.Get(row, "minScale"), 1f),
            MaxScale = ParseFloat(doodads.Get(row, "maxScale"), 1f),
            FixedRotation = ParseFloatAllowNegative(doodads.Get(row, "fixedRot"), -1f),
        };
        doodad.Variations = ParseInt(doodads.Get(row, "numVar"), 1);
        if (string.IsNullOrEmpty(doodad.Name))
        {
            doodad.Name = doodads.Get(row, "comment") ?? id;
        }
        return doodad;
    }

    private static string ResolveName(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key == "_")
        {
            return "";
        }
        if (War3Texts.TryGet("UIWorldEditStrings", key, out string value)
            || War3Texts.TryGet("UIWorldEditGameStrings", key, out value))
        {
            return string.IsNullOrWhiteSpace(value) ? key : value;
        }
        return key;
    }

    private static string PathTextureName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }
        string value = raw.Trim().Replace('\\', '/');
        if (value is "_" or "none" || value == "-")
        {
            return "";
        }
        int slash = value.LastIndexOf('/');
        if (slash >= 0)
        {
            value = value[(slash + 1)..];
        }
        int dot = value.LastIndexOf('.');
        if (dot > 0)
        {
            value = value[..dot];
        }
        return value;
    }

    private static DoodadModel Load(string id, uint variation)
    {
        DoodadDefinition definition = Describe(id);
        if (definition == null)
        {
            GD.PushWarning($"[DOODAD] DestructableData / Doodads 里都没有 {id}");
            return null;
        }
        if (string.IsNullOrWhiteSpace(definition.File))
        {
            GD.PushWarning($"[DOODAD] {id} 的 file 列是空的");
            return null;
        }

        string path = null;
        if (variation < definition.Variations)
        {
            path = ModelLibrary.Find(definition.File + variation);
        }
        path ??= ModelLibrary.Find(definition.File);
        path ??= ModelLibrary.Find(definition.File + "0");
        if (path == null)
        {
            GD.PushWarning($"[DOODAD] 缺少模型 {id} -> {definition.File}{variation}");
            return null;
        }

        var scene = GD.Load<PackedScene>(path);
        if (scene == null)
        {
            GD.PushWarning($"[DOODAD] 加载失败 {path}");
            return null;
        }

        return new DoodadModel
        {
            Scene = scene,
            ScenePath = path,
            BaseScale = definition.BaseScale > 0f ? definition.BaseScale : 1f,
            TextureFile = definition.TextureFile,
            Shadow = definition.Shadow,
        };
    }

    private static string ShadowName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }
        string value = raw.Trim();
        if (value is "0" or "1" or "_" or "-")
        {
            return "";
        }
        if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }
        return value;
    }

    private static int ParseInt(string text, int fallback)
    {
        return int.TryParse(text, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out int value) && value > 0 ? value : fallback;
    }

    private static float ParseFloat(string text, float fallback)
    {
        return float.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float value) && value > 0f ? value : fallback;
    }

    private static float ParseFloatAllowNegative(string text, float fallback)
    {
        return float.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float value) ? value : fallback;
    }
}
