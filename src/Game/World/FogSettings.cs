using Godot;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;

namespace WorldEdit.World;

public readonly record struct FogSettings(FogStyle Style, Color Color, float Density,
    float Start, float End)
{
    public static readonly FogSettings None = new(FogStyle.NONE, new Color(0f, 0f, 0f, 1f),
        0f, 0f, 0f);

    public static FogSettings Current { get; private set; } = None;

    public static void SetCurrent(FogSettings config) => Current = config;

    public bool Enabled => Style != FogStyle.NONE;

    public Vector4 Params => new((int)Style, Start, End, Density);

    public void Apply(ShaderMaterial material)
    {
        if (material?.Shader == null) return;
        material.SetShaderParameter("fog_color", new Vector4(Color.R, Color.G, Color.B, 1f));
        material.SetShaderParameter("fog_params", Params);
    }

    public void ApplyTo(Node root)
    {
        if (root == null) return;
        if (root is MeshInstance3D rootMesh) ApplyMesh(rootMesh);
        foreach (Node child in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is MeshInstance3D mesh) ApplyMesh(mesh);
        }
        foreach (Node child in root.FindChildren("*", "GPUParticles3D", true, false))
        {
            if (child is GpuParticles3D { MaterialOverride: ShaderMaterial particleMaterial })
            {
                Apply(particleMaterial);
            }
        }
    }

    private void ApplyMesh(MeshInstance3D mesh)
    {
        if (mesh.MaterialOverride is ShaderMaterial overrideMaterial)
        {
            Apply(overrideMaterial);
            return;
        }
        for (int surface = 0; surface < mesh.GetSurfaceOverrideMaterialCount(); surface++)
        {
            if (mesh.GetSurfaceOverrideMaterial(surface) is ShaderMaterial material) Apply(material);
        }
    }

    public static FogSettings FromW3i(W3iInfo info)
    {
        if (info?.Environment == null || !info.Environment.UseTerrainFog) return None;

        byte[] bgra = info.Environment.FogColorBgra;
        if (bgra == null || bgra.Length < 4) return None;

        return new FogSettings(FogStyle.LINEAR,
            new Color(bgra[2] / 255f, bgra[1] / 255f, bgra[0] / 255f, bgra[3] / 255f),
            info.Environment.FogDensity, info.Environment.FogHeightStart,
            info.Environment.FogHeightEnd);
    }

    public string Describe() => Enabled
        ? $"{Style} {Start:0}/{End:0}，色 ({Color.R:0.00},{Color.G:0.00},{Color.B:0.00})"
        : "关（w3i useTerrainFog=0）";
}
