namespace WorldEdit.Edit;

public enum TerrainBrushShape
{
    Circle,
    Square,
    Diamond,
}

public enum TerrainHeightMode
{
    Raise,
    Lower,
    Ripple,
    Plateau,
    Smooth,
}

public enum TerrainCliffMode
{
    LowerTwo,
    LowerOne,
    Level,
    RaiseOne,
    RaiseTwo,
    DeepWater,
    ShallowWater,
    Ramp,
}

public sealed class TerrainBrushSettings
{
    public bool ApplyTexture { get; set; } = true;
    public bool ApplyHeight { get; set; } = true;
    public bool ApplyCliff { get; set; }
    public bool ApplyBlight { get; set; }

    public TerrainBrushShape Shape { get; set; } = TerrainBrushShape.Circle;
    public int Size { get; set; } = 5;
    public string GroundTileId { get; set; }
    public int CliffIndex { get; set; }
    public TerrainHeightMode HeightMode { get; set; } = TerrainHeightMode.Raise;
    public TerrainCliffMode CliffMode { get; set; } = TerrainCliffMode.Level;

    public bool EnforceWaterHeightLimit { get; set; } = true;
    public bool CliffPathing { get; set; } = true;
    public bool TilePathing { get; set; } = true;
    public bool WaterPathing { get; set; } = true;
    public bool UpdateDoodadZ { get; set; } = true;

    public float RadiusCells => Size * 0.5f;

    public bool Contains(int dx, int dy)
    {
        float half = RadiusCells;
        return Shape switch
        {
            TerrainBrushShape.Square => System.Math.Abs(dx) <= half && System.Math.Abs(dy) <= half,
            TerrainBrushShape.Diamond => System.Math.Abs(dx) + System.Math.Abs(dy) <= half,
            _ => dx * dx + dy * dy <= half * half,
        };
    }
}