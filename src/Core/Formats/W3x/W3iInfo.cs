using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WorldEdit.Core.Formats.W3x;

public sealed record W3iPlayer(
    int Id,
    int Controller,
    int Race,
    int Flags,
    string Name,
    float StartX,
    float StartY,
    int AllyLow,
    int AllyHigh,
    int EnemyLow,
    int EnemyHigh)
{
    public const int FixedStartPositionFlag = 1;

    public bool FixedStartPosition => (Flags & FixedStartPositionFlag) != 0;
}

public sealed record W3iForce(int Flags, uint PlayerMask, string Name)
{
    public const int AlliedFlag = 1;
    public const int AlliedVictoryFlag = 2;
    public const int SharedVisionFlag = 8;
    public const int SharedControlFlag = 16;
    public const int SharedAdvancedControlFlag = 32;

    public bool ContainsPlayer(int playerId)
    {
        return playerId is >= 0 and < 32 && (PlayerMask & (1u << playerId)) != 0;
    }
}

public sealed class W3iEnvironment
{
    public int FogStyle { get; init; }
    public bool UseTerrainFog => FogStyle != 0;
    public float FogHeightStart { get; init; }
    public float FogHeightEnd { get; init; }
    public float FogDensity { get; init; }
    public byte[] FogColorBgra { get; init; } = new byte[4];
    public string GlobalWeather { get; init; } = "";
    public string SoundEnvironment { get; init; } = "";
    public char LightEnvTileset { get; init; }
    public byte[] WaterVertexColorBgra { get; init; } = new byte[4];
}

public sealed class W3iInfo
{
    public const int MeleeMapFlag = 0x0004;
    public const int MaskedAreasPartiallyVisibleFlag = 0x0010;
    public const int FixedPlayerSettingsFlag = 0x0020;
    public const int CustomForcesFlag = 0x0040;
    public const int HideMinimapPreviewFlag = 0x0001;
    public const int CliffShoreWavesFlag = 0x0800;
    public const int RollingShoreWavesFlag = 0x1000;
    public const int ItemClassificationFlag = 0x8000;

    public int FormatVersion { get; private set; }
    public int SaveCount { get; private set; }
    public int EditorVersion { get; private set; }

    public bool HasGameVersion => FormatVersion > 27;
    public int GameMajor { get; private set; }
    public int GameMinor { get; private set; }
    public int GamePatch { get; private set; }
    public int GameBuild { get; private set; }
    public int GameVersionNumber => GameMajor * 100 + GameMinor;

    public string NameRef { get; private set; }
    public string AuthorRef { get; private set; }
    public string DescriptionRef { get; private set; }
    public string PlayersRef { get; private set; }

    public float[] CameraBounds { get; private set; } = new float[8];
    public int[] CameraBoundsComplements { get; private set; } = new int[4];

    public int PlayableWidth { get; private set; }
    public int PlayableHeight { get; private set; }
    public int Flags { get; private set; }
    public char Tileset { get; private set; }
    public int CampaignBackground { get; private set; }

    public string LoadingScreenModel { get; private set; } = "";
    public string LoadingScreenText { get; private set; } = "";
    public string LoadingScreenTitle { get; private set; } = "";
    public string LoadingScreenSubtitle { get; private set; } = "";
    public int GameDataSet { get; private set; }
    public string PrologueScreenModel { get; private set; } = "";
    public string PrologueText { get; private set; } = "";
    public string PrologueTitle { get; private set; } = "";
    public string PrologueSubtitle { get; private set; } = "";

    public W3iEnvironment Environment { get; private set; } = new();

    public string MinimapTgaPath { get; private set; } = "";
    public int MinimapTgaWidth { get; private set; }
    public int MinimapTgaHeight { get; private set; }

    public List<W3iPlayer> Players { get; } = new();
    public List<W3iForce> Forces { get; } = new();

    public byte[] RawBytes { get; private set; }

    public bool Missing { get; private set; }

    private int _extra28;
    private int _extra31a;
    private int _extra31b;
    private int _extra32a;
    private int _extra32b;
    private int _extra33;
    private bool _hasMinimapTga;
    private bool _hasPlayersSection;
    private bool _hasForcesSection;
    private byte[] _trailingBytes = Array.Empty<byte>();

