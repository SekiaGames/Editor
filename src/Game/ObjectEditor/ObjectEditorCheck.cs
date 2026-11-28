using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;

namespace WorldEdit.ObjectEditor;

public static class ObjectEditorCheck
{
    private const string TempMap = "/tmp/object-editor-check.gmap";
    private const string CleanMap = "/tmp/object-editor-check-clean.gmap";

    public static void Run(string path)
    {
        MapDocument document = MapDocument.Load(path);
        var editor = new ObjectEditorController(document);
        GD.Print($"[OBJEDIT] 单位树 {editor.Tree(ObjectCategory.Unit).Count}，物品树 {editor.Tree(ObjectCategory.Item).Count}，" +
            $"可破坏物树 {editor.Tree(ObjectCategory.Destructable).Count}，装饰物树 {editor.Tree(ObjectCategory.Doodad).Count}，" +
            $"技能树 {editor.Tree(ObjectCategory.Ability).Count}，魔法效果树 {editor.Tree(ObjectCategory.Buff).Count}，" +
            $"科技树 {editor.Tree(ObjectCategory.Upgrade).Count}");

        string unitId = editor.Index.GenerateUniqueId(false);
        string abilityId = editor.Index.GenerateUniqueId(true);
        string buffId = editor.Index.GenerateUniqueId(true);
        bool unitCreated = editor.CreateObject(ObjectCategory.Unit, "hfoo", unitId, false, false);
        bool abilityCreated = editor.CreateObject(ObjectCategory.Ability, "AHbz", abilityId, true, false);
        bool buffCreated = editor.CreateObject(ObjectCategory.Buff, "BHbd", buffId, true, false);
        string itemId = editor.Index.GenerateUniqueId(false);
        string doodadId = editor.Index.GenerateUniqueId(true);
        string destructId = editor.Index.GenerateUniqueId(true);
        string upgradeId = editor.Index.GenerateUniqueId(true);
        bool itemCreated = editor.CreateObject(ObjectCategory.Item, "ratc", itemId, false, false);
        bool doodadCreated = editor.CreateObject(ObjectCategory.Doodad, "APms", doodadId, false, false);
        bool destructCreated = editor.CreateObject(ObjectCategory.Destructable, "ATtr", destructId, false, false);
        bool upgradeCreated = editor.CreateObject(ObjectCategory.Upgrade, "Rhme", upgradeId, false, false);
        GD.Print($"[OBJEDIT] 新建 单位={unitCreated}:{unitId} 技能={abilityCreated}:{abilityId} 效果={buffCreated}:{buffId} "
            + $"物品={itemCreated}:{itemId} 装饰物={doodadCreated}:{doodadId} 可破坏物={destructCreated}:{destructId} 科技={upgradeCreated}:{upgradeId}");

        editor.Select(ObjectCategory.Unit, unitId);
        List<ObjectField> unitFields = editor.Fields(ObjectCategory.Unit);
        ObjectField name = Find(unitFields, "unam");
        ObjectField hp = Find(unitFields, "uhpm");
        ObjectField speed = Find(unitFields, "umvs");
        GD.Print($"[OBJEDIT] 单位字段 {unitFields.Count}，Name={name?.Column} HP={hp?.Column}({hp?.Slk}) 速度={speed?.Column}");
        if (name != null)
        {
            editor.SetField(ObjectCategory.Unit, name, "测试单位");
        }
        if (hp != null)
        {
            editor.SetField(ObjectCategory.Unit, hp, "1234");
        }
        if (speed != null)
        {
            editor.SetField(ObjectCategory.Unit, speed, "300");
        }

        editor.Select(ObjectCategory.Ability, abilityId);
        List<ObjectField> abilityFields = editor.Fields(ObjectCategory.Ability);
        ObjectField abilityName = Find(abilityFields, "anam");
        ObjectField levelField = FindLevelInt(abilityFields);
        GD.Print($"[OBJEDIT] 技能字段 {abilityFields.Count}，Name={abilityName?.Column} 等级字段={levelField?.MetaId}/Lv{levelField?.Level}/Data{levelField?.DataPointer}");
        if (abilityName != null)
        {
            editor.SetField(ObjectCategory.Ability, abilityName, "测试技能");
        }
        if (levelField != null)
        {
            editor.SetField(ObjectCategory.Ability, levelField, "42");
        }
        ObjectField levelsField = Find(abilityFields, "alev");
        bool levelsExpandOk = false;
        if (levelsField != null)
        {
            int beforeCount = editor.Fields(ObjectCategory.Ability).Count;
            editor.SetField(ObjectCategory.Ability, levelsField, "5");
            List<ObjectField> expanded = editor.Fields(ObjectCategory.Ability);
            levelsExpandOk = expanded.Count > beforeCount && FindLevel(expanded, levelField?.MetaId, 5) != null;
            editor.SetField(ObjectCategory.Ability, levelsField, "3");
        }
        GD.Print($"[OBJEDIT] 技能等级展开 3→5 -> {(levelsExpandOk ? "通过" : "失败")}");

        editor.Select(ObjectCategory.Buff, buffId);
        List<ObjectField> buffFields = editor.Fields(ObjectCategory.Buff);
        ObjectField buffName = Find(buffFields, "fnam");
        GD.Print($"[OBJEDIT] 效果字段 {buffFields.Count}，Name={buffName?.Column}");
        if (buffName != null)
        {
            editor.SetField(ObjectCategory.Buff, buffName, "测试效果");
        }

        editor.Select(ObjectCategory.Item, itemId);
        List<ObjectField> itemFields = editor.Fields(ObjectCategory.Item);
        ObjectField itemName = Find(itemFields, "unam");
        ObjectField itemLevel = Find(itemFields, "ilev");
        GD.Print($"[OBJEDIT] 物品字段 {itemFields.Count}，Name={itemName?.Column} Level={itemLevel?.Column}");
        if (itemName != null)
        {
            editor.SetField(ObjectCategory.Item, itemName, "测试物品");
        }
        if (itemLevel != null)
        {
            editor.SetField(ObjectCategory.Item, itemLevel, "9");
        }

        editor.Select(ObjectCategory.Doodad, doodadId);
        List<ObjectField> doodadFields = editor.Fields(ObjectCategory.Doodad);
        ObjectField doodadName = Find(doodadFields, "dnam");
        ObjectField doodadVert = FindLevel(doodadFields, "dvr1", 1);
        GD.Print($"[OBJEDIT] 装饰物字段 {doodadFields.Count}，Name={doodadName?.Column} 变体色={doodadVert?.Column}");
        if (doodadName != null)
        {
            editor.SetField(ObjectCategory.Doodad, doodadName, "测试装饰物");
        }
        if (doodadVert != null)
        {
            editor.SetField(ObjectCategory.Doodad, doodadVert, "128");
        }

        editor.Select(ObjectCategory.Destructable, destructId);
        List<ObjectField> destructFields = editor.Fields(ObjectCategory.Destructable);
        ObjectField destructName = Find(destructFields, "bnam");
        GD.Print($"[OBJEDIT] 可破坏物字段 {destructFields.Count}，Name={destructName?.Column}");
        if (destructName != null)
        {
            editor.SetField(ObjectCategory.Destructable, destructName, "测试可破坏物");
        }

        editor.Select(ObjectCategory.Upgrade, upgradeId);
        List<ObjectField> upgradeFields = editor.Fields(ObjectCategory.Upgrade);
        ObjectField upgradeName1 = FindLevel(upgradeFields, "gnam", 1);
        ObjectField upgradeName2 = FindLevel(upgradeFields, "gnam", 2);
        GD.Print($"[OBJEDIT] 科技字段 {upgradeFields.Count}，Name1={upgradeName1?.Column} Name2={upgradeName2?.Column}");
        if (upgradeName1 != null)
        {
            editor.SetField(ObjectCategory.Upgrade, upgradeName1, "测试科技一");
        }
        if (upgradeName2 != null)
        {
            editor.SetField(ObjectCategory.Upgrade, upgradeName2, "测试科技二");
        }

        document.Save(TempMap);
        MapDocument reloaded = MapDocument.Load(TempMap);
        bool unitOk = CheckUnitRow(reloaded, unitId);
        bool abilityOk = CheckAbilityRow(reloaded, abilityId, levelField);
        bool buffOk = CheckBuffRow(reloaded, buffId);
        bool itemOk = CheckItemRow(reloaded, itemId);
        bool doodadOk = CheckDoodadRow(reloaded, doodadId);
        bool destructOk = CheckDestructRow(reloaded, destructId);
        bool upgradeOk = CheckUpgradeRow(reloaded, upgradeId);
        GD.Print($"[OBJEDIT] 写回重读 单位={(unitOk ? "通过" : "失败")} 技能={(abilityOk ? "通过" : "失败")} 效果={(buffOk ? "通过" : "失败")} "
            + $"物品={(itemOk ? "通过" : "失败")} 装饰物={(doodadOk ? "通过" : "失败")} 可破坏物={(destructOk ? "通过" : "失败")} 科技={(upgradeOk ? "通过" : "失败")}");

        var reloadedEditor = new ObjectEditorController(reloaded);
        bool deleted = reloadedEditor.DeleteObject(ObjectCategory.Unit, unitId);
        bool undoOk = false;
        bool redoOk = false;
        if (deleted)
        {
            reloaded.History.Undo();
            undoOk = reloaded.ObjectData[W3xObjectData.UnitFile].Find(unitId) != null;
            reloaded.History.Redo();
            redoOk = reloaded.ObjectData[W3xObjectData.UnitFile].Find(unitId) == null;
        }
        GD.Print($"[OBJEDIT] 删除/撤销/重做 删除={deleted} 撤销恢复={undoOk} 重做删除={redoOk}");

        reloadedEditor.Select(ObjectCategory.Unit, "hfoo");
        List<ObjectField> baseFields = reloadedEditor.Fields(ObjectCategory.Unit);
        ObjectField baseNameField = Find(baseFields, "unam");
        string baseName = baseNameField == null ? "" : reloadedEditor.RawValue(baseNameField, ObjectCategory.Unit);
        bool baseEditOk = false;
        bool baseUndoOk = false;
        bool baseRedoOk = false;
        bool baseRevertOk = false;
        if (baseNameField != null)
        {
            reloadedEditor.SetField(ObjectCategory.Unit, baseNameField, "基础单位修改");
            W3xObjectDefinition baseRow = reloaded.ObjectData[W3xObjectData.UnitFile].Find("hfoo");
            baseEditOk = baseRow != null && !baseRow.IsCustom && baseRow.Find("unam") != null;
            reloaded.History.Undo();
            baseUndoOk = reloaded.ObjectData[W3xObjectData.UnitFile].Find("hfoo") == null;
            reloaded.History.Redo();
            baseRedoOk = reloaded.ObjectData[W3xObjectData.UnitFile].Find("hfoo")?.Find("unam") != null;
            reloadedEditor.SetField(ObjectCategory.Unit, baseNameField, baseName);
            baseRevertOk = reloaded.ObjectData[W3xObjectData.UnitFile].Find("hfoo") == null;
        }
        GD.Print($"[OBJEDIT] 基础对象编辑 写入={baseEditOk} 撤销={baseUndoOk} 重做={baseRedoOk} 改回基础值移除行={baseRevertOk}");

        reloadedEditor.DeleteObject(ObjectCategory.Ability, abilityId);
        reloadedEditor.DeleteObject(ObjectCategory.Buff, buffId);
        reloadedEditor.DeleteObject(ObjectCategory.Item, itemId);
        reloadedEditor.DeleteObject(ObjectCategory.Doodad, doodadId);
        reloadedEditor.DeleteObject(ObjectCategory.Destructable, destructId);
        reloadedEditor.DeleteObject(ObjectCategory.Upgrade, upgradeId);
        reloaded.Save(CleanMap);
        MapDocument cleaned = MapDocument.Load(CleanMap);
        bool cleanOk = cleaned.ObjectData[W3xObjectData.UnitFile].Find(unitId) == null
            && cleaned.ObjectData[W3xObjectData.AbilityFile].Find(abilityId) == null
            && cleaned.ObjectData[W3xObjectData.BuffFile].Find(buffId) == null
            && cleaned.ObjectData[W3xObjectData.ItemFile].Find(itemId) == null
            && cleaned.ObjectData[W3xObjectData.DoodadFile].Find(doodadId) == null
            && cleaned.ObjectData[W3xObjectData.DestructableFile].Find(destructId) == null
            && cleaned.ObjectData[W3xObjectData.UpgradeFile].Find(upgradeId) == null;
        GD.Print($"[OBJEDIT] 清理重读 自定义对象已移除={(cleanOk ? "通过" : "失败")}");
        GD.Print($"[OBJEDIT] 结论={(unitOk && abilityOk && buffOk && itemOk && doodadOk && destructOk && upgradeOk && undoOk && redoOk && cleanOk && baseEditOk && baseUndoOk && baseRedoOk && baseRevertOk && levelsExpandOk ? "通过" : "失败")}");

        editor.Detach();
        reloadedEditor.Detach();
    }

