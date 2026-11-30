using System;
using WorldEdit.Assets.Generated;

namespace WorldEdit.Assets;

public static class UnitAnimationProperties
{
    private static readonly string[] Tables =
    {
        "UnitsHumanUnitFunc",
        "UnitsOrcUnitFunc",
        "UnitsUndeadUnitFunc",
        "UnitsNightElfUnitFunc",
        "UnitsNeutralUnitFunc",
        "UnitsCampaignUnitFunc",
    };

    public static string[] Tags(string unitId)
    {
        if (string.IsNullOrEmpty(unitId))
        {
            return Array.Empty<string>();
        }
        foreach (string table in Tables)
        {
            if (!War3Texts.TryGet(table, unitId + ".Animprops", out string value) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }
            return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        return Array.Empty<string>();
    }
}
