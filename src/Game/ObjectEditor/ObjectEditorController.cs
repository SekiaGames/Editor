using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.Edit;

namespace WorldEdit.ObjectEditor;

public sealed record ObjectTreeEntry(string Id, string Race, string Sub, string Name, bool Custom, string Order);

public sealed record ObjectTreeGroup(string Race, string RaceLabel, string Sub, string SubLabel);

public sealed class ObjectEditorController
{
    private readonly MapDocument _document;
    private readonly Dictionary<ObjectCategory, List<ObjectTreeEntry>> _trees = new();
    private readonly Dictionary<ObjectCategory, string> _selected = new();

    public ObjectEditorController(MapDocument document)
    {
        _document = document;
        Index = new ObjectIdIndex(document);
        Resolver = new ObjectValueResolver(document, Index);
        _document.History.Changed += OnHistoryChanged;
    }

    public event Action Changed;
    public event Action SelectionChanged;

    public ObjectIdIndex Index { get; }

    public ObjectValueResolver Resolver { get; }

    public MapDocument Document => _document;

    public MapEditHistory History => _document.History;

    public string Selected(ObjectCategory category)
    {
        return _selected.TryGetValue(category, out string id) ? id : null;
    }

    public void Select(ObjectCategory category, string id)
    {
        _selected[category] = id;
        SelectionChanged?.Invoke();
    }

    public IReadOnlyList<ObjectTreeEntry> Tree(ObjectCategory category)
    {
        if (_trees.TryGetValue(category, out List<ObjectTreeEntry> cached))
        {
            return cached;
        }
        List<ObjectTreeEntry> entries = BuildTree(category);
        _trees[category] = entries;
        return entries;
    }

