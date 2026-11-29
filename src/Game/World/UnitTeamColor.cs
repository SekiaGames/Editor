using Godot;
using System;
using WorldEdit.Assets;
using WorldEditor.Game;

namespace WorldEdit.World;

public static class UnitTeamColor
{
    private static readonly Texture2D[] TeamTextures = new Texture2D[TeamColorStyle.SlotCount];
    private static readonly Texture2D[] GlowTextures = new Texture2D[TeamColorStyle.SlotCount];

    public static void Apply(Node3D root, int teamColorIndex)
    {
        if (root == null || teamColorIndex < 0)
        {
            return;
        }

        TeamColorStyle.Paint(root, ColorOf(teamColorIndex), teamColorIndex, TeamTexture, GlowTexture);
    }

    public static Color ColorOf(int teamColorIndex)
    {
        Image image = TeamTexture(teamColorIndex)?.GetImage();
        if (image == null)
        {
            return Colors.White;
        }

        if (image.IsCompressed())
        {
            image.Decompress();
        }
        return image.GetPixel(0, 0);
    }

    private static Texture2D TeamTexture(int index)
        => TeamTextures[TeamColorStyle.Slot(index)] ??= Load(TeamColorStyle.TeamColorPath(index));

    private static Texture2D GlowTexture(int index)
        => GlowTextures[TeamColorStyle.Slot(index)] ??= Load(TeamColorStyle.TeamGlowPath(index));

    private static Texture2D Load(string relative)
    {
        string path = ModelLibrary.FindImage(relative);
        return path == null ? null : GD.Load<Texture2D>(path);
    }
}