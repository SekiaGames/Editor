using Godot;
using OpenWC3.Tables;

namespace WorldEdit.Assets;

public static class TableRegistry
{
    public const string PackEntry = "res://extract/Tables/tables.bin";

    private static BinaryTableRegistry _instance;

    public static BinaryTableRegistry Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new BinaryTableRegistry();
                byte[] bytes = ReadPackBytes();
                if (bytes != null && bytes.Length > 0)
                {
                    _instance.LoadFromPackBytes(bytes);
                }
                else
                {
                    GD.PushError($"[TABLE] 找不到二进制表 {PackEntry}");
                }
            }
            return _instance;
        }
    }

    public static bool TryGet(string nameOrPath, out BinaryTable table)
    {
        return Instance.TryGet(nameOrPath, out table);
    }

    private static byte[] ReadPackBytes()
    {
        if (!Godot.FileAccess.FileExists(PackEntry))
        {
            return null;
        }
        Godot.FileAccess file = Godot.FileAccess.Open(PackEntry, Godot.FileAccess.ModeFlags.Read);
        if (file == null)
        {
            return null;
        }
        byte[] bytes = file.GetBuffer((long)file.GetLength());
        file.Close();
        return bytes;
    }
}
