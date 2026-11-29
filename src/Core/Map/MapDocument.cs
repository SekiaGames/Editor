using System;
using System.Collections.Generic;
using System.IO;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Edit;

namespace WorldEdit.Core.Map;

public sealed class MapDocument
{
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
        int stringId = W3iInfo.ExtractStringId(Info.NameRef);
        bool updatedWts = false;
        if (stringId >= 0)
        {
            foreach (var entry in Entries)
            {
                if (entry.Name == null || !entry.Name.EndsWith("war3map.wts", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var strings = WtsDocument.Parse(entry.Data);
                if (strings.Get(stringId) == null)
                {
                    continue;
                }
                strings.Set(stringId, name);
                entry.Data = strings.ToBytes();
                updatedWts = true;
            }
        }

        if (!updatedWts && Info != null && !Info.Missing)
        {
            Info.SetNameRef(name);
            Replace("war3map.w3i", Info.ToBytes());
        }
        else if (!updatedWts)
        {
            throw new InvalidOperationException("没有可修改的地图名称字段");
        }

        if (Manifest != null)
        {
            Manifest.Name = name;
        }
        MapName = name;
    }

    public void Save(string path)
    {
        SyncEntriesFromMemory();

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
            manifest.OffsetX = Terrain.OffsetX;
            manifest.OffsetY = Terrain.OffsetY;
        }
        Manifest = manifest;

        var payload = new List<(string Name, byte[] Data)>(Entries.Count);
        foreach (var entry in Entries)
        {
            if (!string.IsNullOrEmpty(entry.Name) && entry.Data != null)
            {
                payload.Add((entry.Name, entry.Data));
            }
        }

        GmapArchive.Write(target, manifest, payload);
        SourcePath = target;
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
        if (Imports != null)
        {
            Replace(W3xImports.FileName, Imports.ToBytes());
        }
        foreach (var pair in ObjectData)
        {
            Replace(pair.Key, pair.Value.ToBytes());
        }
    }
}
