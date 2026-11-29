namespace WorldEdit.Edit;

public enum TerrainBrushShape
{
    Circle,
    Square,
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
    public bool ApplyHeight { get; set; }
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

    public int Extent => System.Math.Max(1, Size);

    public float RadiusCells => System.Math.Max(1, Size);

    public bool Contains(int dx, int dy) => Contains(Shape, Size, dx, dy);

    public static bool Contains(TerrainBrushShape shape, int size, int dx, int dy)
    {
        int extent = System.Math.Max(1, size);
        if (extent == 1)
        {
            return dx == 0 && dy == 0;
        }
        if (shape == TerrainBrushShape.Square)
        {
            return dx >= -extent && dx <= extent - 1 && dy >= -extent && dy <= extent - 1;
        }
        return dx * dx + dy * dy <= extent * extent;
    }
}