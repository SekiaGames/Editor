using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.ObjectEditor;

public enum ObjectCategory
{
    Unit,
    Ability,
    Buff,
    Item,
    Doodad,
    Destructable,
    Upgrade,
}

public sealed class ObjectIdIndex
{
    private static readonly Dictionary<ObjectCategory, (string File, string Meta, string Data)> Layouts = new()
    {
        [ObjectCategory.Unit] = (W3xObjectData.UnitFile, "UnitsUnitMetaData", "UnitsUnitData"),
        [ObjectCategory.Ability] = (W3xObjectData.AbilityFile, "UnitsAbilityMetaData", "UnitsAbilityData"),
        [ObjectCategory.Buff] = (W3xObjectData.BuffFile, "UnitsAbilityBuffMetaData", "UnitsAbilityBuffData"),
        [ObjectCategory.Item] = (W3xObjectData.ItemFile, "UnitsUnitMetaData", "UnitsItemData"),
        [ObjectCategory.Doodad] = (W3xObjectData.DoodadFile, "DoodadsDoodadMetaData", "DoodadsDoodads"),
        [ObjectCategory.Destructable] = (W3xObjectData.DestructableFile, "UnitsDestructableMetaData", "UnitsDestructableData"),
        [ObjectCategory.Upgrade] = (W3xObjectData.UpgradeFile, "UnitsUpgradeMetaData", "UnitsUpgradeData"),
    };

    private readonly MapDocument _document;
    private readonly Dictionary<ObjectCategory, HashSet<string>> _baseIds = new();
    private readonly Dictionary<string, ObjectCategory> _categoryById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _baseById = new(StringComparer.OrdinalIgnoreCase);

    public ObjectIdIndex(MapDocument document)
    {
        _document = document;
        Build();
    }

    public MapDocument Document => _document;

    public void Rebuild()
    {
        _baseIds.Clear();
        _categoryById.Clear();
        _baseById.Clear();
        Build();
    }

    public static string FileFor(ObjectCategory category) => Layouts[category].File;

    public static string DataTableName(ObjectCategory category) => Layouts[category].Data;

    public static string MetaTableName(ObjectCategory category) => Layouts[category].Meta;

    public IReadOnlyCollection<string> BaseIds(ObjectCategory category)
    {
        return _baseIds.TryGetValue(category, out HashSet<string> ids) ? ids : (IReadOnlyCollection<string>)Array.Empty<string>();
    }

    public bool IsBaseId(ObjectCategory category, string id)
    {
        return _baseIds.TryGetValue(category, out HashSet<string> ids) && ids.Contains(id);
    }

    public ObjectCategory? CategoryOf(string id)
    {
        return _categoryById.TryGetValue(id, out ObjectCategory category) ? category : null;
    }

    public bool IsCustom(string id)
    {
        foreach ((ObjectCategory category, _) in Layouts)
        {
            W3xObjectData data = Data(category);
            W3xObjectDefinition definition = data?.Find(id);
            if (definition != null)
            {
                return definition.IsCustom;
            }
        }
        return false;
    }

    public string ResolveBaseId(string id, int depth = 0)
    {
        if (depth > 16 || string.IsNullOrEmpty(id))
        {
            return id;
        }
        if (_baseById.TryGetValue(id, out string resolved))
        {
            return resolved;
        }

        foreach ((ObjectCategory category, _) in Layouts)
        {
            W3xObjectData data = Data(category);
            W3xObjectDefinition definition = data?.Find(id);
            if (definition == null || !definition.IsCustom)
            {
                continue;
            }
            string baseId = ResolveBaseId(definition.BaseId, depth + 1);
            _baseById[id] = baseId;
            return baseId;
        }
        return id;
    }

    public W3xObjectData Data(ObjectCategory category)
    {
        string file = FileFor(category);
        return _document.ObjectData.TryGetValue(file, out W3xObjectData data) ? data : null;
    }

    public W3xObjectData EnsureData(ObjectCategory category)
    {
        string file = FileFor(category);
        if (_document.ObjectData.TryGetValue(file, out W3xObjectData data))
        {
            return data;
        }
        data = W3xObjectData.Create(file);
        _document.ObjectData[file] = data;
        return data;
    }

    public bool IdInUse(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length != 4)
        {
            return true;
        }
        foreach ((ObjectCategory category, _) in Layouts)
        {
            if (_baseIds.TryGetValue(category, out HashSet<string> ids) && ids.Contains(id))
            {
                return true;
            }
            if (Data(category)?.Find(id) != null)
            {
                return true;
            }
        }
        return false;
    }

    public string GenerateUniqueId(bool hero)
    {
        var random = new Random();
        const string letters = "abcdefghijklmnopqrstuvwxyz";
        for (int attempt = 0; attempt < 1000; attempt++)
        {
            char first = letters[random.Next(letters.Length)];
            if (hero)
            {
                first = char.ToUpperInvariant(first);
            }
            string id = string.Concat(first,
                letters[random.Next(letters.Length)],
                letters[random.Next(letters.Length)],
                letters[random.Next(letters.Length)]);
            if (!IdInUse(id))
            {
                return id;
            }
        }
        return hero ? "Z000" : "z000";
    }

    private void Build()
    {
        _baseIds[ObjectCategory.Unit] = ReadIds(War3Tables.UnitData(), "unitID");
        _baseIds[ObjectCategory.Ability] = ReadIds(War3Tables.AbilityData(), "alias", "code");
        _baseIds[ObjectCategory.Buff] = ReadIds(War3Tables.AbilityBuffData(), "alias", "code");
        _baseIds[ObjectCategory.Item] = ReadIds(War3Tables.ItemData(), "itemID");
        _baseIds[ObjectCategory.Doodad] = ReadIds(War3Tables.Doodads(), "doodID");
        _baseIds[ObjectCategory.Destructable] = ReadIds(War3Tables.DestructableData(), "DestructableID");
        _baseIds[ObjectCategory.Upgrade] = ReadIds(War3Tables.UpgradeData(), "upgradeid");

        foreach ((ObjectCategory category, HashSet<string> ids) in _baseIds)
        {
            foreach (string id in ids)
            {
                if (id.Length == 4 && !_categoryById.ContainsKey(id))
                {
                    _categoryById[id] = category;
                }
            }
        }

        foreach ((ObjectCategory category, _) in Layouts)
        {
            W3xObjectData data = Data(category);
            if (data == null)
            {
                continue;
            }
            foreach (W3xObjectDefinition definition in data.Objects)
            {
                _categoryById[definition.Id] = category;
            }
        }
    }

    private static HashSet<string> ReadIds(SlkTable table, params string[] columns)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (int row in table.DataRows)
        {
            foreach (string column in columns)
            {
                string id = (table.Get(row, column) ?? "").Trim();
                if (id.Length == 4)
                {
                    ids.Add(id);
                }
            }
        }
        return ids;
    }
}