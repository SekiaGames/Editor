using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WorldEdit.Core.Formats.W3x;

public sealed record UnitInventoryItem(int Slot, string ItemId);

public sealed record UnitAbilityModification(string AbilityId, bool ActiveForAutocast, int Level);

public sealed record UnitItemDrop(string ItemId, int Chance);

public sealed class UnitItemDropSet
{
    public List<UnitItemDrop> Items { get; } = new();
}

public sealed class UnitPlacement
{
    public string Id = "";
    public uint Variation;

    public float X;
    public float Y;
    public float Z;

    public float Angle;

    public float ScaleX = 1f;
    public float ScaleY = 1f;
    public float ScaleZ = 1f;

    public string SkinId = "";

    public byte Flags = 2;

    public uint Player;

    public byte Unknown1;
    public byte Unknown2;

    public int Hitpoints = -1;
    public int Mana = -1;

    public int DroppedItemTable = -1;
    public readonly List<UnitItemDropSet> DroppedItemSets = new();

    public int Gold;

    public float TargetAcquisition = -1f;

    public int HeroLevel = 1;
    public int HeroStrength;
    public int HeroAgility;
    public int HeroIntelligence;

    public readonly List<UnitInventoryItem> Inventory = new();
    public readonly List<UnitAbilityModification> Abilities = new();

    public int RandomMode = -1;
    public int RandomLevel;
    public int RandomClass;
    public uint RandomTable;
    public uint RandomColumn;
    public readonly List<UnitItemDrop> RandomChoices = new();

    public int CustomTeamColor = -1;
    public int Waygate = -1;
    public int CreationNumber = -1;

    public bool IsItem;

    public bool IsStartingLocation => !IsItem && string.Equals(Id, "sloc", StringComparison.OrdinalIgnoreCase);

    public bool IsScriptRandomUnit => Id is "uDNR" or "bDNR";

    public UnitPlacement Clone()
    {
        var copy = new UnitPlacement
        {
            Id = Id,
            Variation = Variation,
            X = X,
            Y = Y,
            Z = Z,
            Angle = Angle,
            ScaleX = ScaleX,
            ScaleY = ScaleY,
            ScaleZ = ScaleZ,
            SkinId = SkinId,
            Flags = Flags,
            Player = Player,
            Unknown1 = Unknown1,
            Unknown2 = Unknown2,
            Hitpoints = Hitpoints,
            Mana = Mana,
            DroppedItemTable = DroppedItemTable,
            Gold = Gold,
            TargetAcquisition = TargetAcquisition,
            HeroLevel = HeroLevel,
            HeroStrength = HeroStrength,
            HeroAgility = HeroAgility,
            HeroIntelligence = HeroIntelligence,
            RandomMode = RandomMode,
            RandomLevel = RandomLevel,
            RandomClass = RandomClass,
            RandomTable = RandomTable,
            RandomColumn = RandomColumn,
            CustomTeamColor = CustomTeamColor,
            Waygate = Waygate,
            CreationNumber = CreationNumber,
            IsItem = IsItem,
        };
        foreach (UnitItemDropSet set in DroppedItemSets)
        {
            var dropSet = new UnitItemDropSet();
            dropSet.Items.AddRange(set.Items);
            copy.DroppedItemSets.Add(dropSet);
        }
        copy.Inventory.AddRange(Inventory);
        copy.Abilities.AddRange(Abilities);
        copy.RandomChoices.AddRange(RandomChoices);
        return copy;
    }
}

public sealed class W3oUnits
{
    public int Version { get; private set; }
    public int SubVersion { get; private set; }
    public int GameVersion { get; private set; }
    public bool HasSkinId => GameVersion >= 132;
    public byte[] RawBytes { get; private set; }

    public readonly List<UnitPlacement> Entries = new();

    public static W3oUnits Create()
    {
        return new W3oUnits
        {
            Version = 8,
            SubVersion = 11,
            GameVersion = 0,
        };
    }

    public IEnumerable<UnitPlacement> Units
    {
        get
        {
            foreach (UnitPlacement entry in Entries)
            {
                if (!entry.IsItem)
                {
                    yield return entry;
                }
            }
        }
    }

    public IEnumerable<UnitPlacement> Items
    {
        get
        {
            foreach (UnitPlacement entry in Entries)
            {
                if (entry.IsItem)
                {
                    yield return entry;
                }
            }
        }
    }

    public static W3oUnits Parse(byte[] data, Func<string, bool> classify)
    {
        return Parse(data, classify, 0);
    }