    public bool IsMelee => (Flags & MeleeMapFlag) != 0;
    public bool UsesCustomForces => (Flags & CustomForcesFlag) != 0;
    public bool HasFixedPlayerSettings => (Flags & FixedPlayerSettingsFlag) != 0;
    public bool MaskedAreasPartiallyVisible => (Flags & MaskedAreasPartiallyVisibleFlag) != 0;

    public static W3iInfo CreateMissing()
    {
        return new W3iInfo
        {
            Missing = true,
            NameRef = "",
            AuthorRef = "",
            DescriptionRef = "",
            PlayersRef = "",
        };
    }

    public static W3iInfo Parse(byte[] data)
    {
        if (data == null || data.Length < 16)
        {
            throw new InvalidDataException("war3map.w3i 太短");
        }

        var reader = new W3xBinaryReader(data);
        var info = new W3iInfo
        {
            RawBytes = data,
            FormatVersion = reader.I32(),
            SaveCount = reader.I32(),
            EditorVersion = reader.I32(),
        };

        if (info.HasGameVersion)
        {
            info.GameMajor = reader.I32();
            info.GameMinor = reader.I32();
            info.GamePatch = reader.I32();
            info.GameBuild = reader.I32();
        }

        info.NameRef = reader.NullString(Encoding.UTF8);
        info.AuthorRef = reader.NullString(Encoding.UTF8);
        info.DescriptionRef = reader.NullString(Encoding.UTF8);
        info.PlayersRef = reader.NullString(Encoding.UTF8);

        for (int i = 0; i < 8; i++)
        {
            info.CameraBounds[i] = reader.F32();
        }
        for (int i = 0; i < 4; i++)
        {
            info.CameraBoundsComplements[i] = reader.I32();
        }

        info.PlayableWidth = reader.I32();
        info.PlayableHeight = reader.I32();
        info.Flags = reader.I32();
        info.Tileset = (char)reader.U8();
        info.CampaignBackground = reader.I32();

        if (info.FormatVersion > 24)
        {
            info.LoadingScreenModel = reader.NullString(Encoding.UTF8);
        }
        info.LoadingScreenText = reader.NullString(Encoding.UTF8);
        info.LoadingScreenTitle = reader.NullString(Encoding.UTF8);
        info.LoadingScreenSubtitle = reader.NullString(Encoding.UTF8);

        info.GameDataSet = reader.I32();
        if (info.FormatVersion > 24)
        {
            info.PrologueScreenModel = reader.NullString(Encoding.UTF8);
        }
        info.PrologueText = reader.NullString(Encoding.UTF8);
        info.PrologueTitle = reader.NullString(Encoding.UTF8);
        info.PrologueSubtitle = reader.NullString(Encoding.UTF8);

        if (info.FormatVersion > 24)
        {
            info.Environment = ReadEnvironment(reader);
        }

        if (info.FormatVersion >= 28)
        {
            info._extra28 = reader.I32();
        }
        if (info.FormatVersion >= 31)
        {
            info._extra31a = reader.I32();
            info._extra31b = reader.I32();
        }
        if (info.FormatVersion >= 32)
        {
            info._extra32a = reader.I32();
            info._extra32b = reader.I32();
        }
        if (info.FormatVersion >= 33)
        {
            info._extra33 = reader.I32();
        }

        ReadMinimap(reader, info);
        ReadPlayers(reader, info);
        ReadForces(reader, info);
        if (reader.Remaining > 0)
        {
            info._trailingBytes = reader.Bytes(reader.Remaining);
        }
        return info;
    }

    private static W3iEnvironment ReadEnvironment(W3xBinaryReader reader)
    {
        int fogStyle = reader.I32();
        float fogStart = reader.F32();
        float fogEnd = reader.F32();
        float fogDensity = reader.F32();
        byte[] fogColor = reader.Bytes(4);
        string weather = reader.FourCc();
        string sound = reader.NullString(Encoding.UTF8);
        char light = (char)reader.U8();
        byte[] water = reader.Bytes(4);
        return new W3iEnvironment
        {
            FogStyle = fogStyle,
            FogHeightStart = fogStart,
            FogHeightEnd = fogEnd,
            FogDensity = fogDensity,
            FogColorBgra = fogColor,
            GlobalWeather = weather,
            SoundEnvironment = sound,
            LightEnvTileset = light,
            WaterVertexColorBgra = water,
        };
    }

