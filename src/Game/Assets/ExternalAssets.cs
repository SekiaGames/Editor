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
    public static string ExtractPack { get; private set; }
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

        ExtractPack = string.IsNullOrEmpty(ProjectDir)
            ? Path.Combine(WorkspaceDir ?? "", PackName)
            : Path.Combine(ProjectDir, ".godot", PackName);
        ExtractPack = ExtractPack.Replace('\\', '/');

        if (DirAccess.DirExistsAbsolute("res://extract"))
        {
            ExtractMounted = true;
            string source = File.Exists(ExtractPack) ? "已就绪" : "未生成";
            GD.Print($"[ASSET] 工程 {ProjectDir}，工作区 {WorkspaceDir}");
            GD.Print($"[ASSET] res://extract 直接读取，打包缓存 {source}: {ExtractPack}");
            GD.Print($"[ASSET] 地图目录 {(DirAccess.DirExistsAbsolute(GmapDir) ? "已找到" : "未找到")}: {GmapDir}");
            return;
        }

        ExtractMounted = File.Exists(ExtractPack) && ProjectSettings.LoadResourcePack(ExtractPack);
        string packState = !File.Exists(ExtractPack) ? "未找到" : ExtractMounted ? "已挂载" : "挂载失败";
        string mode = string.IsNullOrEmpty(ProjectDir) ? "打包" : $"工程 {ProjectDir}";
        GD.Print($"[ASSET] {mode}，工作区 {WorkspaceDir}");
        GD.Print($"[ASSET] {PackName} {packState}: {ExtractPack}");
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
        if (string.IsNullOrEmpty(ExtractPack) || !File.Exists(ExtractPack))
        {
            return $"缺少 {PackName}：{ExtractPack}（先跑 extract.command 生成）";
        }
        if (!ExtractMounted)
        {
            return $"{PackName} 挂载失败：{ExtractPack}";
        }
        return null;
    }
}
