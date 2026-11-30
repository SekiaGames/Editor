using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WorldEdit.Core.Formats.W3x;

public sealed class W3xObjectModification
{
    public string FieldId = "";
    public int Type;
    public int Level;
    public int DataPointer;
    public byte[] ValueBytes = Array.Empty<byte>();
    public byte[] EndToken = Array.Empty<byte>();

    public W3xObjectModification Clone()
    {
        return new W3xObjectModification
        {
            FieldId = FieldId,
            Type = Type,
            Level = Level,
            DataPointer = DataPointer,
            ValueBytes = (byte[])ValueBytes.Clone(),
            EndToken = (byte[])EndToken.Clone(),
        };
    }

    public bool IsText => Type == 3;

    public int IntegerValue => ValueBytes.Length >= 4 ? BitConverter.ToInt32(ValueBytes, 0) : 0;

    public float RealValue => ValueBytes.Length >= 4 ? BitConverter.ToSingle(ValueBytes, 0) : 0f;

    public string TextValue
    {
        get
        {
            if (Type != 3 || ValueBytes.Length == 0)
            {
                return "";
            }
            int length = ValueBytes.Length;
            if (ValueBytes[length - 1] == 0)
            {
                length--;
            }
            return Encoding.UTF8.GetString(ValueBytes, 0, length);
        }
    }
}

public sealed class W3xObjectDefinition
{
    public string BaseId = "";
    public string NewId = "";
    public byte[] FlagsBytes = Array.Empty<byte>();
    public List<W3xObjectModification> Modifications { get; } = new();

    public string Id => string.IsNullOrEmpty(NewId) ? BaseId : NewId;

    public bool IsCustom => !string.Equals(Id, BaseId, StringComparison.Ordinal);

    public W3xObjectDefinition Clone()
    {
        var clone = new W3xObjectDefinition
        {
            BaseId = BaseId,
            NewId = NewId,
            FlagsBytes = (byte[])FlagsBytes.Clone(),
        };
        foreach (W3xObjectModification modification in Modifications)
        {
            clone.Modifications.Add(modification.Clone());
        }
        return clone;
    }

    public W3xObjectModification Find(string fieldId, int level = 0, int dataPointer = 0)
    {
        for (int i = Modifications.Count - 1; i >= 0; i--)
        {
            W3xObjectModification modification = Modifications[i];
            if (string.Equals(modification.FieldId, fieldId, StringComparison.Ordinal)
                && modification.Level == level
                && modification.DataPointer == dataPointer)
            {
                return modification;
            }
        }
        return null;
    }
}

public sealed class W3xObjectData
{
    public const string UnitFile = "war3map.w3u";
    public const string DoodadFile = "war3map.w3d";
    public const string DestructableFile = "war3map.w3b";
    public const string AbilityFile = "war3map.w3a";
    public const string UpgradeFile = "war3map.w3q";
    public const string ItemFile = "war3map.w3t";
    public const string BuffFile = "war3map.w3h";

    public static readonly string[] AllFiles =
    {
        UnitFile, DoodadFile, DestructableFile, AbilityFile, UpgradeFile, ItemFile, BuffFile,
    };

    public int Version { get; private set; }
    public string FileName { get; private set; }
    public bool Extended { get; private set; }
    public byte[] TrailingBytes { get; private set; } = Array.Empty<byte>();
    public byte[] RawBytes { get; private set; }

    public List<W3xObjectDefinition> OriginalObjects { get; } = new();
    public List<W3xObjectDefinition> CustomObjects { get; } = new();

    public IEnumerable<W3xObjectDefinition> Objects
    {
        get
        {
            foreach (W3xObjectDefinition definition in OriginalObjects)
            {
                yield return definition;
            }
            foreach (W3xObjectDefinition definition in CustomObjects)
            {
                yield return definition;
            }
        }
    }

    public static bool UsesExtendedFields(string fileName)
    {
        return string.Equals(fileName, DoodadFile, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, AbilityFile, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, UpgradeFile, StringComparison.OrdinalIgnoreCase);
    }

    public static W3xObjectData Create(string fileName)
    {
        return new W3xObjectData
        {
            FileName = fileName,
            Extended = UsesExtendedFields(fileName),
            Version = 3,
        };
    }

    public W3xObjectDefinition GetOrCreateRow(string id, string baseId)
    {
        W3xObjectDefinition definition = Find(id);
        if (definition != null)
        {
            return definition;
        }

        definition = new W3xObjectDefinition
        {
            BaseId = baseId,
            NewId = id,
            FlagsBytes = Array.Empty<byte>(),
        };
        if (string.Equals(id, baseId, StringComparison.Ordinal))
        {
            OriginalObjects.Add(definition);
        }
        else
        {
            CustomObjects.Add(definition);
        }
        return definition;
    }

    public void ReplaceRow(W3xObjectDefinition row)
    {
        RemoveRow(row.Id);
        if (row.IsCustom)
        {
            CustomObjects.Add(row);
        }
        else
        {
            OriginalObjects.Add(row);
        }
    }

    public bool RemoveRow(string id)
    {
        for (int index = CustomObjects.Count - 1; index >= 0; index--)
        {
            if (string.Equals(CustomObjects[index].Id, id, StringComparison.Ordinal))
            {
                CustomObjects.RemoveAt(index);
                return true;
            }
        }
        for (int index = OriginalObjects.Count - 1; index >= 0; index--)
        {
            if (string.Equals(OriginalObjects[index].Id, id, StringComparison.Ordinal))
            {
                OriginalObjects.RemoveAt(index);
                return true;
            }
        }
        return false;
    }

