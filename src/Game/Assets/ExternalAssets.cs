using Godot;
using System;
using System.IO;

namespace WorldEdit.Assets;

public static class ExternalAssets
{
    public const string PackName = "extract.pck";

    public static string ProjectDir { get; private set; }
    public static string WorkspaceDir { get; private set; }
    public static string GmapDir => Path.Combine(WorkspaceDir ?? "", "test", "map_gmap").Replace('\\', '/');
    public static string ExtractPck { get; private set; }
    public static bool ExtractMounted { get; private set; }

    public static void Mount()
    {
        if (ExtractMounted)
        {
            return;
        }

        ProjectDir = ProjectSettings.GlobalizePath("res://").TrimEnd('/');
        if (!string.IsNullOrEmpty(ProjectDir) && File.Exists(ProjectDir + "/project.godot"))
        {
            WorkspaceDir = Path.GetFullPath(ProjectDir + "/..");
        }
        else
        {
            string executableDir = Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
            string nextToExe = Path.Combine(executableDir, PackName);
            WorkspaceDir = File.Exists(nextToExe)
                ? executableDir
                : Path.GetFullPath(Path.Combine(executableDir, "..", "..", ".."));
        }

        if (DirAccess.DirExistsAbsolute("res://extract"))
        {
            ExtractMounted = true;
            return;
        }

        ExtractPck = Path.Combine(WorkspaceDir, PackName).Replace('\\', '/');
        ExtractMounted = File.Exists(ExtractPck) && ProjectSettings.LoadResourcePack(ExtractPck);
        string packState = !File.Exists(ExtractPck) ? "未找到" : ExtractMounted ? "已挂载" : "挂载失败";
        GD.Print($"[ASSET] 工程 {ProjectDir}");
        GD.Print($"[ASSET] {PackName} {packState}: {ExtractPck}");
        GD.Print($"[ASSET] 地图目录 {(DirAccess.DirExistsAbsolute(GmapDir) ? "已找到" : "未找到")}: {GmapDir}");
    }

    public static string RequireResources()
    {
        if (DirAccess.DirExistsAbsolute("res://extract"))
        {
            return null;
        }
        if (string.IsNullOrEmpty(ExtractPck) || !File.Exists(ExtractPck))
        {
            return $"缺少 {PackName}：{ExtractPck}";
        }
        if (!ExtractMounted)
        {
            return $"{PackName} 挂载失败：{ExtractPck}";
        }
        return null;
    }
}