    private static void ReadMinimap(W3xBinaryReader reader, W3iInfo info)
    {
        if (reader.AtEnd)
        {
            return;
        }
        int probe = reader.Position;
        string path = reader.NullString(Encoding.UTF8);
        if (IsMinimapPath(path) && reader.Remaining >= 8)
        {
            info._hasMinimapTga = true;
            info.MinimapTgaPath = path;
            info.MinimapTgaWidth = reader.I32();
            info.MinimapTgaHeight = reader.I32();
            return;
        }
        reader.Position = probe;
    }

    private static bool IsMinimapPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 260 || path.IndexOf('.') < 0)
        {
            return false;
        }
        foreach (char c in path)
        {
            if (c < 32 || c > 126)
            {
                return false;
            }
        }
        return true;
    }

    private static void ReadPlayers(W3xBinaryReader reader, W3iInfo info)
    {
        if (reader.Remaining < 4)
        {
            return;
        }
        info._hasPlayersSection = true;
        int count = reader.Count(32);
        for (int i = 0; i < count; i++)
        {
            int id = reader.I32();
            int controller = reader.I32();
            int race = reader.I32();
            int flags = reader.I32();
            string name = reader.NullString(Encoding.UTF8);
            float startX = reader.F32();
            float startY = reader.F32();
            int allyLow = reader.I32();
            int allyHigh = reader.I32();
            int enemyLow = 0;
            int enemyHigh = 0;
            if (info.FormatVersion >= 31)
            {
                enemyLow = reader.I32();
                enemyHigh = reader.I32();
            }
            info.Players.Add(new W3iPlayer(id, controller, race, flags, name, startX, startY, allyLow, allyHigh, enemyLow, enemyHigh));
        }
    }

    private static void ReadForces(W3xBinaryReader reader, W3iInfo info)
    {
        if (reader.Remaining < 4)
        {
            return;
        }
        info._hasForcesSection = true;
        int count = reader.Count(32);
        for (int i = 0; i < count; i++)
        {
            int flags = reader.I32();
            uint mask = reader.U32();
            string name = reader.NullString(Encoding.UTF8);
            info.Forces.Add(new W3iForce(flags, mask, name));
        }
    }

    public static int ExtractStringId(string reference)
    {
        const string prefix = "TRIGSTR_";
        if (reference != null && reference.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(reference[prefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
        {
            return id;
        }
        return -1;
    }

    public string ResolveName(WtsDocument strings)
    {
        return Resolve(NameRef, strings);
    }

    public static string Resolve(string reference, WtsDocument strings)
    {
        int id = ExtractStringId(reference);
        return id >= 0 ? strings?.Get(id) ?? reference : reference;
    }

    public void ResolveStrings(WtsDocument strings)
    {
        if (strings == null)
        {
            return;
        }
        LoadingScreenText = Resolve(LoadingScreenText, strings);
        LoadingScreenTitle = Resolve(LoadingScreenTitle, strings);
        LoadingScreenSubtitle = Resolve(LoadingScreenSubtitle, strings);
        PrologueText = Resolve(PrologueText, strings);
        PrologueTitle = Resolve(PrologueTitle, strings);
        PrologueSubtitle = Resolve(PrologueSubtitle, strings);
    }

    public static int NameStringId(byte[] w3i)
    {
        return ExtractStringId(Parse(w3i).NameRef);
    }

    public void SetNameRef(string name)
    {
        NameRef = name ?? "";
    }

    public void SetAuthorRef(string author)
    {
        AuthorRef = author ?? "";
    }

    public void SetDescriptionRef(string description)
    {
        DescriptionRef = description ?? "";
    }

    public void SetPlayersRef(string players)
    {
        PlayersRef = players ?? "";
    }

    public void SetFlags(int flags)
    {
        Flags = flags;
    }

    public void SetFlag(int mask, bool on)
    {
        Flags = on ? Flags | mask : Flags & ~mask;
    }

    public void SetTileset(char tileset)
    {
        Tileset = tileset;
    }

    public void SetCampaignBackground(int value)
    {
        CampaignBackground = value;
    }

    public void SetGameDataSet(int value)
    {
        GameDataSet = value;
    }

    public void SetLoadingScreen(string model, string text, string title, string subtitle)
    {
        if (!string.IsNullOrEmpty(model))
        {
            EnsureModernFormat();
        }
        LoadingScreenModel = model ?? "";
        LoadingScreenText = text ?? "";
        LoadingScreenTitle = title ?? "";
        LoadingScreenSubtitle = subtitle ?? "";
    }

    public void SetLoadingScreenTexts(string text, string title, string subtitle)
    {
        LoadingScreenText = text ?? "";
        LoadingScreenTitle = title ?? "";
        LoadingScreenSubtitle = subtitle ?? "";
    }

    public void SetEnvironment(W3iEnvironment environment)
    {
        EnsureModernFormat();
        Environment = environment ?? new W3iEnvironment();
    }

    private void EnsureModernFormat()
    {
        if (FormatVersion > 24)
        {
            return;
        }
        FormatVersion = 25;
    }

    public void ReplacePlayers(IEnumerable<W3iPlayer> players)
    {
        Players.Clear();
        if (players != null)
        {
            Players.AddRange(players);
        }
        _hasPlayersSection = Players.Count > 0;
    }

    public void ReplaceForces(IEnumerable<W3iForce> forces)
    {
        Forces.Clear();
        if (forces != null)
        {
            Forces.AddRange(forces);
        }
        _hasForcesSection = Forces.Count > 0;
        if (Forces.Count > 0)
        {
            Flags |= CustomForcesFlag;
        }
        else
        {
            Flags &= ~CustomForcesFlag;
        }
    }

    public void SetPlayableArea(int unplayableLeft, int unplayableRight, int unplayableBottom, int unplayableTop,
        int terrainWidth, int terrainHeight, float offsetX, float offsetY)
    {
        CameraBoundsComplements[0] = Math.Max(0, unplayableLeft);
        CameraBoundsComplements[1] = Math.Max(0, unplayableRight);
        CameraBoundsComplements[2] = Math.Max(0, unplayableBottom);
        CameraBoundsComplements[3] = Math.Max(0, unplayableTop);
        PlayableWidth = Math.Max(0, terrainWidth - 1 - CameraBoundsComplements[0] - CameraBoundsComplements[1]);
        PlayableHeight = Math.Max(0, terrainHeight - 1 - CameraBoundsComplements[2] - CameraBoundsComplements[3]);

        float left = (CameraBoundsComplements[0] + 4) * 128f + offsetX;
        float bottom = (CameraBoundsComplements[2] + 2) * 128f + offsetY;
        float right = (terrainWidth - 1 - CameraBoundsComplements[1] - 4) * 128f + offsetX;
        float top = (terrainHeight - 1 - CameraBoundsComplements[3] - 2) * 128f + offsetY;
        CameraBounds[0] = left;
        CameraBounds[1] = bottom;
        CameraBounds[2] = right;
        CameraBounds[3] = top;
        CameraBounds[4] = left;
        CameraBounds[5] = top;
        CameraBounds[6] = right;
        CameraBounds[7] = bottom;
    }

    public static W3iInfo CreateDefault(char tileset, int terrainWidth, int terrainHeight, float offsetX, float offsetY)
    {
        var info = new W3iInfo
        {
            FormatVersion = 25,
            SaveCount = 1,
            EditorVersion = 6061,
            NameRef = "Just another Warcraft III map",
            AuthorRef = "Unknown",
            DescriptionRef = "Nondescript",
            PlayersRef = "Any",
            Tileset = tileset,
            CampaignBackground = -1,
            GameDataSet = 0,
            Missing = false,
        };
        info.SetPlayableArea(0, 0, 0, 0, terrainWidth, terrainHeight, offsetX, offsetY);
        return info;
    }

    public byte[] ToBytes()
    {
        var writer = new W3xBinaryWriter();
        writer.I32(FormatVersion);
        writer.I32(SaveCount);
        writer.I32(EditorVersion);
        if (HasGameVersion)
        {
            writer.I32(GameMajor);
            writer.I32(GameMinor);
            writer.I32(GamePatch);
            writer.I32(GameBuild);
        }

        writer.NullString(NameRef);
        writer.NullString(AuthorRef);
        writer.NullString(DescriptionRef);
        writer.NullString(PlayersRef);

        for (int i = 0; i < 8; i++)
        {
            writer.F32(i < CameraBounds.Length ? CameraBounds[i] : 0f);
        }
        for (int i = 0; i < 4; i++)
        {
            writer.I32(i < CameraBoundsComplements.Length ? CameraBoundsComplements[i] : 0);
        }

        writer.I32(PlayableWidth);
        writer.I32(PlayableHeight);
        writer.I32(Flags);
        writer.U8((byte)Tileset);
        writer.I32(CampaignBackground);

        if (FormatVersion > 24)
        {
            writer.NullString(LoadingScreenModel);
        }
        writer.NullString(LoadingScreenText);
        writer.NullString(LoadingScreenTitle);
        writer.NullString(LoadingScreenSubtitle);

        writer.I32(GameDataSet);
        if (FormatVersion > 24)
        {
            writer.NullString(PrologueScreenModel);
        }
        writer.NullString(PrologueText);
        writer.NullString(PrologueTitle);
        writer.NullString(PrologueSubtitle);

        if (FormatVersion > 24)
        {
            writer.I32(Environment.FogStyle);
            writer.F32(Environment.FogHeightStart);
            writer.F32(Environment.FogHeightEnd);
            writer.F32(Environment.FogDensity);
            byte[] fogColor = Environment.FogColorBgra;
            if (fogColor != null && fogColor.Length >= 4)
            {
                writer.Bytes(fogColor.AsSpan(0, 4).ToArray());
            }
            else
            {
                writer.Skip(4);
            }
            writer.FourCc(Environment.GlobalWeather);
            writer.NullString(Environment.SoundEnvironment);
            writer.U8((byte)Environment.LightEnvTileset);
            byte[] waterColor = Environment.WaterVertexColorBgra;
            if (waterColor != null && waterColor.Length >= 4)
            {
                writer.Bytes(waterColor.AsSpan(0, 4).ToArray());
            }
            else
            {
                writer.Skip(4);
            }
        }

        if (FormatVersion >= 28)
        {
            writer.I32(_extra28);
        }
        if (FormatVersion >= 31)
        {
            writer.I32(_extra31a);
            writer.I32(_extra31b);
        }
        if (FormatVersion >= 32)
        {
            writer.I32(_extra32a);
            writer.I32(_extra32b);
        }
        if (FormatVersion >= 33)
        {
            writer.I32(_extra33);
        }

        if (_hasMinimapTga)
        {
            writer.NullString(MinimapTgaPath);
            writer.I32(MinimapTgaWidth);
            writer.I32(MinimapTgaHeight);
        }

        if (_hasPlayersSection || Players.Count > 0)
        {
            writer.I32(Players.Count);
            foreach (W3iPlayer player in Players)
            {
                writer.I32(player.Id);
                writer.I32(player.Controller);
                writer.I32(player.Race);
                writer.I32(player.Flags);
                writer.NullString(player.Name);
                writer.F32(player.StartX);
                writer.F32(player.StartY);
                writer.I32(player.AllyLow);
                writer.I32(player.AllyHigh);
                if (FormatVersion >= 31)
                {
                    writer.I32(player.EnemyLow);
                    writer.I32(player.EnemyHigh);
                }
            }
        }

        if (_hasForcesSection || Forces.Count > 0)
        {
            writer.I32(Forces.Count);
            foreach (W3iForce force in Forces)
            {
                writer.I32(force.Flags);
                writer.U32(force.PlayerMask);
                writer.NullString(force.Name);
            }
        }

        writer.Bytes(_trailingBytes);
        return writer.ToArray();
    }
}
