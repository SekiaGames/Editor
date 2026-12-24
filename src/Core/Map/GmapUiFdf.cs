using System;
using System.Collections.Generic;
using System.IO;

namespace WorldEdit.Core.Map;

public static class GmapUiFdf
{
    public const string EntryPrefix = "FDF/";

    public static List<(string Name, byte[] Data)> LoadAll()
    {
        var result = new List<(string Name, byte[] Data)>();
        string directory = ResolveDirectory();
        if (string.IsNullOrEmpty(directory)) return result;
        foreach (string path in Directory.GetFiles(directory))
        {
            string name = Path.GetFileName(path);
            if (!name.EndsWith(".fdf", StringComparison.OrdinalIgnoreCase)) continue;
            result.Add((name, File.ReadAllBytes(path)));
        }
        result.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static string ResolveDirectory()
    {
        string workspace = WorldEdit.Assets.ExternalAssets.WorkspaceDir;
        if (!string.IsNullOrEmpty(workspace))
        {
            string workspaceDirectory = Path.Combine(workspace, "Editor", "extract", "UI", "Layout");
            if (Directory.Exists(workspaceDirectory)) return workspaceDirectory;
        }
        string projectDir = Godot.ProjectSettings.GlobalizePath("res://").TrimEnd('/');
        if (string.IsNullOrEmpty(projectDir)) return null;
        string directory = Path.Combine(projectDir, "extract", "UI", "Layout");
        return Directory.Exists(directory) ? directory : null;
    }
}