    public IReadOnlyList<ObjectTreeGroup> Groups(ObjectCategory category)
    {
        var groups = new List<ObjectTreeGroup>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ObjectTreeEntry entry in Tree(category))
        {
            string key = entry.Race + "/" + entry.Sub;
            if (seen.Add(key))
            {
                groups.Add(new ObjectTreeGroup(entry.Race, RaceLabel(category, entry.Race), entry.Sub, SubLabel(category, entry.Sub)));
            }
        }
        return groups;
    }

    public List<ObjectField> Fields(ObjectCategory category)
    {
        string id = Selected(category);
        return string.IsNullOrEmpty(id) ? new List<ObjectField>() : ObjectFieldSchema.Build(category, id, Resolver);
    }

    public string ObjectName(ObjectCategory category, string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return "";
        }
        string baseId = Index.ResolveBaseId(id);
        string name = ModText(category, id, NameMetaId(category))
            ?? BaseName(category, baseId)
            ?? id;
        string suffix = ModText(category, id, SuffixMetaId(category))
            ?? BaseSuffix(category, baseId);
        if (!string.IsNullOrEmpty(suffix) && suffix != "_")
        {
            name = name + " " + suffix;
        }
        return name;
    }

    public string DisplayValue(ObjectField field, ObjectCategory category)
    {
        string id = Selected(category);
        string raw = Resolver.EffectiveValue(category, id, field);
        if (string.Equals(field.Type, "bool", StringComparison.OrdinalIgnoreCase))
        {
            return raw == "1" ? "是" : "否";
        }
        if (ObjectFieldTypes.IsList(field.Type) && !string.IsNullOrWhiteSpace(raw))
        {
            return DisplayList(field.Type, raw);
        }
        if (ObjectFieldSchema.HasEnum(field.Type))
        {
            foreach ((string key, string label) in ObjectFieldSchema.EnumValues(field.Type))
            {
                if (string.Equals(key, raw, StringComparison.OrdinalIgnoreCase))
                {
                    return label;
                }
            }
        }
        return Resolver.Display(raw);
    }

    public string RawValue(ObjectField field, ObjectCategory category)
    {
        return Resolver.EffectiveValue(category, Selected(category), field);
    }

    private string DisplayList(string type, string raw)
    {
        var labels = new List<string>();
        foreach (string part in raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "_" || part == "*")
            {
                labels.Add(part);
                continue;
            }
            if (type == "targetList")
            {
                string label = part;
                foreach ((string key, string text) in ObjectFieldSchema.EnumValues("targetList"))
                {
                    if (string.Equals(key, part, StringComparison.OrdinalIgnoreCase))
                    {
                        label = text;
                        break;
                    }
                }
                labels.Add(label);
                continue;
            }
            if (type == "tilesetList")
            {
                string label = part;
                foreach ((string key, string name) in DoodadPaletteData.Tilesets())
                {
                    if (string.Equals(key, part, StringComparison.OrdinalIgnoreCase))
                    {
                        label = name;
                        break;
                    }
                }
                labels.Add(label);
                continue;
            }
            ObjectCategory? category = Index.CategoryOf(part);
            if (category.HasValue)
            {
                string name = ObjectName(category.Value, part);
                labels.Add(string.IsNullOrWhiteSpace(name) ? part : name);
            }
            else
            {
                labels.Add(part);
            }
        }
        return string.Join(", ", labels);
    }

    public void SetField(ObjectCategory category, ObjectField field, string value)
    {
        string id = Selected(category);
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        W3xObjectData data = Index.EnsureData(category);
        string baseId = Index.ResolveBaseId(id);
        string baseValue = Resolver.BaseValue(category, id, field);
        string current = Resolver.EffectiveValue(category, id, field);
        if (ValuesEqual(field.Type, current, value))
        {
            return;
        }

        W3xObjectDefinition before = data.Find(id)?.Clone();
        if (ValuesEqual(field.Type, baseValue, value))
        {
            W3xObjectDefinition row = data.Find(id);
            if (row != null)
            {
                RemoveModification(row, field);
                if (!row.IsCustom && row.Modifications.Count == 0)
                {
                    data.RemoveRow(id);
                }
            }
        }
        else
        {
            W3xObjectDefinition row = data.GetOrCreateRow(id, baseId);
            SetModification(row, field, value);
        }

        W3xObjectDefinition after = data.Find(id)?.Clone();
        var action = new ObjectRowEditAction(data, id, before, after, RefreshAfterEdit) { Name = "修改对象字段" };
        _document.History.Push(action);
        Changed?.Invoke();
    }

    public bool CreateObject(ObjectCategory category, string baseId, string newId, bool hero, bool copyModifications)
    {
        bool enforceHeroCase = category is ObjectCategory.Unit or ObjectCategory.Ability;
        if (newId == null || newId.Length != 4 || Index.IdInUse(newId)
            || (enforceHeroCase && hero != char.IsUpper(newId[0])))
        {
            return false;
        }
        if (!Index.IsBaseId(category, Index.ResolveBaseId(baseId)) && Index.Data(category)?.Find(baseId) == null)
        {
            return false;
        }

        W3xObjectData data = Index.EnsureData(category);
        var row = new W3xObjectDefinition
        {
            BaseId = Index.ResolveBaseId(baseId),
            NewId = newId,
            FlagsBytes = data.Version >= 3 ? new byte[4] : Array.Empty<byte>(),
        };
        if (copyModifications)
        {
            W3xObjectDefinition source = data.Find(baseId);
            if (source != null)
            {
                foreach (W3xObjectModification modification in source.Modifications)
                {
                    row.Modifications.Add(modification.Clone());
                }
            }
        }
        data.CustomObjects.Add(row);
        var action = new ObjectRowEditAction(data, newId, null, row.Clone(), RefreshAfterEdit) { Name = "新建对象" };
        _document.History.Push(action);
        Select(category, newId);
        Changed?.Invoke();
        return true;
    }

    public bool DeleteObject(ObjectCategory category, string id)
    {
        W3xObjectData data = Index.Data(category);
        W3xObjectDefinition row = data?.Find(id);
        if (row == null || !row.IsCustom)
        {
            return false;
        }
        W3xObjectDefinition before = row.Clone();
        data.RemoveRow(id);
        var action = new ObjectRowEditAction(data, id, before, null, RefreshAfterEdit) { Name = "删除对象" };
        _document.History.Push(action);
        if (string.Equals(Selected(category), id, StringComparison.Ordinal))
        {
            _selected.Remove(category);
            SelectionChanged?.Invoke();
        }
        Changed?.Invoke();
        return true;
    }

    public bool IsCustom(ObjectCategory category, string id)
    {
        return Index.Data(category)?.Find(id)?.IsCustom == true;
    }

    public string IconPath(ObjectCategory category, string id)
    {
        string metaId = category switch
        {
            ObjectCategory.Unit => "uico",
            ObjectCategory.Ability => "aart",
            ObjectCategory.Buff => "fart",
            ObjectCategory.Item => "iico",
            ObjectCategory.Upgrade => "gar1",
            _ => "",
        };
        if (metaId.Length > 0)
        {
            string custom = ModRawText(category, id, metaId);
            if (!string.IsNullOrWhiteSpace(custom))
            {
                return custom;
            }
        }
        string artField = category == ObjectCategory.Buff ? "Buffart" : "Art";
        string art = Resolver.ProfileValue(category, Index.ResolveBaseId(id), artField);
        int separator = art.IndexOf(',');
        return separator < 0 ? art : art[..separator].Trim();
    }

    public bool IsHeroBase(ObjectCategory category, string id)
    {
        string baseId = Index.ResolveBaseId(id);
        if (baseId.Length > 0 && char.IsUpper(baseId[0]))
        {
            return true;
        }
        return category == ObjectCategory.Ability
            && Resolver.DataValue(category, baseId, "AbilityData", "hero") == "1";
    }

    public void Detach()
    {
        _document.History.Changed -= OnHistoryChanged;
        _trees.Clear();
        _selected.Clear();
    }

    private void OnHistoryChanged()
    {
        Index.Rebuild();
        _trees.Clear();
        foreach ((ObjectCategory category, string id) in new List<KeyValuePair<ObjectCategory, string>>(_selected))
        {
            if (!Index.IsBaseId(category, id) && Index.Data(category)?.Find(id) == null)
            {
                _selected.Remove(category);
            }
        }
        Changed?.Invoke();
        SelectionChanged?.Invoke();
    }

    private void RefreshAfterEdit()
    {
        Index.Rebuild();
        _trees.Clear();
    }

    private List<ObjectTreeEntry> BuildTree(ObjectCategory category)
    {
        var entries = new List<ObjectTreeEntry>();
        W3xObjectData data = Index.Data(category);
        switch (category)
        {
            case ObjectCategory.Unit:
                foreach (int row in War3Tables.UnitData().DataRows)
                {
                    string id = (War3Tables.UnitData().Get(row, "unitID") ?? "").Trim();
                    if (id.Length != 4)
                    {
                        continue;
                    }
                    entries.Add(UnitEntry(id, data));
                }
                break;
            case ObjectCategory.Ability:
                foreach (int row in War3Tables.AbilityData().DataRows)
                {
                    string id = (War3Tables.AbilityData().Get(row, "alias") ?? "").Trim();
                    if (id.Length != 4)
                    {
                        continue;
                    }
                    entries.Add(AbilityEntry(id, data));
                }
                break;
            case ObjectCategory.Buff:
                foreach (int row in War3Tables.AbilityBuffData().DataRows)
                {
                    string id = (War3Tables.AbilityBuffData().Get(row, "alias") ?? "").Trim();
                    if (id.Length != 4)
                    {
                        continue;
                    }
                    entries.Add(BuffEntry(id, data));
                }
                break;
            case ObjectCategory.Item:
                foreach (int row in War3Tables.ItemData().DataRows)
                {
                    string id = (War3Tables.ItemData().Get(row, "itemID") ?? "").Trim();
                    if (id.Length == 4)
                    {
                        entries.Add(ItemEntry(id, data));
                    }
                }
                break;
            case ObjectCategory.Doodad:
                foreach (int row in War3Tables.Doodads().DataRows)
                {
                    string id = (War3Tables.Doodads().Get(row, "doodID") ?? "").Trim();
                    if (id.Length == 4)
                    {
                        entries.Add(DoodadEntry(id, data));
                    }
                }
                break;
            case ObjectCategory.Destructable:
                foreach (int row in War3Tables.DestructableData().DataRows)
                {
                    string id = (War3Tables.DestructableData().Get(row, "DestructableID") ?? "").Trim();
                    if (id.Length == 4)
                    {
                        entries.Add(DestructableEntry(id, data));
                    }
                }
                break;
            case ObjectCategory.Upgrade:
                foreach (int row in War3Tables.UpgradeData().DataRows)
                {
                    string id = (War3Tables.UpgradeData().Get(row, "upgradeid") ?? "").Trim();
                    if (id.Length == 4)
                    {
                        entries.Add(UpgradeEntry(id, data));
                    }
                }
                break;
            default:
                return entries;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ObjectTreeEntry entry in entries)
        {
            seen.Add(entry.Id);
        }
        if (data != null)
        {
            foreach (W3xObjectDefinition definition in data.CustomObjects)
            {
                if (seen.Contains(definition.Id))
                {
                    continue;
                }
                entries.Add(category switch
                {
                    ObjectCategory.Unit => UnitEntry(definition.Id, data),
                    ObjectCategory.Ability => AbilityEntry(definition.Id, data),
                    ObjectCategory.Buff => BuffEntry(definition.Id, data),
                    ObjectCategory.Item => ItemEntry(definition.Id, data),
                    ObjectCategory.Doodad => DoodadEntry(definition.Id, data),
                    ObjectCategory.Destructable => DestructableEntry(definition.Id, data),
                    _ => UpgradeEntry(definition.Id, data),
                });
            }
        }

        entries.Sort((left, right) =>
        {
            int compare = RaceOrder(left.Race).CompareTo(RaceOrder(right.Race));
            if (compare == 0)
            {
                compare = string.CompareOrdinal(left.Race, right.Race);
            }
            if (compare == 0)
            {
                compare = SubOrder(category, left.Sub).CompareTo(SubOrder(category, right.Sub));
            }
            if (compare == 0)
            {
                bool leftEmpty = string.IsNullOrEmpty(left.Order);
                bool rightEmpty = string.IsNullOrEmpty(right.Order);
                if (leftEmpty != rightEmpty)
                {
                    compare = leftEmpty ? 1 : -1;
                }
                else
                {
                    compare = string.CompareOrdinal(left.Order, right.Order);
                }
            }
            return compare != 0 ? compare : string.CompareOrdinal(left.Name, right.Name);
        });
        return entries;
    }

    private ObjectTreeEntry UnitEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string race = Resolver.DataValue(ObjectCategory.Unit, baseId, "UnitData", "race");
        string group = race is "human" or "orc" or "undead" or "nightelf"
            ? race
            : Resolver.DataValue(ObjectCategory.Unit, baseId, "UnitUI", "hostilePal") == "1"
                ? "neutral-hostile"
                : "neutral-passive";
        bool building = Resolver.DataValue(ObjectCategory.Unit, baseId, "UnitBalance", "isbldg") == "1";
        bool special = Resolver.DataValue(ObjectCategory.Unit, baseId, "UnitUI", "special") == "1";
        bool hero = id.Length > 0 && char.IsUpper(id[0]);
        string sub = special ? "special" : building ? "building" : hero ? "hero" : "unit";
        string order = Resolver.DataValue(ObjectCategory.Unit, baseId, "UnitUI", "unitClass");
        return new ObjectTreeEntry(id, group, sub, ObjectName(ObjectCategory.Unit, id), data?.Find(id)?.IsCustom == true, order);
    }

    private ObjectTreeEntry AbilityEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string race = Resolver.DataValue(ObjectCategory.Ability, baseId, "AbilityData", "race");
        bool hero = Resolver.DataValue(ObjectCategory.Ability, baseId, "AbilityData", "hero") == "1";
        bool item = Resolver.DataValue(ObjectCategory.Ability, baseId, "AbilityData", "item") == "1";
        string sub = hero ? "hero" : item ? "item" : "unit";
        return new ObjectTreeEntry(id, race, sub, ObjectName(ObjectCategory.Ability, id), data?.Find(id)?.IsCustom == true, "");
    }

    private ObjectTreeEntry BuffEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string race = Resolver.DataValue(ObjectCategory.Buff, baseId, "AbilityBuffData", "race");
        bool effect = Resolver.DataValue(ObjectCategory.Buff, baseId, "AbilityBuffData", "iseffect") == "1";
        return new ObjectTreeEntry(id, race, effect ? "effect" : "buff", ObjectName(ObjectCategory.Buff, id),
            data?.Find(id)?.IsCustom == true, "");
    }

    private ObjectTreeEntry ItemEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string itemClass = Resolver.DataValue(ObjectCategory.Item, baseId, "ItemData", "class");
        return new ObjectTreeEntry(id, itemClass, "", ObjectName(ObjectCategory.Item, id),
            data?.Find(id)?.IsCustom == true, "");
    }

    private ObjectTreeEntry DoodadEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string category = Resolver.DataValue(ObjectCategory.Doodad, baseId, "DoodadData", "category");
        return new ObjectTreeEntry(id, category, "", ObjectName(ObjectCategory.Doodad, id),
            data?.Find(id)?.IsCustom == true, "");
    }

    private ObjectTreeEntry DestructableEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string category = Resolver.DataValue(ObjectCategory.Destructable, baseId, "DestructableData", "category");
        return new ObjectTreeEntry(id, category, "", ObjectName(ObjectCategory.Destructable, id),
            data?.Find(id)?.IsCustom == true, "");
    }

    private ObjectTreeEntry UpgradeEntry(string id, W3xObjectData data)
    {
        string baseId = Index.ResolveBaseId(id);
        string race = Resolver.DataValue(ObjectCategory.Upgrade, baseId, "UpgradeData", "race");
        return new ObjectTreeEntry(id, race, "", ObjectName(ObjectCategory.Upgrade, id),
            data?.Find(id)?.IsCustom == true, "");
    }

    private string BaseName(ObjectCategory category, string baseId)
    {
        switch (category)
        {
            case ObjectCategory.Unit:
            {
                string profileName = Resolver.ProfileValue(category, baseId, "Name");
                if (!string.IsNullOrWhiteSpace(profileName))
                {
                    return Resolver.Display(profileName);
                }
                SlkTable ui = War3Tables.UnitUI();
                int uiRow = ui.FindRow("unitUIID", baseId);
                return uiRow >= 0 ? Resolver.Display(ObjectFieldSchema.Localize(ui.Get(uiRow, "name"))) : baseId;
            }
            case ObjectCategory.Ability:
            {
                string name = Resolver.ProfileValue(category, baseId, "Name");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return Resolver.Display(name);
                }
                int row = War3Tables.AbilityData().FindRow("alias", baseId);
                return row >= 0 ? War3Tables.AbilityData().Get(row, "comments") ?? baseId : baseId;
            }
            case ObjectCategory.Buff:
            {
                string name = Resolver.ProfileValue(category, baseId, "EditorName");
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = Resolver.ProfileValue(category, baseId, "Bufftip");
                }
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return Resolver.Display(name);
                }
                int row = War3Tables.AbilityBuffData().FindRow("alias", baseId);
                return row >= 0 ? War3Tables.AbilityBuffData().Get(row, "comments") ?? baseId : baseId;
            }
            case ObjectCategory.Item:
            {
                string name = Resolver.ProfileValue(category, baseId, "Name");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return Resolver.Display(name);
                }
                int row = War3Tables.ItemData().FindRow("itemID", baseId);
                return row >= 0 ? War3Tables.ItemData().Get(row, "comment") ?? baseId : baseId;
            }
            case ObjectCategory.Doodad:
                return Resolver.Display(Resolver.DataValue(category, baseId, "DoodadData", "Name")) is { Length: > 0 } doodad
                    ? doodad
                    : baseId;
            case ObjectCategory.Destructable:
                return Resolver.Display(Resolver.DataValue(category, baseId, "DestructableData", "Name")) is { Length: > 0 } destructable
                    ? destructable
                    : baseId;
            case ObjectCategory.Upgrade:
            {
                string name = Resolver.ProfileValue(category, baseId, "Name");
                return string.IsNullOrWhiteSpace(name) ? baseId : Resolver.Display(name);
            }
        }
        return baseId;
    }

    private string ModText(ObjectCategory category, string id, string metaId)
    {
        string text = ModRawText(category, id, metaId);
        return text == null ? null : Resolver.Display(text);
    }

    private string ModRawText(ObjectCategory category, string id, string metaId)
    {
        W3xObjectDefinition row = Index.Data(category)?.Find(id);
        W3xObjectModification modification = row?.Find(metaId);
        return modification == null ? null : ObjectValueResolver.ModificationText(modification);
    }

    private static string NameMetaId(ObjectCategory category)
    {
        return category switch
        {
            ObjectCategory.Unit => "unam",
            ObjectCategory.Ability => "anam",
            ObjectCategory.Buff => "fnam",
            ObjectCategory.Item => "unam",
            ObjectCategory.Doodad => "dnam",
            ObjectCategory.Destructable => "bnam",
            ObjectCategory.Upgrade => "gnam",
            _ => "",
        };
    }

    private static string SuffixMetaId(ObjectCategory category)
    {
        return category switch
        {
            ObjectCategory.Unit => "unsf",
            ObjectCategory.Ability => "ansf",
            ObjectCategory.Buff => "fnsf",
            ObjectCategory.Item => "unsf",
            ObjectCategory.Destructable => "bsuf",
            ObjectCategory.Upgrade => "gnsf",
            _ => "",
        };
    }

    private string BaseSuffix(ObjectCategory category, string baseId)
    {
        string suffix = category switch
        {
            ObjectCategory.Unit or ObjectCategory.Ability or ObjectCategory.Buff or ObjectCategory.Item
                => Resolver.ProfileValue(category, baseId, "EditorSuffix"),
            ObjectCategory.Destructable => Resolver.DataValue(category, baseId, "DestructableData", "EditorSuffix"),
            ObjectCategory.Upgrade => Resolver.ProfileValue(category, baseId, "EditorSuffix"),
            _ => "",
        };
        return Resolver.Display(suffix);
    }

    private static string RaceLabel(ObjectCategory category, string race)
    {
        if (race == "neutral-hostile")
        {
            return "中立敌对";
        }
        if (race == "neutral-passive")
        {
            return "中立无敌意";
        }
        if (category == ObjectCategory.Item)
        {
            return ItemPaletteData.ClassName(race);
        }
        if (category is ObjectCategory.Doodad or ObjectCategory.Destructable)
        {
            return DoodadPaletteData.CategoryName(race);
        }
        foreach ((string key, string label) in ObjectFieldSchema.EnumValues("unitRace"))
        {
            if (string.Equals(key, race, StringComparison.OrdinalIgnoreCase))
            {
                return label;
            }
        }
        return string.IsNullOrEmpty(race) ? "未分类" : race;
    }

    private static int RaceOrder(string race)
    {
        if (race == "neutral-hostile")
        {
            return 100;
        }
        if (race == "neutral-passive")
        {
            return 101;
        }
        int index = 0;
        foreach ((string key, _) in ObjectFieldSchema.EnumValues("unitRace"))
        {
            if (string.Equals(key, race, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
            index++;
        }
        return 999;
    }

    private static string SubLabel(ObjectCategory category, string sub)
    {
        return (category, sub) switch
        {
            (ObjectCategory.Unit, "unit") => "单位",
            (ObjectCategory.Unit, "building") => "建筑",
            (ObjectCategory.Unit, "hero") => "英雄",
            (ObjectCategory.Unit, "special") => "特殊",
            (ObjectCategory.Ability, "unit") => "单位技能",
            (ObjectCategory.Ability, "hero") => "英雄技能",
            (ObjectCategory.Ability, "item") => "物品技能",
            (ObjectCategory.Buff, "buff") => "Buffs",
            (ObjectCategory.Buff, "effect") => "Effects",
            _ => sub,
        };
    }

    private static int SubOrder(ObjectCategory category, string sub)
    {
        return (category, sub) switch
        {
            (ObjectCategory.Unit, "unit") => 0,
            (ObjectCategory.Unit, "building") => 1,
            (ObjectCategory.Unit, "hero") => 2,
            (ObjectCategory.Unit, "special") => 3,
            (ObjectCategory.Ability, "unit") => 0,
            (ObjectCategory.Ability, "hero") => 1,
            (ObjectCategory.Ability, "item") => 2,
            (ObjectCategory.Buff, "buff") => 0,
            (ObjectCategory.Buff, "effect") => 1,
            _ => 99,
        };
    }

    private static void RemoveModification(W3xObjectDefinition row, ObjectField field)
    {
        for (int index = row.Modifications.Count - 1; index >= 0; index--)
        {
            W3xObjectModification modification = row.Modifications[index];
            if (string.Equals(modification.FieldId, field.MetaId, StringComparison.Ordinal)
                && modification.Level == field.Level
                && modification.DataPointer == field.DataPointer)
            {
                row.Modifications.RemoveAt(index);
                return;
            }
        }
    }

    private static void SetModification(W3xObjectDefinition row, ObjectField field, string value)
    {
        int type = WriteType(field.Type);
        byte[] bytes;
        switch (type)
        {
            case 1:
            case 2:
                bytes = BitConverter.GetBytes(ParseFloat(value));
                break;
            case 3:
                bytes = Encoding.UTF8.GetBytes(ResolverText(value));
                break;
            default:
                bytes = BitConverter.GetBytes(ParseInt(value));
                break;
        }

        W3xObjectModification modification = row.Find(field.MetaId, field.Level, field.DataPointer);
        if (modification == null)
        {
            modification = new W3xObjectModification
            {
                FieldId = field.MetaId,
                Level = field.Level,
                DataPointer = field.DataPointer,
            };
            row.Modifications.Add(modification);
        }
        modification.Type = type;
        modification.ValueBytes = bytes;
        modification.EndToken = new byte[4];
    }

    private static string ResolverText(string value)
    {
        return value ?? "";
    }

    private static int WriteType(string type)
    {
        if (type is "int" or "bool" || type.EndsWith("Flags", StringComparison.Ordinal)
            || type is "attackBits" or "channelType" or "deathType" or "defenseTypeInt"
                or "detectionType" or "spellDetail" or "teamColor" or "techAvail")
        {
            return 0;
        }
        if (type == "real")
        {
            return 1;
        }
        if (type == "unreal")
        {
            return 2;
        }
        return 3;
    }

    private static int ParseInt(string value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            return parsed;
        }
        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    private static float ParseFloat(string value)
    {
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ? parsed : 0f;
    }

    private static bool ValuesEqual(string type, string left, string right)
    {
        left ??= "";
        right ??= "";
        int writeType = WriteType(type);
        if (writeType == 0)
        {
            return ParseInt(left) == ParseInt(right);
        }
        if (writeType is 1 or 2)
        {
            return MathF.Abs(ParseFloat(left) - ParseFloat(right)) < 0.00001f;
        }
        return string.Equals(left, right, StringComparison.Ordinal);
    }
}