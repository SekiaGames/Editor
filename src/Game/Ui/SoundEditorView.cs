using Godot;
using System;
using System.Collections.Generic;
using System.Text;
using OpenWC3.Tables;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;

namespace WorldEdit;

public static class SoundEditorView
{
    private static readonly string[] SoundInfoTables =
    {
        "UISoundInfoAbilitySounds",
        "UISoundInfoAmbienceSounds",
        "UISoundInfoAnimSounds",
        "UISoundInfoDialogSounds",
        "UISoundInfoUISounds",
        "UISoundInfoUnitAckSounds",
        "UISoundInfoUnitCombatSounds",
    };

    private static Dictionary<string, string> _variableNames;

    private sealed record SoundEntry(string ResPath, string RelativePath, string FileName, int Milliseconds);

    public static Control Build()
    {
        var root = new VBoxContainer { CustomMinimumSize = new Vector2(880, 600) };
        var player = new AudioStreamPlayer();
        root.AddChild(player);

        var sounds = new List<SoundEntry>();
        var music = new List<SoundEntry>();
        LoadEntries(sounds, music);
        var byPath = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (SoundEntry entry in sounds)
        {
            byPath[entry.ResPath] = entry;
        }
        foreach (SoundEntry entry in music)
        {
            byPath[entry.ResPath] = entry;
        }

        var toolbar = W.Row(6);
        var play = W.B("播放");
        var stop = W.B("停止");
        var status = W.Dim("双击文件名播放");
        toolbar.AddChild(play);
        toolbar.AddChild(stop);
        toolbar.AddChild(W.Spacer());
        toolbar.AddChild(status);
        root.AddChild(toolbar);

        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 6);
        var tree = W.MakeTree(1);
        tree.CustomMinimumSize = new Vector2(380, 0);
        W.StyleTree(tree);
        var list = W.MakeTree(3, "文件名", "变量名", "长度");
        list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        W.StyleTree(list);
        split.AddChild(tree);
        split.AddChild(list);
        root.AddChild(split);

        Dictionary<string, string> variables = VariableNames();
        var folderFiles = new Dictionary<string, List<SoundEntry>>(StringComparer.OrdinalIgnoreCase);
        TreeItem hiddenRoot = tree.CreateItem();
        BuildRoot(tree, hiddenRoot, "声音", sounds, folderFiles);
        BuildRoot(tree, hiddenRoot, "音乐", music, folderFiles);
        SoundEntry current = null;

        void PlayEntry(SoundEntry entry)
        {
            current = entry;
            AudioStream stream = LoadStream(entry);
            if (stream == null)
            {
                status.Text = $"无法读取：{entry.FileName}";
                return;
            }
            player.Stream = stream;
            player.Play();
            status.Text = $"正在播放：{entry.FileName}";
        }

        void ShowFiles(string dir, string selectPath)
        {
            list.Clear();
            TreeItem listRoot = list.CreateItem();
            TreeItem selectRow = null;
            if (!folderFiles.TryGetValue(dir, out List<SoundEntry> files))
            {
                return;
            }
            foreach (SoundEntry entry in files)
            {
                TreeItem row = list.CreateItem(listRoot);
                row.SetText(0, entry.FileName);
                row.SetText(1, variables.TryGetValue(Key(entry.RelativePath), out string variable) ? variable : "");
                row.SetText(2, LengthLabel(entry));
                row.SetMetadata(0, "file:" + entry.ResPath);
                if (entry.ResPath == selectPath)
                {
                    selectRow = row;
                }
            }
            if (selectRow != null)
            {
                selectRow.Select(0);
            }
        }

