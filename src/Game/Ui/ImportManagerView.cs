using Godot;
using System;
using System.Collections.Generic;
using System.Text;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.ObjectEditor;

namespace WorldEdit;

public static class ImportManagerView
{
    private static readonly Dictionary<string, ObjectCategory> ObjectFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["war3map.w3u"] = ObjectCategory.Unit,
        ["war3map.w3t"] = ObjectCategory.Item,
        ["war3map.w3a"] = ObjectCategory.Ability,
        ["war3map.w3h"] = ObjectCategory.Buff,
        ["war3map.w3d"] = ObjectCategory.Doodad,
        ["war3map.w3b"] = ObjectCategory.Destructable,
        ["war3map.w3q"] = ObjectCategory.Upgrade,
    };

    private static readonly HashSet<string> StandardFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "war3map.w3e", "war3map.w3i", "war3map.w3r", "war3map.wpm", "war3map.shd",
        "war3map.doo", "war3mapunits.doo", "war3map.w3u", "war3map.w3a", "war3map.w3h",
        "war3map.w3t", "war3map.w3d", "war3map.w3b", "war3map.w3q", "war3map.wts",
        "war3map.wct", "war3map.wtg", "war3map.w3c", "war3map.w3s", "war3map.imp",
        "war3map.j", "war3map.lua", "war3map.mmp", "war3mapmap.blp", "war3mapmap.png",
        "war3mappreview.tga", "war3mappreview.png",
        "war3mapextra.txt", "war3mapskin.txt", "war3mapmisc.txt",
        "war3mapskin.w3u", "war3mapskin.w3a", "war3mapskin.w3h", "war3mapskin.w3t",
        "war3mapskin.w3d", "war3mapskin.w3b", "war3mapskin.w3q",
    };

    private static readonly Color UnusedColor = new(0.55f, 0.55f, 0.55f);

    private sealed record ImportRow(string DisplayPath, string Normalized, long Size, string Source, bool Declared);

    private sealed record UserRef(string Label, ObjectCategory? Category, string ObjectId);

    public static Control Build(MapDocument document, ObjectEditorController objects, Action<ObjectCategory, string> openObject)
    {
        var root = new VBoxContainer { CustomMinimumSize = new Vector2(860, 560) };
        if (document == null)
        {
            root.AddChild(W.Dim("先打开一张地图才能管理导入资源"));
            return root;
        }

        List<ImportRow> rows = new();
        int standardCount = 0;
        Dictionary<string, List<UserRef>> usage = new(StringComparer.OrdinalIgnoreCase);
        CollectRows(document);
        CollectUsage(document, objects, rows);

        var toolbar = W.Row(6);
        var search = W.Edit("搜索文件...");
        search.CustomMinimumSize = new Vector2(180, 0);
        var refresh = W.B("刷新");
        var showUsed = W.Check("显示已使用", true);
        var showUnused = W.Check("显示未使用", true);
        var selectUnused = W.Check("全选未使用");
        var delete = W.B("删除选中", "exit32x32", "从地图中移除选中的导入文件");
        delete.Disabled = true;
        toolbar.AddChild(search);
        toolbar.AddChild(refresh);
        toolbar.AddChild(showUsed);
        toolbar.AddChild(showUnused);
        toolbar.AddChild(W.Spacer());
        toolbar.AddChild(selectUnused);
        toolbar.AddChild(delete);
        root.AddChild(toolbar);
        root.AddChild(W.Dim("列表只包含导入/附加文件；摆放的单位、装饰物保存在 war3mapUnits.doo / war3map.doo，不属于导入资源。"));
        root.AddChild(W.Dim("引用统计为近似结果：扫描物编文本字段、地图脚本与加载画面，不解析模型内部引用的贴图。删除前请确认。"));

        var status = W.Dim("");
        root.AddChild(status);
        var tree = W.MakeTree(5, "选", "文件", "大小", "引用数", "来源");
        tree.SetColumnCustomMinimumWidth(1, 320);
        W.StyleTree(tree);
        root.AddChild(tree);

        var checkedRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void UpdateStatus()
        {
            int unused = 0;
            long savings = 0;
            foreach (ImportRow row in rows)
            {
                if (usage.TryGetValue(row.Normalized, out List<UserRef> users) && users.Count > 0)
                {
                    continue;
                }
                unused++;
                savings += row.Size;
            }
            status.Text = rows.Count == 0
                ? $"未使用 0 · 导入文件 0 · 地图标准文件 {standardCount} · 没有可管理的导入资源"
                : $"未使用 {unused} · 导入文件 {rows.Count} · 地图标准文件 {standardCount} · 可节省 {FormatSize(savings)}";
            delete.Disabled = checkedRows.Count == 0;
            delete.Text = checkedRows.Count == 0 ? "删除选中" : $"删除选中 ({checkedRows.Count})";
        }

        void BuildTree()
        {
            tree.Clear();
            checkedRows.Clear();
            TreeItem hidden = tree.CreateItem();
            string query = search.Text.Trim();
            foreach (ImportRow row in rows)
            {
                bool used = usage.TryGetValue(row.Normalized, out List<UserRef> users) && users.Count > 0;
                if ((used && !showUsed.ButtonPressed) || (!used && !showUnused.ButtonPressed))
                {
                    continue;
                }
                if (query.Length > 0
                    && row.DisplayPath.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && row.Normalized.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                TreeItem item = tree.CreateItem(hidden);
                item.SetCellMode(0, TreeItem.TreeCellMode.Check);
                item.SetText(1, row.DisplayPath);
                item.SetText(2, FormatSize(row.Size));
                item.SetText(3, used ? users.Count.ToString() : "0");
                item.SetText(4, row.Source);
                item.SetTooltipText(1, row.DisplayPath);
                if (!used)
                {
                    for (int column = 1; column < 5; column++)
                    {
                        item.SetCustomColor(column, UnusedColor);
                    }
                }
                else
                {
                    foreach (UserRef user in users)
                    {
                        TreeItem child = tree.CreateItem(item);
                        child.SetText(1, user.Label);
                        if (user.Category.HasValue)
                        {
                            Texture2D icon = Palettes.UnitIcon(objects, user.ObjectId, user.Category.Value);
                            if (icon != null)
                            {
                                child.SetIcon(1, icon);
                            }
                            child.SetMetadata(0, $"obj|{(int)user.Category.Value}|{user.ObjectId}");
                        }
                    }
                }
            }
            UpdateStatus();
        }

        tree.ItemActivated += () =>
        {
            TreeItem item = tree.GetSelected();
            string meta = item?.GetMetadata(0).AsString() ?? "";
            if (!meta.StartsWith("obj|", StringComparison.Ordinal))
            {
                return;
            }
            string[] parts = meta.Split('|');
            if (parts.Length == 3 && openObject != null && int.TryParse(parts[1], out int category))
            {
                openObject((ObjectCategory)category, parts[2]);
            }
        };
        tree.ItemEdited += () => RebuildChecked();
        tree.ItemSelected += () => tree.GetSelected()?.GetMetadata(0).AsString();

        void RebuildChecked()
        {
            checkedRows.Clear();
            foreach (TreeItem item in HiddenChildren(tree))
            {
                if (item.IsChecked(0))
                {
                    checkedRows.Add(item.GetText(1));
                }
            }
            UpdateStatus();
        }

        selectUnused.Toggled += on =>
        {
            foreach (TreeItem item in HiddenChildren(tree))
            {
                bool unused = !usage.TryGetValue(Normalize(item.GetTooltipText(1)), out List<UserRef> users) || users.Count == 0;
                if (on && unused)
                {
                    item.SetChecked(0, true);
                }
                else if (!on)
                {
                    item.SetChecked(0, false);
                }
            }
            RebuildChecked();
        };
        search.TextChanged += _ => BuildTree();
        showUsed.Toggled += _ => BuildTree();
        showUnused.Toggled += _ => BuildTree();
        refresh.Pressed += () =>
        {
            rows = new List<ImportRow>();
            CollectRows(document);
            usage = new Dictionary<string, List<UserRef>>(StringComparer.OrdinalIgnoreCase);
            CollectUsage(document, objects, rows);
            BuildTree();
        };
        delete.Pressed += () =>
        {
            string[] targets = new string[checkedRows.Count];
            checkedRows.CopyTo(targets);
            var dialog = new ConfirmationDialog
            {
                Title = "删除导入文件",
                DialogText = $"从地图中删除 {targets.Length} 个文件？\n引用统计可能不准确，请确认。",
                OkButtonText = "删除",
            };
            dialog.Confirmed += () =>
            {
                DeleteEntries(document, targets);
                dialog.QueueFree();
                rows = new List<ImportRow>();
                CollectRows(document);
                usage = new Dictionary<string, List<UserRef>>(StringComparer.OrdinalIgnoreCase);
                CollectUsage(document, objects, rows);
                BuildTree();
            };
            dialog.Canceled += () => dialog.QueueFree();
            root.GetTree().Root.AddChild(dialog);
            dialog.PopupCentered(new Vector2I(380, 180));
        };

        BuildTree();
        return root;

        void CollectRows(MapDocument doc)
        {
            standardCount = 0;
            var declared = new Dictionary<string, W3xImport>(StringComparer.OrdinalIgnoreCase);
            if (doc.Imports != null)
            {
                foreach (W3xImport import in doc.Imports.Entries)
                {
                    declared[Normalize(import.FullPath)] = import;
                }
            }
            var entryByName = new Dictionary<string, MapDocument.Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (MapDocument.Entry entry in doc.Entries)
            {
                if (!string.IsNullOrEmpty(entry.Name))
                {
                    entryByName[Normalize(entry.Name)] = entry;
                }
            }
            foreach ((string normalized, W3xImport import) in declared)
            {
                entryByName.TryGetValue(normalized, out MapDocument.Entry entry);
                long size = entry?.Data?.Length ?? 0;
                rows.Add(new ImportRow(import.FullPath.Replace('\\', '/'), normalized, size,
                    entry == null ? "声明缺失" : $"导入({import.Flags})", true));
            }
            foreach (MapDocument.Entry entry in doc.Entries)
            {
                string normalized = Normalize(entry.Name);
                if (string.IsNullOrEmpty(normalized) || entry.Data == null)
                {
                    continue;
                }
                if (IsStandard(normalized))
                {
                    standardCount++;
                }
                if (IsStandard(normalized) || declared.ContainsKey(normalized))
                {
                    continue;
                }
                rows.Add(new ImportRow(entry.Name.Replace('\\', '/'), normalized, entry.Data.Length, "未声明", false));
            }
            rows.Sort((left, right) => string.Compare(left.DisplayPath, right.DisplayPath, StringComparison.OrdinalIgnoreCase));
        }

        void CollectUsage(MapDocument doc, ObjectEditorController objects, List<ImportRow> list)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ImportRow row in list)
            {
                paths.Add(row.Normalized);
            }

            void Add(string value, UserRef user)
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    return;
                }
                foreach (string part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    string normalized = Normalize(part);
                    if (!paths.Contains(normalized))
                    {
                        continue;
                    }
                    if (!usage.TryGetValue(normalized, out List<UserRef> users))
                    {
                        usage[normalized] = users = new List<UserRef>();
                    }
                    if (!users.Exists(existing => existing.Label == user.Label))
                    {
                        users.Add(user);
                    }
                }
            }

            foreach ((string fileName, W3xObjectData data) in doc.ObjectData)
            {
                if (!ObjectFiles.TryGetValue(fileName, out ObjectCategory category))
                {
                    continue;
                }
                foreach (W3xObjectDefinition definition in data.Objects)
                {
                    string name = objects == null ? definition.Id : objects.ObjectName(category, definition.Id);
                    var user = new UserRef($"{name} ({definition.Id})", category, definition.Id);
                    foreach (W3xObjectModification modification in definition.Modifications)
                    {
                        if (modification.IsText)
                        {
                            Add(modification.TextValue, user);
                        }
                    }
                }
            }

            string script = ReadEntryText(doc, "war3map.j") ?? ReadEntryText(doc, "war3map.lua");
            if (!string.IsNullOrEmpty(script))
            {
                script = script.ToLowerInvariant();
                var scriptUser = new UserRef("地图脚本", null, "");
                foreach (ImportRow row in list)
                {
                    if (usage.ContainsKey(row.Normalized))
                    {
                        continue;
                    }
                    if (script.Contains(row.Normalized, StringComparison.Ordinal))
                    {
                        Add(row.DisplayPath, scriptUser);
                    }
                }
            }

            string loading = doc.Info?.LoadingScreenModel;
            if (!string.IsNullOrWhiteSpace(loading))
            {
                Add(loading, new UserRef("加载画面", null, ""));
            }

            var overrideUser = new UserRef("覆盖内置资源", null, "");
            foreach (ImportRow row in list)
            {
                if (usage.TryGetValue(row.Normalized, out List<UserRef> users) && users.Count > 0)
                {
                    continue;
                }
                if (row.Normalized.StartsWith("terrainart/", StringComparison.Ordinal)
                    || row.Normalized.StartsWith("replaceabletextures/", StringComparison.Ordinal)
                    || ExistsInExtract(row.DisplayPath))
                {
                    Add(row.DisplayPath, overrideUser);
                }
            }
        }
    }

    private static void DeleteEntries(MapDocument document, string[] displayPaths)
    {
        foreach (string display in displayPaths)
        {
            string normalized = Normalize(display);
            document.Entries.RemoveAll(entry => Normalize(entry.Name) == normalized);
            document.Imports?.Entries.RemoveAll(import => Normalize(import.FullPath) == normalized);
        }
    }

    private static string ReadEntryText(MapDocument document, string name)
    {
        byte[] data = document.Find(name);
        return data == null || data.Length == 0 ? null : Encoding.UTF8.GetString(data);
    }

    private static bool ExistsInExtract(string displayPath)
    {
        string path = displayPath.Replace('\\', '/').Trim('/');
        if (ResourceLoader.Exists($"res://extract/{path}"))
        {
            return true;
        }
        return ResourceLoader.Exists($"res://extract/{path.ToLowerInvariant()}");
    }

    private static bool IsStandard(string normalized)
        => StandardFiles.Contains(normalized) || normalized.StartsWith("_locales/", StringComparison.Ordinal);

    private static string Normalize(string path)
        => (path ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1048576)
        {
            return $"{bytes / 1048576.0:0.0} MB";
        }
        if (bytes >= 1024)
        {
            return $"{bytes / 1024.0:0.0} KB";
        }
        return $"{bytes} B";
    }

    private static List<TreeItem> HiddenChildren(Tree tree)
    {
        var items = new List<TreeItem>();
        TreeItem root = tree.GetRoot();
        if (root == null)
        {
            return items;
        }
        for (TreeItem child = root.GetFirstChild(); child != null; child = child.GetNext())
        {
            items.Add(child);
        }
        return items;
    }
}