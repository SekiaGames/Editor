using System.Collections.Generic;
using OpenWC3.Tables;

namespace WorldEdit.Core.Map;

public static class GmapTableHeaders
{
    public static readonly string[] TrackedTables =
    {
        "TerrainArtTerrain",
        "TerrainArtCliffTypes",
        "TerrainArtWater",
        "UnitsUnitData",
        "UnitsunitUI",
        "UnitsItemData",
        "UnitsDestructableData",
        "DoodadsDoodads",
        "UnitsUnitBalance",
        "UnitsUnitWeapons",
        "UnitsUnitAbilities",
        "UnitsAbilityData",
        "UnitsAbilityBuffData",
        "UnitsUpgradeData",
        "UnitsUnitMetaData",
        "UnitsAbilityMetaData",
        "UnitsAbilityBuffMetaData",
        "DoodadsDoodadMetaData",
        "UnitsDestructableMetaData",
        "UnitsUpgradeMetaData",
        "UnitsUpgradeEffectMetaData",
        "UIWorldEditData",
        "UIWorldEditStrings",
        "UIWorldEditGameStrings",
        "UIUnitEditorData",
        "UIMiscData",
        "UnitsItemStrings",
        "UnitsItemFunc",
        "UnitsCommandStrings",
        "UnitsCommandFunc",
        "UnitsCampaignUnitStrings",
        "UnitsCampaignUnitFunc",
        "UnitsHumanUnitStrings",
        "UnitsHumanUnitFunc",
        "UnitsOrcUnitStrings",
        "UnitsOrcUnitFunc",
        "UnitsUndeadUnitStrings",
        "UnitsUndeadUnitFunc",
        "UnitsNightElfUnitStrings",
        "UnitsNightElfUnitFunc",
        "UnitsNeutralUnitStrings",
        "UnitsNeutralUnitFunc",
    };

    public static byte[] Build()
    {
        var tables = new List<BinaryTable>(TrackedTables.Length);
        foreach (string name in TrackedTables)
        {
            if (WorldEdit.Assets.TableRegistry.TryGet(name, out BinaryTable table))
            {
                tables.Add(table);
            }
        }
        return MapTableManifest.Write(tables);
    }
}
