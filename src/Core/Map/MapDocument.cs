using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Tools;
using WorldEdit.Edit;

namespace WorldEdit.Core.Map;

public sealed class MapDocument
{
    public enum InfoText
    {
        Name,
        Author,
        Description,
        SuggestedPlayers,
        LoadingText,
        LoadingTitle,
        LoadingSubtitle,
    }

    public sealed class Entry
    {
        public string Name;
        public byte[] Data;
    }

    public string SourcePath { get; private set; }
    public GmapManifest Manifest { get; private set; }
    public List<Entry> Entries { get; } = new();
    public W3eTerrain Terrain { get; private set; }
    public byte[] BakedShadow { get; private set; }
    public W3iInfo Info { get; private set; }
    public W3oUnits Units { get; private set; }
    public W3oDoodads Doodads { get; private set; }
    public W3mPathing Pathing { get; private set; }
    public W3rRegions Regions { get; private set; }
    public Dictionary<string, W3xObjectData> ObjectData { get; } = new(StringComparer.OrdinalIgnoreCase);
    public W3xImports Imports { get; private set; }
    public string MapName { get; private set; }
    public List<string> Warnings { get; } = new();
    public MapEditHistory History { get; } = new();

    private byte[] _objectPathing;
    private bool _objectPathingDirty = true;

    public MapDocument()
    {
        History.Changed += InvalidateObjectPathing;
    }

    public void InvalidateObjectPathing()
    {
        _objectPathingDirty = true;
    }

    public byte[] ObjectPathing()
    {
        if (Pathing == null)
        {
            return null;
        }
        int length = Pathing.Width * Pathing.Height;
        if (!_objectPathingDirty && _objectPathing != null && _objectPathing.Length == length)
        {
            return _objectPathing;
        }
        _objectPathing = PathingFootprint.ForMap(this, Pathing.Width, Pathing.Height);
        _objectPathingDirty = false;
        return _objectPathing;
    }

    public W3mPathing ComposePathing()
    {
        if (Pathing == null)
        {
            return null;
        }
        byte[] bits = ObjectPathing();
        W3mPathing composed = W3mPathing.Create(Pathing.Width, Pathing.Height);
        for (int index = 0; index < composed.Cells.Length; index++)
        {
            byte overlay = bits != null && index < bits.Length ? bits[index] : (byte)0;
            composed.Cells[index] = (byte)(Pathing.Cells[index] | overlay);
        }
        return composed;
    }

    public static MapDocument Load(string path)
    {
        GmapArchive.LoadedPackage package = GmapArchive.Read(path);
        var document = new MapDocument
        {
            SourcePath = Path.GetFullPath(path),
            Manifest = package.Manifest,
        };

        foreach (var item in package.Entries)
        {
            document.Entries.Add(new Entry
            {
                Name = item.Name,
                Data = item.Data,
            });
        }

        GmapCoordinateTransform.ToLegacy(document.Entries, package.Manifest);
        document.Build();
        return document;
    }

    public static MapDocument CreateNew(string mapName, int widthTiles, int heightTiles, char tileset,
        IReadOnlyList<string> groundTextures, IReadOnlyList<string> cliffTextures)
    {
        int tilesX = Math.Clamp(widthTiles, 16, 480);
        int tilesY = Math.Clamp(heightTiles, 16, 480);
        W3eTerrain terrain = W3eTerrain.Create(tilesX + 1, tilesY + 1, tileset, groundTextures);
        terrain.SetOffset(-tilesX * 64f, -tilesY * 64f);
        if (cliffTextures != null)
        {
            foreach (string cliffId in cliffTextures)
            {
                if (!string.IsNullOrWhiteSpace(cliffId) && !terrain.CliffTextures.Contains(cliffId))
                {
                    terrain.CliffTextures.Add(cliffId);
                }
            }
        }
        W3eTerrain.Corner flat = W3eTerrain.FlatCorner(0);
        for (int y = 0; y < terrain.Height; y++)
        {
            for (int x = 0; x < terrain.Width; x++)
            {
                terrain.SetCorner(x, y, flat);
            }
        }

        W3iInfo info = W3iInfo.CreateDefault(tileset, terrain.Width, terrain.Height, terrain.OffsetX, terrain.OffsetY);
        info.SetNameRef(string.IsNullOrWhiteSpace(mapName) ? "未命名地图" : mapName);
        info.SetPlayableArea(6, 6, 4, 8, terrain.Width, terrain.Height, terrain.OffsetX, terrain.OffsetY);

        var document = new MapDocument();
        document.Entries.Add(new Entry { Name = "war3map.w3e", Data = terrain.ToBytes() });
        document.Entries.Add(new Entry { Name = "war3map.w3i", Data = info.ToBytes() });
        document.Entries.Add(new Entry { Name = "war3map.wpm", Data = W3mPathing.ForTerrain(terrain).ToBytes() });
        document.Entries.Add(new Entry { Name = "war3mapUnits.doo", Data = W3oUnits.Create().ToBytes() });
        document.Entries.Add(new Entry { Name = "war3map.doo", Data = W3oDoodads.Create().ToBytes() });
        document.Build();
        return document;
    }

