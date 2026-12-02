using Godot;
using System;
using System.Collections.Generic;
using OpenWC3.Tables;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit.Assets.Generated;

public static class War3Tables
{
    private static readonly Dictionary<string, SlkTable> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static SlkTable Get(string name)
    {
        if (Cache.TryGetValue(name, out SlkTable cached))
        {
            return cached;
        }

        SlkTable table = Load(name);
        Cache[name] = table;
        return table;
    }

    public static bool Has(string name) => TableRegistry.TryGet(name, out _);

    public static IReadOnlyList<string> Names() => TableRegistry.Instance.Names;

    private static SlkTable Load(string name)
    {
        if (!TableRegistry.TryGet(name, out BinaryTable source))
        {
            GD.PushError($"[TABLE] 二进制表里找不到 {name}");
            return SlkTable.FromRows(Array.Empty<string>(), Array.Empty<string[]>());
        }
        return SlkTable.FromBinary(source);
    }

    public static SlkTable Terrain() => Get("TerrainArtTerrain");

    public static SlkTable CliffTypes() => Get("TerrainArtCliffTypes");

    public static SlkTable Water() => Get("TerrainArtWater");

    public static SlkTable UnitData() => Get("UnitsUnitData");

    public static SlkTable UnitUI() => Get("UnitsunitUI");

    public static SlkTable ItemData() => Get("UnitsItemData");

    public static SlkTable Doodads() => Get("DoodadsDoodads");

    public static SlkTable DestructableData() => Get("UnitsDestructableData");

    public static SlkTable UnitBalance() => Get("UnitsUnitBalance");

    public static SlkTable UnitWeapons() => Get("UnitsUnitWeapons");

    public static SlkTable UnitAbilities() => Get("UnitsUnitAbilities");

    public static SlkTable AbilityData() => Get("UnitsAbilityData");

    public static SlkTable AbilityBuffData() => Get("UnitsAbilityBuffData");

    public static SlkTable UpgradeData() => Get("UnitsUpgradeData");

    public static SlkTable UnitMetaData() => Get("UnitsUnitMetaData");

    public static SlkTable AbilityMetaData() => Get("UnitsAbilityMetaData");

    public static SlkTable AbilityBuffMetaData() => Get("UnitsAbilityBuffMetaData");

    public static SlkTable DoodadMetaData() => Get("DoodadsDoodadMetaData");

    public static SlkTable DestructableMetaData() => Get("UnitsDestructableMetaData");

    public static SlkTable UpgradeMetaData() => Get("UnitsUpgradeMetaData");

    public static SlkTable UpgradeEffectMetaData() => Get("UnitsUpgradeEffectMetaData");
}
