using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Core.Formats.Slk;
using GeneratedSlk = WorldEditor.Game.Generated.SlkTables;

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

    public static bool Has(string name) => GeneratedSlk.All.ContainsKey(name);

    public static IReadOnlyList<string> Names()
    {
        var names = new List<string>(GeneratedSlk.All.Keys);
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    private static SlkTable Load(string name)
    {
        string key = name;
        if (!GeneratedSlk.All.ContainsKey(key))
        {
            string match = null;
            foreach (string candidate in GeneratedSlk.All.Keys)
            {
                if (!candidate.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                match = candidate;
                break;
            }
            if (match == null)
            {
                GD.PushError($"[TABLE] 生成的表里找不到 {name}");
                return SlkTable.FromRows(Array.Empty<string>(), Array.Empty<string[]>());
            }
            key = match;
        }

        var source = GeneratedSlk.All[key];
        var rows = new List<string[]>(source.Rows.Length);
        foreach (string row in source.Rows)
        {
            rows.Add(row.Length == 0 ? Array.Empty<string>() : row.Split('\t'));
        }
        return SlkTable.FromRows(source.Columns, rows.ToArray());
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
