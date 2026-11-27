using Godot;
using System;
using WorldEdit.Core.Formats.Slk;
using System.Collections.Generic;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;

namespace WorldEdit.World;

public sealed class War3TerrainConfig
{
    public sealed record GroundType(string TexturePath, string Name);

    public sealed record CliffType(string TexturePath, string CliffModelDirectory,
        string RampModelDirectory, string GroundTile, string UpperTile);

    public const string DefaultBlightPath = "TerrainArt/Blight/Ashen_Blight.blp";

    private readonly Dictionary<string, GroundType> _ground = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CliffType> _cliffs = new(StringComparer.OrdinalIgnoreCase);
    private War3WaterConfig _water;

    public static War3TerrainConfig Current { get; private set; }

    public static void SetCurrent(War3TerrainConfig config) => Current = config;

    public char Tileset { get; private init; }

    public string BlightTexturePath { get; private init; } = DefaultBlightPath;

    public int GroundCount => _ground.Count;

    public int CliffCount => _cliffs.Count;

    public static War3TerrainConfig Load(W3eTerrain terrain)
    {
        var config = new War3TerrainConfig
        {
            Tileset = terrain?.Tileset ?? 'A',
            BlightTexturePath = BlightPathFor(terrain?.Tileset ?? 'A'),
        };
        config.ReadGround(War3Tables.Terrain());
        config.ReadCliffs(War3Tables.CliffTypes());
        GD.Print($"[TERRAIN] 地表 {config.GroundCount} 种，悬崖 {config.CliffCount} 种，"
            + $"腐地 {config.BlightTexturePath}");
        return config;
    }

    private void ReadGround(SlkTable table)
    {
        foreach (int row in table.DataRows)
        {
            string id = table.Get(row, "tileID");
            if (string.IsNullOrWhiteSpace(id) || _ground.ContainsKey(id)) continue;
            _ground[id] = new GroundType(BlpPath(table.Get(row, "dir"), table.Get(row, "file")),
                table.Get(row, "comment") ?? id);
        }
    }

    private void ReadCliffs(SlkTable table)
    {
        foreach (int row in table.DataRows)
        {
            string id = table.Get(row, "cliffID");
            if (string.IsNullOrWhiteSpace(id) || _cliffs.ContainsKey(id)) continue;
            string ground = table.Get(row, "groundTile");
            string upper = table.Get(row, "upperTile");
            _cliffs[id] = new CliffType(
                BlpPath(table.Get(row, "texDir"), table.Get(row, "texFile")),
                Trim(table.Get(row, "cliffModelDir")),
                Trim(table.Get(row, "rampModelDir")),
                string.IsNullOrWhiteSpace(ground) ? null : ground,
                string.IsNullOrWhiteSpace(upper) || upper.StartsWith('_') ? ground : upper);
        }
    }

    public GroundType Ground(string tileId)
        => tileId != null && _ground.TryGetValue(tileId, out GroundType type) ? type : null;

    public CliffType Cliff(string cliffId)
        => cliffId != null && _cliffs.TryGetValue(cliffId, out CliffType type) ? type : null;

    public War3WaterConfig WaterFor(char tileset, Color baseColor)
    {
        War3WaterConfig water = tileset == Tileset
            ? _water ??= War3WaterConfig.Load(Tileset)
            : War3WaterConfig.Load(tileset);
        if (water == null || baseColor == Colors.White) return water;
        return water.WithBaseColor(baseColor);
    }

    public static string BlightPathFor(char tileset)
    {
        if (!War3Texts.TryGet("UIWorldEditData", "TileSets." + char.ToUpperInvariant(tileset),
            out string line)) return DefaultBlightPath;
        string[] parts = line.Split(',');
        if (parts.Length < 2) return DefaultBlightPath;
        string path = parts[1].Trim().Replace('\\', '/');
        if (path.Length == 0) return DefaultBlightPath;
        return path.EndsWith(".blp", StringComparison.OrdinalIgnoreCase) ? path : path + ".blp";
    }

    private static string BlpPath(string directory, string file)
    {
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(file)) return null;
        return directory.Replace('\\', '/').TrimEnd('/') + "/" + file + ".blp";
    }

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
