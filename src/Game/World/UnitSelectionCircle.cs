using Godot;
using WorldEdit.Assets;
using WorldEdit.Core.Formats.W3x;
using WorldEditor.Game;

namespace WorldEdit.World;

public sealed partial class UnitSelectionCircle : MeshInstance3D
{
    private ImmediateMesh _mesh;
    private ShaderMaterial _material;
    private Texture2D _circleTexture;

    public override void _Ready()
    {
        CastShadow = ShadowCastingSetting.Off;
    }

    public void Show(W3eTerrain terrain, Vector3 center, float radius, Color color)
    {
        EnsureReady();
        _mesh.ClearSurfaces();
        Visible = false;
        if (terrain == null || radius <= 0f || _circleTexture == null)
        {
            return;
        }

        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, _material);
        SelectionCircleMesh.Append(_mesh, center, radius, color,
            (x, z) => MapWorldBuilder.SurfaceHeightAt(terrain, x, z));
        _mesh.SurfaceEnd();
        Visible = true;
    }

    public void Hide()
    {
        if (_mesh != null)
        {
            _mesh.ClearSurfaces();
        }
        Visible = false;
    }

    private void EnsureReady()
    {
        if (_mesh != null)
        {
            return;
        }

        _mesh = new ImmediateMesh();
        Mesh = _mesh;
        string texturePath = ModelLibrary.FindImage(SelectionCircleMesh.TextureName);
        _circleTexture = texturePath == null ? null : GD.Load<Texture2D>(texturePath);
        _material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(SelectionCircleMesh.ShaderPath),
        };
        _material.SetShaderParameter("decal_texture", _circleTexture);
    }
}