        tree.ItemSelected += () =>
        {
            TreeItem item = tree.GetSelected();
            if (item == null)
            {
                return;
            }
            string meta = item.GetMetadata(0).AsString();
            if (meta.StartsWith("dir:", StringComparison.Ordinal))
            {
                current = null;
                ShowFiles(meta[4..], null);
            }
            else if (meta.StartsWith("file:", StringComparison.Ordinal))
            {
                current = byPath.TryGetValue(meta[5..], out SoundEntry entry) ? entry : null;
                if (current != null)
                {
                    ShowFiles(DirectoryOf(current.RelativePath), current.ResPath);
                }
            }
        };
        tree.ItemActivated += () =>
        {
            if (current != null)
            {
                PlayEntry(current);
            }
        };
        list.ItemSelected += () =>
        {
            TreeItem row = list.GetSelected();
            string meta = row?.GetMetadata(0).AsString() ?? "";
            if (meta.StartsWith("file:", StringComparison.Ordinal) && byPath.TryGetValue(meta[5..], out SoundEntry entry))
            {
                current = entry;
            }
        };
        list.ItemActivated += () =>
        {
            if (current != null)
            {
                PlayEntry(current);
            }
        };
        play.Pressed += () =>
        {
            if (current != null)
            {
                PlayEntry(current);
            }
        };
        stop.Pressed += () =>
        {
            player.Stop();
            status.Text = "已停止";
        };
        root.TreeExiting += () => player.Stop();
        return root;
    }

    private static void BuildRoot(Tree tree, TreeItem rootParent, string title, List<SoundEntry> entries, Dictionary<string, List<SoundEntry>> folderFiles)
    {
        Texture2D folder = W.Icon("open32x32");
        TreeItem rootItem = tree.CreateItem(rootParent);
        rootItem.SetText(0, $"{title} ({entries.Count})");
        SetFolderIcon(rootItem, folder);
        TreeItem internalItem = tree.CreateItem(rootItem);
        internalItem.SetText(0, $"内部的 ({entries.Count})");
        internalItem.SetMetadata(0, "dir:");
        SetFolderIcon(internalItem, folder);
        TreeItem importedItem = tree.CreateItem(rootItem);
        importedItem.SetText(0, "输入 (0)");
        importedItem.SetMetadata(0, "dir:");
        SetFolderIcon(importedItem, folder);

        var dirItems = new Dictionary<string, TreeItem>(StringComparer.OrdinalIgnoreCase) { [""] = internalItem };
        entries.Sort((left, right) => string.Compare(left.RelativePath, right.RelativePath, StringComparison.OrdinalIgnoreCase));
        foreach (SoundEntry entry in entries)
        {
            string dir = DirectoryOf(entry.RelativePath);
            TreeItem parent = EnsureDir(tree, dirItems, dir, folder);
            TreeItem item = tree.CreateItem(parent);
            item.SetText(0, entry.FileName);
            item.SetMetadata(0, "file:" + entry.ResPath);
            if (!folderFiles.TryGetValue(dir, out List<SoundEntry> files))
            {
                folderFiles[dir] = files = new List<SoundEntry>();
            }
            files.Add(entry);
        }
    }

    private static TreeItem EnsureDir(Tree tree, Dictionary<string, TreeItem> dirItems, string dir, Texture2D folder)
    {
        if (dirItems.TryGetValue(dir, out TreeItem existing))
        {
            return existing;
        }
        string parentDir = DirectoryOf(dir);
        TreeItem parent = EnsureDir(tree, dirItems, parentDir, folder);
        TreeItem node = tree.CreateItem(parent);
        node.SetText(0, dir[(dir.LastIndexOf('/') + 1)..]);
        node.SetMetadata(0, "dir:" + dir);
        SetFolderIcon(node, folder);
        dirItems[dir] = node;
        return node;
    }

    private static void SetFolderIcon(TreeItem item, Texture2D folder)
    {
        if (folder != null)
        {
            item.SetIcon(0, folder);
        }
    }

    private static string DirectoryOf(string path)
    {
        int index = path.LastIndexOf('/');
        return index < 0 ? "" : path[..index];
    }

    private static void LoadEntries(List<SoundEntry> sounds, List<SoundEntry> music)
    {
        if (!TableRegistry.TryGet("UISoundInfoSoundFiles", out BinaryTable table))
        {
            GD.PushError("[SOUND] 二进制表里找不到 UISoundInfoSoundFiles");
            return;
        }
        for (int row = 0; row < table.RowCount; row++)
        {
            string relative = (table.GetCell(row, "Path") ?? "").Replace('\\', '/');
            if (relative.Length == 0)
            {
                continue;
            }
            var entry = new SoundEntry(
                "res://extract/" + relative,
                relative,
                table.GetCell(row, "File") ?? "",
                table.GetInt(row, "Milliseconds"));
            if (table.GetCell(row, "Music") == "1")
            {
                music.Add(entry);
            }
            else
            {
                sounds.Add(entry);
            }
        }
    }

    private static Dictionary<string, string> VariableNames()
    {
        if (_variableNames != null)
        {
            return _variableNames;
        }
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in SoundInfoTables)
        {
            SlkTable table = War3Tables.Get(name);
            if (table == null || !table.HasColumn("SoundName") || !table.HasColumn("FileNames") || !table.HasColumn("DirectoryBase"))
            {
                continue;
            }
            foreach (int row in table.DataRows)
            {
                string soundName = (table.Get(row, "SoundName") ?? "").Trim();
                string files = (table.Get(row, "FileNames") ?? "").Trim();
                string baseDir = (table.Get(row, "DirectoryBase") ?? "").Trim().Replace('\\', '/');
                if (soundName.Length == 0 || files.Length == 0)
                {
                    continue;
                }
                foreach (string file in files.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    map.TryAdd(Key(baseDir + "/" + file), soundName);
                }
            }
        }
        _variableNames = map;
        return map;
    }

    private static string Key(string relative)
        => relative.Replace('\\', '/').Trim('/').ToLowerInvariant();

    private static string LengthLabel(SoundEntry entry)
        => entry.Milliseconds <= 0 ? "-" : FormatDuration(entry.Milliseconds / 1000.0);

    private static string FormatDuration(double seconds)
        => seconds >= 60 ? $"{(int)(seconds / 60)}:{seconds % 60:00}" : seconds.ToString("0.0");

    private static AudioStream LoadStream(SoundEntry entry)
    {
        AudioStream stream = GD.Load<AudioStream>(entry.ResPath);
        if (stream != null)
        {
            return stream;
        }
        byte[] data = Godot.FileAccess.GetFileAsBytes(entry.ResPath);
        if (data == null || data.Length == 0)
        {
            return null;
        }
        if (entry.FileName.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            return new AudioStreamMP3 { Data = data };
        }
        return CreateWav(data);
    }

    private static AudioStreamWav CreateWav(byte[] data)
    {
        if (data.Length < 44 || Encoding.ASCII.GetString(data, 0, 4) != "RIFF")
        {
            return null;
        }
        int offset = 12;
        int rate = 0;
        int channels = 0;
        int bits = 0;
        byte[] pcm = null;
        while (offset + 8 <= data.Length)
        {
            string id = Encoding.ASCII.GetString(data, offset, 4);
            uint size = BitConverter.ToUInt32(data, offset + 4);
            int body = offset + 8;
            if (id == "fmt " && body + 16 <= data.Length)
            {
                channels = BitConverter.ToUInt16(data, body + 2);
                rate = BitConverter.ToInt32(data, body + 4);
                bits = BitConverter.ToUInt16(data, body + 14);
            }
            else if (id == "data")
            {
                int length = (int)Math.Min(size, (uint)Math.Max(0, data.Length - body));
                pcm = new byte[length];
                Array.Copy(data, body, pcm, 0, length);
                break;
            }
            offset = body + (int)size + ((size & 1) != 0 ? 1 : 0);
        }
        if (pcm == null || rate <= 0)
        {
            return null;
        }
        return new AudioStreamWav
        {
            Format = bits <= 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Stereo = channels >= 2,
            Data = pcm,
        };
    }
}