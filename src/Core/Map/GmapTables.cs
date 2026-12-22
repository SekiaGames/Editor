using System.Collections.Generic;
using ET;
using WorldEdit.Core.Tools;

namespace WorldEdit.Core.Map;

public static class GmapTables
{
    public const string EntryPath = "war3map.tables.bin";

    public static byte[] Build()
    {
        var tables = new List<Table>();
        foreach (string name in WorldEdit.Assets.TableRegistry.Names)
        {
            if (WorldEdit.Assets.TableRegistry.TryGet(name, out Table table))
            {
                tables.Add(table);
            }
        }
        return TableSaver.SaveMapPack(tables);
    }
}
