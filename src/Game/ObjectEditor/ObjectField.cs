using System;

namespace WorldEdit.ObjectEditor;

public static class ObjectFieldTypes
{
    public static bool IsList(string type)
    {
        return type is "unitList" or "upgradeList" or "abilityList" or "abilitySkinList" or "heroAbilityList"
            or "buffList" or "techList" or "targetList" or "tilesetList" or "stringList"
            || type.EndsWith("List", StringComparison.Ordinal);
    }
}

public sealed class ObjectField
{
    public string MetaId = "";
    public string Field = "";
    public string Column = "";
    public int Level;
    public int DataPointer;
    public string Type = "string";
    public string Slk = "";
    public string CategoryKey = "";
    public string CategoryName = "";
    public string DisplayName = "";
    public int RepeatIndex;
    public bool Repeats;

    public string Caption => Repeats && Level > 0 ? $"{DisplayName} (等级 {Level})" : DisplayName;

    public string EditKey => MetaId + "/" + Level + "/" + DataPointer;
}