    public static W3oUnits Parse(byte[] data, Func<string, bool> classify, int gameVersion)
    {
        if (data == null || data.Length < 16 || Encoding.ASCII.GetString(data, 0, 4) != "W3do")
        {
            throw new InvalidDataException("不是 war3mapUnits.doo");
        }

        var reader = new W3xBinaryReader(data, 4);
        var result = new W3oUnits
        {
            RawBytes = data,
            Version = reader.I32(),
            SubVersion = reader.I32(),
            GameVersion = gameVersion,
        };
        int count = reader.Count(100000);

        for (int i = 0; i < count; i++)
        {
            var entry = new UnitPlacement
            {
                Id = reader.FourCc(),
                Variation = reader.U32(),
                X = reader.F32(),
                Y = reader.F32(),
                Z = reader.F32(),
                Angle = reader.F32(),
                ScaleX = reader.F32(),
                ScaleY = reader.F32(),
                ScaleZ = reader.F32(),
                SkinId = result.HasSkinId ? reader.FourCc() : "",
                Flags = reader.U8(),
                Player = reader.U32(),
                Unknown1 = reader.U8(),
                Unknown2 = reader.U8(),
                Hitpoints = reader.I32(),
                Mana = reader.I32(),
            };

            if (result.Version > 7)
            {
                entry.DroppedItemTable = reader.I32();
            }

            int setCount = reader.Count(256);
            for (int set = 0; set < setCount; set++)
            {
                var dropSet = new UnitItemDropSet();
                int dropCount = reader.Count(256);
                for (int drop = 0; drop < dropCount; drop++)
                {
                    dropSet.Items.Add(new UnitItemDrop(reader.FourCc(), reader.I32()));
                }
                entry.DroppedItemSets.Add(dropSet);
            }

            entry.Gold = reader.I32();
            entry.TargetAcquisition = reader.F32();
            entry.HeroLevel = reader.I32();

            if (result.Version > 7)
            {
                entry.HeroStrength = reader.I32();
                entry.HeroAgility = reader.I32();
                entry.HeroIntelligence = reader.I32();
            }

            int inventory = reader.Count(64);
            for (int slot = 0; slot < inventory; slot++)
            {
                int index = reader.I32();
                string itemId = reader.FourCc();
                entry.Inventory.Add(new UnitInventoryItem(index, itemId));
            }

            int abilities = reader.Count(256);
            for (int ability = 0; ability < abilities; ability++)
            {
                string abilityId = reader.FourCc();
                bool autocast = reader.I32() != 0;
                int level = reader.I32();
                entry.Abilities.Add(new UnitAbilityModification(abilityId, autocast, level));
            }

            entry.RandomMode = reader.I32();
            switch (entry.RandomMode)
            {
                case 0:
                    entry.RandomLevel = reader.U8() | (reader.U8() << 8) | (reader.U8() << 16);
                    entry.RandomClass = reader.U8();
                    break;
                case 1:
                    entry.RandomTable = reader.U32();
                    entry.RandomColumn = reader.U32();
                    break;
                case 2:
                    int choices = reader.Count(256);
                    for (int choice = 0; choice < choices; choice++)
                    {
                        entry.RandomChoices.Add(new UnitItemDrop(reader.FourCc(), reader.I32()));
                    }
                    break;
            }

            entry.CustomTeamColor = reader.I32();
            entry.Waygate = reader.I32();
            entry.CreationNumber = reader.I32();

            entry.IsItem = classify != null && classify(entry.Id);
            result.Entries.Add(entry);
        }

        return result;
    }

    public byte[] ToBytes()
    {
        var writer = new W3xBinaryWriter();
        writer.FourCc("W3do");
        writer.I32(Version);
        writer.I32(SubVersion);
        writer.I32(Entries.Count);

        foreach (UnitPlacement entry in Entries)
        {
            writer.FourCc(entry.Id);
            writer.U32(entry.Variation);
            writer.F32(entry.X);
            writer.F32(entry.Y);
            writer.F32(entry.Z);
            writer.F32(entry.Angle);
            writer.F32(entry.ScaleX);
            writer.F32(entry.ScaleY);
            writer.F32(entry.ScaleZ);
            if (HasSkinId)
            {
                writer.FourCc(string.IsNullOrEmpty(entry.SkinId) ? entry.Id : entry.SkinId);
            }
            writer.U8(entry.Flags);
            writer.U32(entry.Player);
            writer.U8(entry.Unknown1);
            writer.U8(entry.Unknown2);
            writer.I32(entry.Hitpoints);
            writer.I32(entry.Mana);
            if (Version > 7)
            {
                writer.I32(entry.DroppedItemTable);
            }

            writer.I32(entry.DroppedItemSets.Count);
            foreach (UnitItemDropSet dropSet in entry.DroppedItemSets)
            {
                writer.I32(dropSet.Items.Count);
                foreach (UnitItemDrop drop in dropSet.Items)
                {
                    writer.FourCc(drop.ItemId);
                    writer.I32(drop.Chance);
                }
            }

            writer.I32(entry.Gold);
            writer.F32(entry.TargetAcquisition);
            writer.I32(entry.HeroLevel);
            if (Version > 7)
            {
                writer.I32(entry.HeroStrength);
                writer.I32(entry.HeroAgility);
                writer.I32(entry.HeroIntelligence);
            }

            writer.I32(entry.Inventory.Count);
            foreach (UnitInventoryItem item in entry.Inventory)
            {
                writer.I32(item.Slot);
                writer.FourCc(item.ItemId);
            }

            writer.I32(entry.Abilities.Count);
            foreach (UnitAbilityModification ability in entry.Abilities)
            {
                writer.FourCc(ability.AbilityId);
                writer.I32(ability.ActiveForAutocast ? 1 : 0);
                writer.I32(ability.Level);
            }

            writer.I32(entry.RandomMode);
            switch (entry.RandomMode)
            {
                case 0:
                    writer.U8((byte)(entry.RandomLevel & 0xFF));
                    writer.U8((byte)((entry.RandomLevel >> 8) & 0xFF));
                    writer.U8((byte)((entry.RandomLevel >> 16) & 0xFF));
                    writer.U8((byte)(entry.RandomClass & 0xFF));
                    break;
                case 1:
                    writer.U32(entry.RandomTable);
                    writer.U32(entry.RandomColumn);
                    break;
                case 2:
                    writer.I32(entry.RandomChoices.Count);
                    foreach (UnitItemDrop choice in entry.RandomChoices)
                    {
                        writer.FourCc(choice.ItemId);
                        writer.I32(choice.Chance);
                    }
                    break;
            }

            writer.I32(entry.CustomTeamColor);
            writer.I32(entry.Waygate);
            writer.I32(entry.CreationNumber);
        }

        return writer.ToArray();
    }
}