    private void Build()
    {
        byte[] w3i = Find("war3map.w3i");
        byte[] w3e = Find("war3map.w3e");
        byte[] wts = Find("war3map.wts");
        if (w3e == null)
        {
            throw new InvalidDataException("地图缺少 war3map.w3e，无法显示地形");
        }

        Info = w3i != null ? W3iInfo.Parse(w3i) : W3iInfo.CreateMissing();
        if (w3i == null)
        {
            Warnings.Add("地图缺少 war3map.w3i，按默认值处理");
        }
        Terrain = W3eTerrain.Parse(w3e);
        BakedShadow = Find("war3map.shd");
        LoadObjectData();
        LoadImports();

        byte[] unitData = Find("war3mapUnits.doo");
        if (unitData != null)
        {
            try
            {
                Units = W3oUnits.Parse(unitData, IsItemId, Info.GameVersionNumber);
            }
            catch (Exception exception)
            {
                Warnings.Add($"war3mapUnits.doo 解析失败: {exception.Message}");
            }
        }

        byte[] doodadData = Find("war3map.doo");
        if (doodadData != null)
        {
            try
            {
                Doodads = W3oDoodads.Parse(doodadData);
            }
            catch (Exception exception)
            {
                Warnings.Add($"war3map.doo 解析失败: {exception.Message}");
            }
        }

        byte[] pathingData = Find("war3map.wpm");
        if (pathingData != null)
        {
            try
            {
                Pathing = W3mPathing.Parse(pathingData);
            }
            catch (Exception exception)
            {
                Warnings.Add($"war3map.wpm 解析失败: {exception.Message}");
            }
        }
        StripObjectPathing();

        byte[] regionData = Find("war3map.w3r");
        if (regionData != null)
        {
            try
            {
                Regions = W3rRegions.Parse(regionData);
            }
            catch (Exception exception)
            {
                Warnings.Add($"war3map.w3r 解析失败: {exception.Message}");
            }
        }

        string resolved = wts != null ? Info.ResolveName(WtsDocument.Parse(wts)) : Info.NameRef;
        if (string.IsNullOrWhiteSpace(resolved) || resolved.StartsWith("TRIGSTR_", StringComparison.OrdinalIgnoreCase))
        {
            resolved = Manifest?.Name;
        }
        MapName = resolved ?? Path.GetFileNameWithoutExtension(SourcePath);
    }

    private void LoadObjectData()
    {
        foreach (string fileName in W3xObjectData.AllFiles)
        {
            byte[] data = Find(fileName);
            if (data == null)
            {
                continue;
            }
            try
            {
                ObjectData[fileName] = W3xObjectData.Parse(data, fileName);
            }
            catch (Exception exception)
            {
                Warnings.Add($"{fileName} 解析失败: {exception.Message}");
            }
        }
    }

    private void LoadImports()
    {
        byte[] data = Find(W3xImports.FileName);
        if (data == null)
        {
            return;
        }
        try
        {
            Imports = W3xImports.Parse(data);
        }
        catch (Exception exception)
        {
            Warnings.Add($"{W3xImports.FileName} 解析失败: {exception.Message}");
        }
    }

    private bool IsItemId(string id)
    {
        var items = WorldEdit.Assets.Generated.War3Tables.ItemData();
        var units = WorldEdit.Assets.Generated.War3Tables.UnitData();
        if (items.FindRow("itemID", id) >= 0 && units.FindRow("unitID", id) < 0)
        {
            return true;
        }

        string baseId = ResolveObjectBaseId(id);
        return !string.Equals(baseId, id, StringComparison.Ordinal)
            && items.FindRow("itemID", baseId) >= 0
            && units.FindRow("unitID", baseId) < 0;
    }

