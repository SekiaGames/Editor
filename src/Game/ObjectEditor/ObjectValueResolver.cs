using System;
using System.Collections.Generic;
using System.Globalization;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.ObjectEditor;

public sealed class ObjectValueResolver
{
    private readonly MapDocument _document;
    private readonly Dictionary<ObjectCategory, Dictionary<string, string>> _profiles = new();
    private WtsDocument _wts;

    public ObjectValueResolver(MapDocument document, ObjectIdIndex index)
    {
        _document = document;
        Index = index;
    }

    public ObjectIdIndex Index { get; }

    public string DataValue(ObjectCategory category, string id, string slkName, string column)
    {
        SlkTable table = Table(slkName);
        if (table == null || string.IsNullOrEmpty(id) || !table.HasColumn(column))
        {
            return "";
        }
        int row = FindRow(table, slkName, id);
        return row < 0 ? "" : table.Get(row, column) ?? "";
    }

    public int DataInt(ObjectCategory category, string id, string slkName, string column, int fallback = 0)
    {
        string value = DataValue(category, id, slkName, column);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : fallback;
    }

    public string BaseValue(ObjectCategory category, string id, ObjectField field)
    {
        string baseId = Index.ResolveBaseId(id);
        if (string.Equals(field.Slk, "Profile", StringComparison.OrdinalIgnoreCase))
        {
            return ProfileValue(category, baseId, field.Column);
        }
        return DataValue(category, baseId, field.Slk, field.Column);
    }

    public string EffectiveValue(ObjectCategory category, string id, ObjectField field)
    {
        W3xObjectModification modification = Modification(category, id, field);
        if (modification != null)
        {
            return ModificationText(modification);
        }
        return BaseValue(category, id, field);
    }

    public string DisplayValue(ObjectCategory category, string id, ObjectField field)
    {
        string value = EffectiveValue(category, id, field);
        return Display(value);
    }

    public W3xObjectModification Modification(ObjectCategory category, string id, ObjectField field)
    {
        W3xObjectData data = Index.Data(category);
        W3xObjectDefinition definition = data?.Find(id);
        return definition?.Find(field.MetaId, field.Level, field.DataPointer);
    }

    public static string ModificationText(W3xObjectModification modification)
    {
        return modification.Type switch
        {
            3 => modification.TextValue,
            1 or 2 => modification.RealValue.ToString("R", CultureInfo.InvariantCulture),
            _ => modification.IntegerValue.ToString(CultureInfo.InvariantCulture),
        };
    }

    public string Display(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return "";
        }
        string value = ResolveTrigStr(raw);
        if (value.StartsWith("WESTRING_", StringComparison.OrdinalIgnoreCase))
        {
            value = ObjectFieldSchema.Localize(value);
        }
        return value.Replace("|n", "\n", StringComparison.OrdinalIgnoreCase);
    }

    public string ResolveTrigStr(string raw)
    {
        if (string.IsNullOrEmpty(raw) || !raw.StartsWith("TRIGSTR_", StringComparison.OrdinalIgnoreCase))
        {
            return raw;
        }
        int id = W3iInfo.ExtractStringId(raw);
        if (id < 0)
        {
            return raw;
        }
        _wts ??= LoadWts();
        return _wts?.Get(id) ?? raw;
    }

    public string ProfileValue(ObjectCategory category, string baseId, string field)
    {
        if (string.IsNullOrEmpty(baseId) || string.IsNullOrEmpty(field))
        {
            return "";
        }
        Dictionary<string, string> profile = Profiles(category);
        string key = baseId + "." + field;
        if (profile.TryGetValue(key, out string value))
        {
            return value;
        }
        if (field.Length > 1 && field[^1] == '1'
            && profile.TryGetValue(baseId + "." + field[..^1], out value))
        {
            return value;
        }
        if (string.Equals(field, "EditorName", StringComparison.OrdinalIgnoreCase))
        {
            if (profile.TryGetValue(baseId + ".Bufftip", out value))
            {
                return value;
            }
        }
        return "";
    }

    public SlkTable Table(string slkName)
    {
        return slkName switch
        {
            "UnitData" => War3Tables.UnitData(),
            "UnitBalance" => War3Tables.UnitBalance(),
            "UnitUI" => War3Tables.UnitUI(),
            "UnitWeapons" => War3Tables.UnitWeapons(),
            "UnitAbilities" => War3Tables.UnitAbilities(),
            "ItemData" => War3Tables.ItemData(),
            "AbilityData" => War3Tables.AbilityData(),
            "AbilityBuffData" => War3Tables.AbilityBuffData(),
            "DoodadsDoodads" or "DoodadData" => War3Tables.Doodads(),
            "DestructableData" => War3Tables.DestructableData(),
            "UpgradeData" => War3Tables.UpgradeData(),
            _ => null,
        };
    }

    public int FindRow(SlkTable table, string slkName, string id)
    {
        string column = slkName switch
        {
            "UnitData" => "unitID",
            "UnitBalance" => "unitBalanceID",
            "UnitUI" => "unitUIID",
            "UnitWeapons" => "unitWeapID",
            "UnitAbilities" => "unitAbilID",
            "ItemData" => "itemID",
            "DoodadsDoodads" or "DoodadData" => "doodID",
            "DestructableData" => "DestructableID",
            "UpgradeData" => "upgradeid",
            _ => null,
        };

        if (column != null)
        {
            int row = table.FindRow(column, id);
            if (row >= 0)
            {
                return row;
            }
        }
        if (slkName is "AbilityData" or "AbilityBuffData")
        {
            int row = table.FindRow("alias", id);
            return row >= 0 ? row : table.FindRow("code", id);
        }
        return -1;
    }

    private Dictionary<string, string> Profiles(ObjectCategory category)
    {
        if (_profiles.TryGetValue(category, out Dictionary<string, string> cached))
        {
            return cached;
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool ability = category is ObjectCategory.Ability or ObjectCategory.Buff;
        bool item = category == ObjectCategory.Item;
        bool upgrade = category == ObjectCategory.Upgrade;
        foreach (string name in War3Texts.Names())
        {
            if (!name.StartsWith("Units", StringComparison.Ordinal))
            {
                continue;
            }
            bool wanted = ability
                ? name.Contains("AbilityStrings", StringComparison.Ordinal) || name.Contains("AbilityFunc", StringComparison.Ordinal)
                : item
                    ? name.Contains("ItemStrings", StringComparison.Ordinal) || name.Contains("ItemFunc", StringComparison.Ordinal)
                    : upgrade
                        ? name.Contains("UpgradeStrings", StringComparison.Ordinal) || name.Contains("UpgradeFunc", StringComparison.Ordinal)
                        : name.Contains("UnitStrings", StringComparison.Ordinal) || name.Contains("UnitFunc", StringComparison.Ordinal);
            if (!wanted)
            {
                continue;
            }

            foreach (KeyValuePair<string, string> pair in War3Texts.Get(name))
            {
                map.TryAdd(pair.Key, pair.Value);
            }
        }
        _profiles[category] = map;
        return map;
    }

    private WtsDocument LoadWts()
    {
        byte[] data = _document.Find("war3map.wts");
        if (data == null)
        {
            return null;
        }
        try
        {
            return WtsDocument.Parse(data);
        }
        catch
        {
            return null;
        }
    }
}