using Godot;
using System;

namespace WorldEdit.Core.Tools;

internal static class CliPath
{
    public static string Workspace { get; set; }

    private static string Base
    {
        get
        {
            if (!string.IsNullOrEmpty(Workspace))
            {
                return Workspace;
            }
            return ProjectSettings.GlobalizePath("res://");
        }
    }

    public static string Resolve(string path)
    {
        if (System.IO.Path.IsPathRooted(path))
        {
            return path;
        }

        string direct = System.IO.Path.GetFullPath(path);
        if (System.IO.File.Exists(direct) || System.IO.Directory.Exists(direct))
        {
            return direct;
        }

        string workspace = Base;
        string inWorkspace = System.IO.Path.GetFullPath(System.IO.Path.Combine(workspace, path));
        if (System.IO.File.Exists(inWorkspace) || System.IO.Directory.Exists(inWorkspace))
        {
            return inWorkspace;
        }

        string inProject = System.IO.Path.GetFullPath(
            System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), path));
        if (System.IO.File.Exists(inProject) || System.IO.Directory.Exists(inProject))
        {
            return inProject;
        }
        return direct;
    }

    public static string ResolveOutput(string path)
    {
        if (System.IO.Path.IsPathRooted(path))
        {
            return path;
        }
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(Base, path));
    }

    public static void EnsureDirectory(string filePath)
    {
        DirAccess.MakeDirRecursiveAbsolute(System.IO.Path.GetDirectoryName(filePath));
    }
}
