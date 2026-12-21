using System.Collections.Generic;
using ET.Tables;

namespace WorldEdit.Core.Map;

public static class GmapTables
{
    public static byte[] Build()
    {
        var tables = new List<BinaryTable>();
        foreach (string name in WorldEdit.Assets.TableRegistry.Instance.Names)
        {
            if (WorldEdit.Assets.TableRegistry.TryGet(name, out BinaryTable table))
            {
                tables.Add(table);
            }
        }
        return MapTables.Pack(tables, WorldEdit.Assets.TableRegistry.Instance);
    }
}
