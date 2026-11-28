using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit.ObjectEditor;

public static class ObjectFieldSchema
{
    private static readonly Dictionary<string, string> CategoryLabels = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<(string Key, string Label)>> EnumSections = new(StringComparer.OrdinalIgnoreCase);

    public static List<ObjectField> Build(ObjectCategory category, string id, ObjectValueResolver resolver)
    {
        SlkTable meta = MetaTable(category);
        var fields = new List<ObjectField>();
        if (meta == null)
        {
            return fields;
        }

        string baseId = resolver.Index.ResolveBaseId(id);
        string aliasCode = category is ObjectCategory.Ability or ObjectCategory.Buff
            ? resolver.DataValue(category, baseId, "AbilityData", "code")
            : "";
        bool hasRepeat = meta.HasColumn("repeat");
        bool hasAppendIndex = meta.HasColumn("appendindex");
        bool hasData = meta.HasColumn("data");
        bool hasUseSpecific = meta.HasColumn("usespecific");
        bool hasNotSpecific = meta.HasColumn("notspecific");

        foreach (int row in meta.DataRows)
        {
            string metaId = (meta.Get(row, "ID") ?? meta.Get(row, "id") ?? "").Trim();
            string fieldName = (meta.Get(row, "field") ?? "").Trim();
            if (metaId.Length == 0 || fieldName.Length == 0)
            {
                continue;
            }

            if (category == ObjectCategory.Unit)
            {
                bool unitField = meta.GetInt(row, "useunit") != 0;
                bool heroField = meta.GetInt(row, "usehero") != 0;
                bool buildingField = meta.GetInt(row, "usebuilding") != 0;
                if (!unitField && !heroField && !buildingField)
                {
                    continue;
                }
            }
            else if (category == ObjectCategory.Item && meta.GetInt(row, "useitem") == 0)
            {
                continue;
            }
            if (hasUseSpecific)
            {
                string specific = meta.Get(row, "usespecific") ?? "";
                if (specific.Length > 0
                    && !specific.Contains(baseId, StringComparison.OrdinalIgnoreCase)
                    && (aliasCode.Length == 0 || !specific.Contains(aliasCode, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
            }
            if (hasNotSpecific)
            {
                string notSpecific = meta.Get(row, "notspecific") ?? "";
                if (notSpecific.Length > 0
                    && notSpecific.Contains(baseId, StringComparison.OrdinalIgnoreCase)
                    && aliasCode.Length > 0
                    && notSpecific.Contains(aliasCode, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            string column = fieldName.ToLowerInvariant();
            int data = hasData ? meta.GetInt(row, "data") : 0;
            if (data > 0)
            {
                column += (char)('a' + data - 1);
            }

            string slk = (meta.Get(row, "slk") ?? "").Trim();
            string type = (meta.Get(row, "type") ?? "string").Trim();
            string categoryKey = (meta.Get(row, "category") ?? "").Trim();
            string displayName = Localize((meta.Get(row, "displayname") ?? "").Trim());
            if (displayName.Length == 0)
            {
                displayName = column;
            }
            string categoryName = CategoryLabel(categoryKey);
            int repeat = hasRepeat ? meta.GetInt(row, "repeat") : 0;
            if (repeat > 0)
            {
                int iterations = RepeatCount(resolver, category, baseId, id, meta, slk);
                bool appendIndex = hasAppendIndex && meta.GetInt(row, "appendindex") > 0;
                for (int index = 0; index < iterations; index++)
                {
                    string repeatedColumn = appendIndex
                        ? index == 0 ? column : column + index.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : column + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    fields.Add(new ObjectField
                    {
                        MetaId = metaId,
                        Field = column,
                        Column = repeatedColumn,
                        Level = index + 1,
                        DataPointer = data,
                        Type = type,
                        Slk = slk,
                        CategoryKey = categoryKey,
                        CategoryName = categoryName,
                        DisplayName = displayName,
                        RepeatIndex = index,
                        Repeats = iterations > 1,
                    });
                }
                continue;
            }

            fields.Add(new ObjectField
            {
                MetaId = metaId,
                Field = column,
                Column = column,
                Level = 0,
                DataPointer = data,
                Type = type,
                Slk = slk,
                CategoryKey = categoryKey,
                CategoryName = categoryName,
                DisplayName = displayName,
            });
        }

        fields.Sort((left, right) =>
        {
            int compare = string.CompareOrdinal(left.CategoryName, right.CategoryName);
            if (compare != 0)
            {
                return compare;
            }
            compare = string.CompareOrdinal(left.DisplayName, right.DisplayName);
            if (compare != 0)
            {
                return compare;
            }
            compare = string.CompareOrdinal(left.Field, right.Field);
            return compare != 0 ? compare : left.Level.CompareTo(right.Level);
        });
        return fields;
    }

    public static SlkTable MetaTable(ObjectCategory category)
    {
        return category switch
        {
            ObjectCategory.Unit => War3Tables.UnitMetaData(),
            ObjectCategory.Ability => War3Tables.AbilityMetaData(),
            ObjectCategory.Buff => War3Tables.AbilityBuffMetaData(),
            ObjectCategory.Item => War3Tables.UnitMetaData(),
            ObjectCategory.Doodad => War3Tables.DoodadMetaData(),
            ObjectCategory.Destructable => War3Tables.DestructableMetaData(),
            ObjectCategory.Upgrade => War3Tables.UpgradeMetaData(),
            _ => null,
        };
    }

    public static string CategoryLabel(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return "";
        }
        if (CategoryLabels.TryGetValue(key, out string cached))
        {
            return cached;
        }
        string value = War3Texts.TryGet("UIWorldEditData", "ObjectEditorCategories." + key, out string raw)
            ? Localize(raw)
            : key;
        CategoryLabels[key] = value;
        return value;
    }

    public static string Localize(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key == "_")
        {
            return "";
        }
        string current = key;
        for (int depth = 0; depth < 4; depth++)
        {
            bool found = War3Texts.TryGet("UIWorldEditStrings", current, out string value);
            if (!found)
            {
                found = War3Texts.TryGet("UIWorldEditGameStrings", current, out value);
            }
            if (!found || string.IsNullOrWhiteSpace(value))
            {
                return current;
            }
            if (string.Equals(value, current, StringComparison.Ordinal))
            {
                return value.Replace("&", "", StringComparison.Ordinal);
            }
            if (!value.StartsWith("WESTRING_", StringComparison.OrdinalIgnoreCase))
            {
                return value.Replace("&", "", StringComparison.Ordinal);
            }
            current = value;
        }
        return current;
    }

    public static IReadOnlyList<(string Key, string Label)> EnumValues(string section)
    {
        EnsureEnums();
        return EnumSections.TryGetValue(section, out List<(string, string)> values)
            ? values
            : Array.Empty<(string, string)>();
    }

    public static bool HasEnum(string section)
    {
        EnsureEnums();
        return EnumSections.ContainsKey(section);
    }

    private static void EnsureEnums()
    {
        if (EnumSections.Count > 0)
        {
            return;
        }
        var buckets = new Dictionary<string, List<(int Index, string Key, string Label)>>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in War3Texts.Get("UIUnitEditorData"))
        {
            int dot = pair.Key.IndexOf('.');
            if (dot <= 0 || !int.TryParse(pair.Key[(dot + 1)..], out int index))
            {
                continue;
            }
            string section = pair.Key[..dot];
            string[] parts = pair.Value.Split(',');
            if (parts.Length < 2)
            {
                continue;
            }
            string key = parts[0].Trim();
            string label = Localize(parts[1].Trim());
            if (!buckets.TryGetValue(section, out List<(int, string, string)> bucket))
            {
                bucket = new List<(int, string, string)>();
                buckets[section] = bucket;
            }
            bucket.Add((index, key, label));
        }

        foreach (KeyValuePair<string, List<(int Index, string Key, string Label)>> pair in buckets)
        {
            pair.Value.Sort((left, right) => left.Index.CompareTo(right.Index));
            var values = new List<(string, string)>(pair.Value.Count);
            foreach ((int _, string key, string label) in pair.Value)
            {
                values.Add((key, label));
            }
            EnumSections[pair.Key] = values;
        }
    }

    private static readonly Dictionary<string, string> LevelMetaIds = new(StringComparer.OrdinalIgnoreCase);

    private static int RepeatCount(ObjectValueResolver resolver, ObjectCategory category, string baseId, string objectId,
        SlkTable meta, string slk)
    {
        SlkTable table = resolver.Table(slk);
        string primary = PrimarySlk(category);
        foreach ((SlkTable source, string tableName) in new[]
                 {
                     (table, slk),
                     (resolver.Table(primary), primary),
                 })
        {
            if (source == null)
            {
                continue;
            }
            foreach (string column in new[] { "levels", "numvar", "maxlevel" })
            {
                if (!source.HasColumn(column))
                {
                    continue;
                }
                string levelMeta = LevelMeta(meta, tableName, column);
                if (levelMeta != null)
                {
                    var probe = new ObjectField
                    {
                        MetaId = levelMeta,
                        Slk = tableName,
                        Column = column,
                    };
                    string raw = resolver.EffectiveValue(category, objectId, probe);
                    if (int.TryParse(raw, out int modified) && modified > 0)
                    {
                        return modified;
                    }
                }
                int value = resolver.DataInt(category, baseId, tableName, column, 1);
                return Math.Max(1, value);
            }
        }
        return 1;
    }

    private static string PrimarySlk(ObjectCategory category)
    {
        return category switch
        {
            ObjectCategory.Unit => "UnitData",
            ObjectCategory.Ability => "AbilityData",
            ObjectCategory.Buff => "AbilityBuffData",
            ObjectCategory.Item => "ItemData",
            ObjectCategory.Doodad => "DoodadData",
            ObjectCategory.Destructable => "DestructableData",
            ObjectCategory.Upgrade => "UpgradeData",
            _ => "",
        };
    }

    private static string LevelMeta(SlkTable meta, string slk, string column)
    {
        string key = slk + "." + column;
        if (LevelMetaIds.TryGetValue(key, out string cached))
        {
            return cached.Length == 0 ? null : cached;
        }
        string found = null;
        foreach (int row in meta.DataRows)
        {
            if (!string.Equals(meta.Get(row, "field"), column, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (!string.Equals(meta.Get(row, "slk"), slk, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            found = (meta.Get(row, "ID") ?? "").Trim();
            break;
        }
        LevelMetaIds[key] = found ?? "";
        return found;
    }
}