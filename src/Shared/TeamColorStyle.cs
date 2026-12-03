using Godot;
using System;

namespace WorldEditor.Game;

public static class TeamColorStyle
{
    public const int SlotCount = 28;

    public const string TeamColorPathFormat = @"ReplaceableTextures\TeamColor\TeamColor{0:00}.png";
    public const string TeamGlowPathFormat = @"ReplaceableTextures\TeamGlow\TeamGlow{0:00}.png";
    public const string TeamColorDirectory = "TeamColor/";
    public const string TeamGlowDirectory = "TeamGlow/";

    public static int Slot(int index) => Math.Clamp(index, 0, SlotCount - 1);

    public static string TeamColorPath(int index) => string.Format(TeamColorPathFormat, Slot(index));

    public static string TeamGlowPath(int index) => string.Format(TeamGlowPathFormat, Slot(index));

    public static string TeamColorFileName(int index) => $"TeamColor{Slot(index):00}.png";

    public static int IndexFor(int player, int customTeamColor, int typeTeamColor)
    {
        if (customTeamColor >= 0) return customTeamColor;
        return typeTeamColor >= 0 ? typeTeamColor : player;
    }

    public static void Paint(Node3D root, Color color, int teamColorIndex,
        Func<int, Texture2D> teamColorTexture, Func<int, Texture2D> teamGlowTexture)
    {
        if (root == null) return;

        foreach (Node node in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D mesh || mesh.Mesh == null) continue;

            for (int surface = 0; surface < Math.Min(mesh.Mesh.GetSurfaceCount(), mesh.GetSurfaceOverrideMaterialCount()); surface++)
            {
                Material material = mesh.MaterialOverride
                    ?? mesh.GetSurfaceOverrideMaterial(surface)
                    ?? mesh.Mesh.SurfaceGetMaterial(surface);
                if (material is not ShaderMaterial shader) continue;
                bool team = shader.GetShaderParameter("use_team_color").AsBool();
                Texture2D glow = teamColorIndex >= 0 ? TeamGlow(teamGlowTexture, teamColorIndex, shader) : null;
                if (!team && glow == null) continue;

                ShaderMaterial copy = (ShaderMaterial)shader.Duplicate();
                if (team) copy.SetShaderParameter("team_color", color);
                if (glow != null) copy.SetShaderParameter("base_texture", glow);

                if (mesh.MaterialOverride != null && mesh.MaterialOverride == material)
                {
                    mesh.MaterialOverride = copy;
                }
                else
                {
                    mesh.SetSurfaceOverrideMaterial(surface, copy);
                }
            }
        }

        if (teamColorIndex < 0) return;
        Texture2D teamTexture = teamColorTexture?.Invoke(teamColorIndex);
        if (teamTexture == null) return;
        string fileName = TeamColorFileName(teamColorIndex);
        foreach (Node node in root.FindChildren("*", "GPUParticles3D", true, false))
        {
            if (node is not GpuParticles3D particles
                || particles.MaterialOverride is not ShaderMaterial particleMaterial) continue;
            Texture2D texture = particleMaterial.GetShaderParameter("particle_texture").As<Texture2D>();
            if (!IsUnderDirectory(texture, TeamColorDirectory)) continue;
            if (texture.ResourcePath.EndsWith(fileName, StringComparison.OrdinalIgnoreCase)) continue;
            ShaderMaterial copy = (ShaderMaterial)particleMaterial.Duplicate();
            copy.SetShaderParameter("particle_texture", teamTexture);
            particles.MaterialOverride = copy;
        }
    }

    public static bool IsTeamGlow(ShaderMaterial material)
        => IsUnderDirectory(material.GetShaderParameter("base_texture").As<Texture2D>(), TeamGlowDirectory);

    private static Texture2D TeamGlow(Func<int, Texture2D> teamGlowTexture, int teamColorIndex, ShaderMaterial shader)
        => teamGlowTexture != null && IsTeamGlow(shader) ? teamGlowTexture(teamColorIndex) : null;

    private static bool IsUnderDirectory(Texture2D texture, string directory)
        => texture?.ResourcePath?.Contains(directory, StringComparison.OrdinalIgnoreCase) == true;
}