    public W3xObjectDefinition Find(string id)
    {
        W3xObjectDefinition found = null;
        foreach (W3xObjectDefinition definition in Objects)
        {
            if (string.Equals(definition.Id, id, StringComparison.Ordinal))
            {
                found = definition;
            }
        }
        return found;
    }

    public string ResolveBaseId(string id, int depth = 0)
    {
        if (depth > 16)
        {
            return id;
        }
        W3xObjectDefinition definition = Find(id);
        if (definition == null || !definition.IsCustom)
        {
            return id;
        }
        return ResolveBaseId(definition.BaseId, depth + 1);
    }

    public static W3xObjectData Parse(byte[] data, string fileName)
    {
        if (data == null || data.Length < 8)
        {
            throw new InvalidDataException($"{fileName} 太短");
        }

        var reader = new W3xBinaryReader(data);
        var result = new W3xObjectData
        {
            RawBytes = data,
            FileName = fileName,
            Extended = UsesExtendedFields(fileName),
            Version = reader.I32(),
        };
        if (result.Version < 1 || result.Version > 3)
        {
            throw new InvalidDataException($"{fileName} 物体数据版本 {result.Version} 不受支持");
        }

        try
        {
            result.ReadTail(reader, false);
        }
        catch (InvalidDataException) when (result.Version == 3)
        {
            result.OriginalObjects.Clear();
            result.CustomObjects.Clear();
            result.TrailingBytes = Array.Empty<byte>();
            var legacy = new W3xBinaryReader(data);
            legacy.I32();
            result.ReadTail(legacy, true);
        }
        return result;
    }

    private void ReadTail(W3xBinaryReader reader, bool legacyFlags)
    {
        ReadSet(reader, OriginalObjects, legacyFlags);
        ReadSet(reader, CustomObjects, legacyFlags);
        if (reader.Remaining > 0)
        {
            TrailingBytes = reader.Bytes(reader.Remaining);
        }
    }

    private void ReadSet(W3xBinaryReader reader, List<W3xObjectDefinition> target, bool legacyFlags)
    {
        int count = reader.Count(100000);
        for (int i = 0; i < count; i++)
        {
            var definition = new W3xObjectDefinition
            {
                BaseId = reader.FourCc(),
                NewId = reader.FourCc(),
            };
            if (legacyFlags)
            {
                int flagCount = reader.Count(64);
                definition.FlagsBytes = reader.Bytes(flagCount * 4);
            }

            int modifications = reader.Count(200000);
            for (int modification = 0; modification < modifications; modification++)
            {
                var entry = new W3xObjectModification
                {
                    FieldId = reader.FourCc(),
                    Type = reader.I32(),
                };
                if (!legacyFlags && Version == 3 && entry.FieldId.Length > 0 && entry.FieldId[0] == '\0')
                {
                    throw new InvalidDataException($"{FileName} 检测到旧版每对象 flags 字段");
                }
                if (entry.Type < 0 || entry.Type > 3)
                {
                    throw new InvalidDataException($"{FileName} 字段 {entry.FieldId} 的值类型 {entry.Type} 不受支持");
                }
                if (Extended)
                {
                    entry.Level = reader.I32();
                    entry.DataPointer = reader.I32();
                }
                entry.ValueBytes = entry.Type == 3 ? reader.NullStringBytes() : reader.Bytes(4);
                entry.EndToken = reader.Bytes(4);
                definition.Modifications.Add(entry);
            }
            target.Add(definition);
        }
    }

    public byte[] ToBytes()
    {
        var writer = new W3xBinaryWriter();
        writer.I32(Version);
        WriteSet(writer, OriginalObjects);
        WriteSet(writer, CustomObjects);
        writer.Bytes(TrailingBytes);
        return writer.ToArray();
    }

    private void WriteSet(W3xBinaryWriter writer, List<W3xObjectDefinition> source)
    {
        writer.I32(source.Count);
        foreach (W3xObjectDefinition definition in source)
        {
            writer.FourCc(definition.BaseId);
            writer.FourCc(definition.NewId);
            writer.I32(definition.Modifications.Count);
            foreach (W3xObjectModification modification in definition.Modifications)
            {
                writer.FourCc(modification.FieldId);
                writer.I32(modification.Type);
                if (Extended)
                {
                    writer.I32(modification.Level);
                    writer.I32(modification.DataPointer);
                }
                if (modification.Type == 3)
                {
                    if (modification.ValueBytes.Length > 0 && modification.ValueBytes[^1] == 0)
                    {
                        writer.Bytes(modification.ValueBytes);
                    }
                    else
                    {
                        writer.NullStringBytes(modification.ValueBytes);
                    }
                }
                else
                {
                    if (modification.ValueBytes.Length >= 4)
                    {
                        writer.Bytes(modification.ValueBytes.AsSpan(0, 4).ToArray());
                    }
                    else
                    {
                        writer.Bytes(modification.ValueBytes);
                        writer.Skip(4 - modification.ValueBytes.Length);
                    }
                }
                if (modification.EndToken.Length >= 4)
                {
                    writer.Bytes(modification.EndToken.AsSpan(0, 4).ToArray());
                }
                else
                {
                    writer.Bytes(modification.EndToken);
                    writer.Skip(4 - modification.EndToken.Length);
                }
            }
        }
    }
}
