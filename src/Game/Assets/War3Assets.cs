using Godot;
using System;

namespace WorldEdit.Assets;

public static class War3Assets
{
    public const string ConvertedRoot = "res://extract/";

    public static bool Exists(string relative)
    {
        return ConvertedPath(relative) != null;
    }

    public static string ConvertedPath(string relative)
    {
        return ModelLibrary.FindImage(relative);
    }

    public static Image LoadImageOrNull(string relative)
    {
        if (string.IsNullOrEmpty(relative))
        {
            return null;
        }
        string path = ConvertedPath(relative);
        if (path == null)
        {
            return null;
        }
        Texture2D texture = ResourceLoader.Load<Texture2D>(path);
        Image image = texture?.GetImage();
        if (image == null)
        {
            return null;
        }
        if (image.IsCompressed())
        {
            image.Decompress();
        }
        image.Convert(Image.Format.Rgba8);
        return image;
    }

    public static Image LoadImage(string relative)
    {
        string path = ConvertedPath(relative);
        if (path == null)
        {
            throw new System.IO.FileNotFoundException($"资源不存在: {relative}");
        }

        Texture2D texture = ResourceLoader.Load<Texture2D>(path);
        Image image = texture?.GetImage();
        if (image == null)
        {
            throw new InvalidOperationException($"贴图加载失败: {path}");
        }
        if (image.IsCompressed())
        {
            image.Decompress();
        }
        image.Convert(Image.Format.Rgba8);
        return image;
    }
}