    public static void RoundTrip(string path)
    {
        string resolved = Core.Tools.CliPath.Resolve(path);
        if (!File.Exists(resolved))
        {
            GD.Print($"[OBJRT] 缺少 {resolved}");
            return;
        }
        byte[] raw = File.ReadAllBytes(resolved);
        string name = Path.GetFileName(resolved);
        W3xObjectData data = W3xObjectData.Parse(raw, name);
        byte[] written = data.ToBytes();
        bool same = raw.Length == written.Length;
        int firstDiff = -1;
        if (same)
        {
            for (int index = 0; index < raw.Length; index++)
            {
                if (raw[index] != written[index])
                {
                    same = false;
                    firstDiff = index;
                    break;
                }
            }
        }
        GD.Print($"[OBJRT] {name} v{data.Version} 原始={raw.Length} 重写={written.Length} "
            + $"一致={(same ? "通过" : "失败")}" + (firstDiff >= 0 ? $" 首差={firstDiff}" : ""));
    }

    private static bool CheckItemRow(MapDocument document, string id)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.ItemFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        bool ok = row?.Find("unam")?.TextValue == "测试物品" && row?.Find("ilev")?.IntegerValue == 9;
        GD.Print($"[OBJEDIT] 物品行 {id} Base={row?.BaseId} Name={row?.Find("unam")?.TextValue} Level={row?.Find("ilev")?.IntegerValue} -> {(ok ? "通过" : "失败")}");
        return ok;
    }

    private static bool CheckDoodadRow(MapDocument document, string id)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.DoodadFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        W3xObjectModification vert = row?.Find("dvr1", 1, 0);
        bool ok = row?.Find("dnam")?.TextValue == "测试装饰物" && vert?.IntegerValue == 128;
        GD.Print($"[OBJEDIT] 装饰物行 {id} Base={row?.BaseId} Name={row?.Find("dnam")?.TextValue} 色={vert?.IntegerValue}/Lv{vert?.Level} -> {(ok ? "通过" : "失败")}");
        return ok;
    }

    private static bool CheckDestructRow(MapDocument document, string id)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.DestructableFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        bool ok = row?.Find("bnam")?.TextValue == "测试可破坏物";
        GD.Print($"[OBJEDIT] 可破坏物行 {id} Base={row?.BaseId} Name={row?.Find("bnam")?.TextValue} -> {(ok ? "通过" : "失败")}");
        return ok;
    }

    private static bool CheckUpgradeRow(MapDocument document, string id)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.UpgradeFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        bool ok = row?.Find("gnam", 1, 0)?.TextValue == "测试科技一"
            && row?.Find("gnam", 2, 0)?.TextValue == "测试科技二";
        GD.Print($"[OBJEDIT] 科技行 {id} Base={row?.BaseId} Name1={row?.Find("gnam", 1)?.TextValue} Name2={row?.Find("gnam", 2)?.TextValue} -> {(ok ? "通过" : "失败")}");
        return ok;
    }

    private static ObjectField Find(List<ObjectField> fields, string metaId)
    {
        foreach (ObjectField field in fields)
        {
            if (field.MetaId == metaId && field.Level == 0)
            {
                return field;
            }
        }
        return null;
    }

    private static ObjectField FindLevel(List<ObjectField> fields, string metaId, int level)
    {
        if (string.IsNullOrEmpty(metaId))
        {
            return null;
        }
        foreach (ObjectField field in fields)
        {
            if (field.MetaId == metaId && field.Level == level)
            {
                return field;
            }
        }
        return null;
    }

    private static ObjectField FindLevelInt(List<ObjectField> fields)
    {
        foreach (ObjectField field in fields)
        {
            if (field.Repeats && field.Level == 1 && field.Type == "int" && field.Slk == "AbilityData")
            {
                return field;
            }
        }
        return null;
    }

    private static bool CheckUnitRow(MapDocument document, string id)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.UnitFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        if (row == null || !row.IsCustom)
        {
            return false;
        }
        W3xObjectModification name = row.Find("unam");
        W3xObjectModification hp = row.Find("uhpm");
        W3xObjectModification speed = row.Find("umvs");
        GD.Print($"[OBJEDIT] 单位行 {id} Base={row.BaseId} Name={name?.TextValue} HP={hp?.IntegerValue} 速度={speed?.IntegerValue}");
        return name?.TextValue == "测试单位" && hp?.IntegerValue == 1234 && speed?.IntegerValue == 300;
    }

    private static bool CheckAbilityRow(MapDocument document, string id, ObjectField levelField)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.AbilityFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        if (row == null || !row.IsCustom)
        {
            return false;
        }
        W3xObjectModification name = row.Find("anam");
        W3xObjectModification level = levelField == null ? null : row.Find(levelField.MetaId, levelField.Level, levelField.DataPointer);
        GD.Print($"[OBJEDIT] 技能行 {id} Base={row.BaseId} Name={name?.TextValue} 等级值={level?.IntegerValue} Level={level?.Level} Data={level?.DataPointer}");
        return name?.TextValue == "测试技能" && level != null && level.IntegerValue == 42 && level.Level == 1 && level.DataPointer == 1;
    }

    private static bool CheckBuffRow(MapDocument document, string id)
    {
        if (!document.ObjectData.TryGetValue(W3xObjectData.BuffFile, out W3xObjectData data))
        {
            return false;
        }
        W3xObjectDefinition row = data.Find(id);
        if (row == null || !row.IsCustom)
        {
            return false;
        }
        W3xObjectModification name = row.Find("fnam");
        GD.Print($"[OBJEDIT] 效果行 {id} Base={row.BaseId} Name={name?.TextValue}");
        return name?.TextValue == "测试效果";
    }
}