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
            WorkspaceDir = ResolvePackagedWorkspace();
        }
        Core.Tools.CliPath.Workspace = WorkspaceDir;

        if (DirAccess.DirExistsAbsolute("res://extract"))
        {
            ExtractMounted = true;
            return;
        }

        ExtractPck = Path.Combine(WorkspaceDir, PackName).Replace('\\', '/');
        ExtractMounted = File.Exists(ExtractPck) && ProjectSettings.LoadResourcePack(ExtractPck);
        string packState = !File.Exists(ExtractPck) ? "未找到" : ExtractMounted ? "已挂载" : "挂载失败";
        string mode = string.IsNullOrEmpty(ProjectDir) ? "打包" : $"工程 {ProjectDir}";
        GD.Print($"[ASSET] {mode}，工作区 {WorkspaceDir}");
        GD.Print($"[ASSET] {PackName} {packState}: {ExtractPck}");
        GD.Print($"[ASSET] 地图目录 {(DirAccess.DirExistsAbsolute(GmapDir) ? "已找到" : "未找到")}: {GmapDir}");
    }

    private static string ResolvePackagedWorkspace()
    {
        string executableDir = Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string besideExe = Path.Combine(executableDir, PackName);
        if (File.Exists(besideExe))
        {
            return executableDir;
        }

        string besideBundle = Path.GetFullPath(Path.Combine(executableDir, "..", "..", ".."));
        if (File.Exists(Path.Combine(besideBundle, PackName)))
        {
            return besideBundle;
        }

        GD.PushWarning($"[ASSET] 可执行文件同目录和 .app 同级都没有 {PackName}，按 .app 同级继续");
        return besideBundle;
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
