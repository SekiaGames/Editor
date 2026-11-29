using Godot;
using System;
using System.Globalization;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit.Assets;

public static class UnitPlacementStyle
{
    private const float FallbackScale = 1f;
    private const float FallbackSelectionScaleFactor = 72f;

    public static float SelectionDiameter(string id, bool isItem)
    {
        SlkTable table = StyleTable(isItem);
        int row = table.FindRow(StyleKey(isItem), id);
        float scale = row < 0 ? FallbackScale : table.GetFloat(row, "scale", FallbackScale);
        return scale * SelectionScaleFactor;
    }

    public static int TeamColor(string id, bool isItem)
    {
        SlkTable table = StyleTable(isItem);
        int row = table.FindRow(StyleKey(isItem), id);
        return row < 0 ? -1 : table.GetInt(row, "teamColor", -1);
    }

    private static SlkTable StyleTable(bool isItem) => isItem ? War3Tables.ItemData() : War3Tables.UnitUI();

    private static string StyleKey(bool isItem) => isItem ? "itemID" : "unitUIID";

    private static float SelectionScaleFactor
        => War3Texts.TryGet("UIMiscData", "SelectionCircle.ScaleFactor", out string value)
            && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                ? parsed
                : FallbackSelectionScaleFactor;
}