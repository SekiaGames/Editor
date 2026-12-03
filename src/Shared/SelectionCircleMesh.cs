using Godot;
using System;

namespace WorldEditor.Game;

public static class SelectionCircleMesh
{
    public const string TextureName = @"ReplaceableTextures\Selection\SelectionCircleMed";
    public const string TextureExtension = ".blp";
    public const string ShaderPath = "res://assets/shaders/shadow_map.gdshader";
    public const int Steps = 8;
    public const float SplatOffset = 1f;
    public const float DefaultBaseZ = 16f;

    public static readonly Color Friend = new(0.2f, 1f, 0.25f);
    public static readonly Color Enemy = new(1f, 0.15f, 0.15f);
    public static readonly float GroundBias = SplatOffset + BaseZ;

    public static float BaseZ => GeneratedTexts.TryGet(
        "UnitsMiscData", "Misc.SelectionCircleBaseZ", out string value)
        ? float.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float parsed) ? parsed : DefaultBaseZ : DefaultBaseZ;

    public static Color ColorFor(bool enemy) => enemy ? Enemy : Friend;

    public static void Append(ImmediateMesh mesh, Vector3 center, float radius, Color color,
        Func<float, float, float> heightAt)
    {
        float span = radius * 2f;
        float step = span / Steps;
        float left = center.X - radius;
        float top = center.Z - radius;
        for (int row = 0; row < Steps; row++)
        {
            float z0 = top + row * step;
            float z1 = z0 + step;
            for (int column = 0; column < Steps; column++)
            {
                float x0 = left + column * step;
                float x1 = x0 + step;
                var uv00 = new Vector2((x0 - left) / span, (z0 - top) / span);
                var uv11 = new Vector2((x1 - left) / span, (z1 - top) / span);
                var uv10 = new Vector2((x1 - left) / span, (z0 - top) / span);
                var uv01 = new Vector2((x0 - left) / span, (z1 - top) / span);
                AddVertex(mesh, x0, z0, uv00, color, heightAt);
                AddVertex(mesh, x1, z1, uv11, color, heightAt);
                AddVertex(mesh, x1, z0, uv10, color, heightAt);
                AddVertex(mesh, x0, z0, uv00, color, heightAt);
                AddVertex(mesh, x0, z1, uv01, color, heightAt);
                AddVertex(mesh, x1, z1, uv11, color, heightAt);
            }
        }
    }

    private static void AddVertex(ImmediateMesh mesh, float x, float z, Vector2 uv, Color color,
        Func<float, float, float> heightAt)
    {
        mesh.SurfaceSetColor(color);
        mesh.SurfaceSetUV(uv);
        mesh.SurfaceAddVertex(new Vector3(x, heightAt(x, z) + GroundBias, z));
    }
}