    private string ResolveObjectBaseId(string id)
    {
        if (ObjectData.TryGetValue(W3xObjectData.ItemFile, out W3xObjectData itemData))
        {
            string baseId = itemData.ResolveBaseId(id);
            if (!string.Equals(baseId, id, StringComparison.Ordinal))
            {
                return baseId;
            }
        }
        if (ObjectData.TryGetValue(W3xObjectData.UnitFile, out W3xObjectData unitData))
        {
            return unitData.ResolveBaseId(id);
        }
        return id;
    }

    public void EnsureRegions()
    {
        Regions ??= new W3rRegions();
    }

    public void Release()
    {
        Entries.Clear();
        Manifest = null;
        Terrain = null;
        BakedShadow = null;
        Info = null;
        Units = null;
        Doodads = null;
        Pathing = null;
        Imports = null;
        ObjectData.Clear();
        Warnings.Clear();
        History.Clear();
        MapName = null;
        SourcePath = null;
        Regions = null;
        _objectPathing = null;
        _objectPathingDirty = true;
    }

    public byte[] Find(string name)
    {
        foreach (var entry in Entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Data;
            }
        }
        return null;
    }

    public void Replace(string name, byte[] data)
    {
        foreach (var entry in Entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                entry.Data = data;
                return;
            }
        }
        Entries.Add(new Entry
        {
            Name = name,
            Data = data,
        });
    }

    public void SetPathing(W3mPathing pathing)
    {
        Pathing = pathing;
        _objectPathingDirty = true;
    }

    private void StripObjectPathing()
    {
        if (Pathing == null)
        {
            return;
        }
        byte[] bits = ObjectPathing();
        if (bits == null)
        {
            return;
        }
        for (int index = 0; index < Pathing.Cells.Length && index < bits.Length; index++)
        {
            Pathing.Cells[index] &= (byte)~bits[index];
        }
    }

    public W3oDoodads EnsureDoodads()
    {
        Doodads ??= W3oDoodads.Create();
        return Doodads;
    }

    public void SetMapName(string name)
    {
        SetInfoText(InfoText.Name, name);
    }

    public void EnsureInfo()
    {
        if (Info != null && !Info.Missing)
        {
            return;
        }
        Info = W3iInfo.CreateDefault(Terrain?.Tileset ?? 'L',
            Terrain?.Width ?? 0, Terrain?.Height ?? 0,
            Terrain?.OffsetX ?? 0f, Terrain?.OffsetY ?? 0f);
    }

    public string InfoTextValue(InfoText slot, WtsDocument strings)
    {
        string reference = InfoReference(slot);
        return W3iInfo.Resolve(reference, strings);
    }

    public void SetInfoText(InfoText slot, string text)
    {
        EnsureInfo();
        string value = text ?? "";
        string reference = InfoReference(slot);
        int stringId = W3iInfo.ExtractStringId(reference);
        bool updatedWts = false;
        if (stringId >= 0)
        {
            foreach (Entry entry in Entries)
            {
                if (entry.Name == null || !entry.Name.EndsWith("war3map.wts", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                WtsDocument strings = WtsDocument.Parse(entry.Data);
                if (strings.Get(stringId) == null)
                {
                    continue;
                }
                strings.Set(stringId, value);
                entry.Data = strings.ToBytes();
                updatedWts = true;
            }
        }

        if (!updatedWts)
        {
            ApplyInfoReference(slot, value);
        }

        if (slot == InfoText.Name)
        {
            if (Manifest != null)
            {
                Manifest.Name = value;
            }
            MapName = value;
        }
    }

    private string InfoReference(InfoText slot)
    {
        return slot switch
        {
            InfoText.Name => Info.NameRef,
            InfoText.Author => Info.AuthorRef,
            InfoText.Description => Info.DescriptionRef,
            InfoText.SuggestedPlayers => Info.PlayersRef,
            InfoText.LoadingText => Info.LoadingScreenText,
            InfoText.LoadingTitle => Info.LoadingScreenTitle,
            InfoText.LoadingSubtitle => Info.LoadingScreenSubtitle,
            _ => "",
        };
    }

    private void ApplyInfoReference(InfoText slot, string value)
    {
        switch (slot)
        {
            case InfoText.Name:
                Info.SetNameRef(value);
                break;
            case InfoText.Author:
                Info.SetAuthorRef(value);
                break;
            case InfoText.Description:
                Info.SetDescriptionRef(value);
                break;
            case InfoText.SuggestedPlayers:
                Info.SetPlayersRef(value);
                break;
            case InfoText.LoadingText:
                Info.SetLoadingScreenTexts(value, Info.LoadingScreenTitle, Info.LoadingScreenSubtitle);
                break;
            case InfoText.LoadingTitle:
                Info.SetLoadingScreenTexts(Info.LoadingScreenText, value, Info.LoadingScreenSubtitle);
                break;
            case InfoText.LoadingSubtitle:
                Info.SetLoadingScreenTexts(Info.LoadingScreenText, Info.LoadingScreenTitle, value);
                break;
        }
    }

    public void SetInfoFlag(int mask, bool on)
    {
        EnsureInfo();
        Info.SetFlag(mask, on);
    }

    public void SetInfoEnvironment(W3iEnvironment environment)
    {
        EnsureInfo();
        Info.SetEnvironment(environment);
    }

    public void SetCampaignBackground(int value)
    {
        EnsureInfo();
        Info.SetCampaignBackground(value);
    }

    public void SetGameDataSet(int value)
    {
        EnsureInfo();
        Info.SetGameDataSet(value);
    }

    public void SetLoadingScreenModel(string model)
    {
        EnsureInfo();
        Info.SetLoadingScreen(model, Info.LoadingScreenText, Info.LoadingScreenTitle, Info.LoadingScreenSubtitle);
    }

    public void SetPlayableArea(int unplayableLeft, int unplayableRight, int unplayableBottom, int unplayableTop)
    {
        if (Terrain == null)
        {
            return;
        }
        EnsureInfo();
        Info.SetPlayableArea(unplayableLeft, unplayableRight, unplayableBottom, unplayableTop,
            Terrain.Width, Terrain.Height, Terrain.OffsetX, Terrain.OffsetY);
    }

    public void SetPlayers(System.Collections.Generic.IEnumerable<W3iPlayer> players)
    {
        EnsureInfo();
        Info.ReplacePlayers(players);
    }

    public void SetForces(System.Collections.Generic.IEnumerable<W3iForce> forces)
    {
        EnsureInfo();
        Info.ReplaceForces(forces);
    }

    public void Save(string path)
    {
        SyncEntriesFromMemory();
        EmbedUiFdf();
        MapPathNormalizer.Configure(ResolveExtractRoot());
        NormalizeEmbeddedPaths();

        string target = Path.GetFullPath(path);
        var manifest = Manifest ?? new GmapManifest();
        manifest.Format = 2;
        manifest.Generator = "WorldEditor";
        manifest.Name = string.IsNullOrWhiteSpace(MapName) ? Path.GetFileNameWithoutExtension(target) : MapName;
        manifest.Source = Path.GetFileName(target);
        if (Terrain != null)
        {
            manifest.Tileset = Terrain.Tileset.ToString();
            manifest.Width = Terrain.Width;
            manifest.Height = Terrain.Height;
        }

        var entries = new List<(string Name, byte[] Data)>(Entries.Count);
        foreach (var entry in Entries)
        {
            if (!string.IsNullOrEmpty(entry.Name) && entry.Data != null)
            {
                entries.Add((entry.Name, entry.Data));
            }
        }

        List<(string Name, byte[] Data)> payload = GmapCoordinateTransform.ToGodot(entries,
            out float godotOffsetX, out float godotOffsetY);
        manifest.OffsetX = godotOffsetX;
        manifest.OffsetY = godotOffsetY;
        manifest.CoordinateSpace = GmapCoordinateTransform.GodotCoordinateSpace;
        Manifest = manifest;

        GmapArchive.Write(target, manifest, payload);
        SourcePath = target;
    }

    private static string ResolveExtractRoot()
    {
        string workspace = WorldEdit.Assets.ExternalAssets.WorkspaceDir;
        if (!string.IsNullOrEmpty(workspace))
        {
            string workspaceRoot = Path.Combine(workspace, "Editor", "extract");
            if (Directory.Exists(workspaceRoot))
            {
                return workspaceRoot;
            }
        }
        string projectRoot = Godot.ProjectSettings.GlobalizePath("res://extract");
        return !string.IsNullOrEmpty(projectRoot) && Directory.Exists(projectRoot)
            ? projectRoot.TrimEnd('/')
            : null;
    }

    private void NormalizeEmbeddedPaths()
    {
        if (Info != null && !Info.Missing && !string.IsNullOrWhiteSpace(Info.LoadingScreenModel))
        {
            string model = MapPathNormalizer.NormalizePath(Info.LoadingScreenModel);
            if (!string.Equals(model, Info.LoadingScreenModel, StringComparison.Ordinal))
            {
                Info.SetLoadingScreen(model, Info.LoadingScreenText, Info.LoadingScreenTitle, Info.LoadingScreenSubtitle);
                Replace("war3map.w3i", Info.ToBytes());
            }
        }

        byte[] skin = Find("war3mapSkin.txt");
        if (skin != null)
        {
            byte[] normalizedSkin = MapPathNormalizer.NormalizeTextBytes(skin);
            if (!ReferenceEquals(normalizedSkin, skin))
            {
                Replace("war3mapSkin.txt", normalizedSkin);
            }
        }

        byte[] script = Find("war3map.j");
        if (script != null)
        {
            byte[] normalizedScript = MapPathNormalizer.NormalizeJassBytes(script);
            if (!ReferenceEquals(normalizedScript, script))
            {
                Replace("war3map.j", normalizedScript);
            }
        }

        foreach (var pair in ObjectData)
        {
            bool changed = false;
            foreach (W3xObjectDefinition definition in pair.Value.OriginalObjects)
            {
                changed |= NormalizeObjectDefinition(definition);
            }
            foreach (W3xObjectDefinition definition in pair.Value.CustomObjects)
            {
                changed |= NormalizeObjectDefinition(definition);
            }
            if (changed)
            {
                Replace(pair.Key, pair.Value.ToBytes());
            }
        }
    }

    private static bool NormalizeObjectDefinition(W3xObjectDefinition definition)
    {
        bool changed = false;
        foreach (W3xObjectModification modification in definition.Modifications)
        {
            if (modification.Type != 3)
            {
                continue;
            }
            string value = modification.TextValue;
            string normalized = MapPathNormalizer.NormalizeText(value);
            if (string.Equals(value, normalized, StringComparison.Ordinal))
            {
                continue;
            }
            modification.ValueBytes = Encoding.UTF8.GetBytes(normalized);
            changed = true;
        }
        return changed;
    }

    private void EmbedUiFdf()
    {
        Entries.RemoveAll(entry => entry != null && entry.Name != null
            && entry.Name.StartsWith(GmapUiFdf.EntryPrefix, StringComparison.OrdinalIgnoreCase));
        foreach ((string name, byte[] data) in GmapUiFdf.LoadAll())
        {
            Entries.Add(new Entry { Name = GmapUiFdf.EntryPrefix + name, Data = data });
        }
    }

    private void SyncEntriesFromMemory()
    {
        if (Info != null && !Info.Missing)
        {
            Replace("war3map.w3i", Info.ToBytes());
        }
        if (Terrain != null)
        {
            Replace("war3map.w3e", Terrain.ToBytes());
        }
        if (BakedShadow != null)
        {
            Replace("war3map.shd", BakedShadow);
        }
        if (Units != null)
        {
            Replace("war3mapUnits.doo", Units.ToBytes());
        }
        if (Doodads != null)
        {
            Replace("war3map.doo", Doodads.ToBytes());
        }
        if (Pathing != null)
        {
            Replace("war3map.wpm", Pathing.ToBytes(ObjectPathing()));
        }
        if (Regions != null && (Regions.Loaded || Regions.Regions.Count > 0))
        {
            Replace("war3map.w3r", Regions.ToBytes());
        }
        if (Imports != null)
        {
            Replace(W3xImports.FileName, Imports.ToBytes());
        }
        foreach (var pair in ObjectData)
        {
            Replace(pair.Key, pair.Value.ToBytes());
        }
        Replace(GmapTables.EntryPath, GmapTables.Build());
    }
}
