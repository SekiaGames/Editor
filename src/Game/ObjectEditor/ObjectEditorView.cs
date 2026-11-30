using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Edit;

namespace WorldEdit.ObjectEditor;

public static class ObjectEditorView
{
    private static (HashSet<string> Campaign, HashSet<string> Hidden) _unitUiFilters;

    public static Control Build(ObjectEditorController editor)
    {
        if (editor == null)
        {
            var empty = W.Col(6);
            empty.AddChild(W.Dim("先打开一张地图才能编辑对象"));
            return empty;
        }

        var tabs = new TabContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1000, 600),
        };
        AddTab(tabs, "单位", BuildTab(editor, ObjectCategory.Unit));
        AddTab(tabs, "物品", BuildTab(editor, ObjectCategory.Item));
        AddTab(tabs, "可破坏物", BuildTab(editor, ObjectCategory.Destructable));
        AddTab(tabs, "地形装饰物", BuildTab(editor, ObjectCategory.Doodad));
        AddTab(tabs, "技能", BuildTab(editor, ObjectCategory.Ability));
        AddTab(tabs, "魔法效果", BuildTab(editor, ObjectCategory.Buff));
        AddTab(tabs, "科技", BuildTab(editor, ObjectCategory.Upgrade));
        if (int.TryParse(OS.GetEnvironment("WE_OBJECT_TAB"), out int tab))
        {
            tabs.CurrentTab = Math.Clamp(tab, 0, tabs.GetTabCount() - 1);
        }
        return tabs;
    }

    private static void AddTab(TabContainer tabs, string title, Control content)
    {
        tabs.AddChild(content);
        int index = tabs.GetTabCount() - 1;
        tabs.SetTabTitle(index, title);
    }

    private static Control BuildTab(ObjectEditorController editor, ObjectCategory category)
    {
        var root = new HBoxContainer();
        root.AddThemeConstantOverride("separation", 6);

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) };
        var search = W.Edit("搜索对象...");
        var tree = W.MakeTree(1);
        tree.AutoTooltip = false;
        StyleObjectTree(tree);
        var buttons = W.Row(4);
        var create = W.B("新建", "new32x32", "以当前选中对象为基础创建自定义对象");
        var delete = W.B("删除", "exit32x32", "只能删除自定义对象");
        buttons.AddChild(create);
        buttons.AddChild(delete);
        buttons.AddChild(W.Spacer());
        left.AddChild(search);
        left.AddChild(tree);
        left.AddChild(buttons);

        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var title = W.L("", 13);
        var baseInfo = W.Dim("");
        right.AddChild(title);
        right.AddChild(baseInfo);

        var fieldTools = W.Row(6);
        var fieldSearch = W.Edit("搜索字段...");
        var fieldCategory = W.Combo("全部分类");
        fieldTools.AddChild(fieldSearch);
        fieldTools.AddChild(fieldCategory);
        right.AddChild(fieldTools);

        var fieldTree = W.MakeTree(3, "字段", "值", "类型");
        fieldTree.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        right.AddChild(fieldTree);

        var inspector = W.Group("字段编辑", W.Dim("选择一个字段"));
        right.AddChild(inspector);

        root.AddChild(left);
        root.AddChild(right);

        var fieldByKey = new Dictionary<string, ObjectField>(StringComparer.OrdinalIgnoreCase);
        var fields = new List<ObjectField>();
        string selectedFieldKey = null;
        bool rebuilding = false;

        void RebuildFields()
        {
            rebuilding = true;
            fields.Clear();
            fieldByKey.Clear();
            string selectedId = editor.Selected(category);
            title.Text = selectedId == null ? "未选择对象" : $"{editor.ObjectName(category, selectedId)}  ({selectedId})";
            baseInfo.Text = selectedId == null ? "" : $"基础对象：{editor.Index.ResolveBaseId(selectedId)}  类别：{CategoryLabel(category)}";

            string currentCategory = fieldCategory.Selected > 0 ? fieldCategory.GetItemText(fieldCategory.Selected) : "";
            fieldCategory.Clear();
            fieldCategory.AddItem("全部分类");
            List<ObjectField> schema = selectedId == null ? new List<ObjectField>() : editor.Fields(category);
            var categories = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectField field in schema)
            {
                if (seen.Add(field.CategoryName) && !string.IsNullOrEmpty(field.CategoryName))
                {
                    categories.Add(field.CategoryName);
                }
            }
            categories.Sort(StringComparer.Ordinal);
            foreach (string name in categories)
            {
                fieldCategory.AddItem(name);
            }
            int restoreCategory = 0;
            for (int index = 0; index < fieldCategory.ItemCount; index++)
            {
                if (fieldCategory.GetItemText(index) == currentCategory)
                {
                    restoreCategory = index;
                    break;
                }
            }
            fieldCategory.Selected = restoreCategory;

            string categoryFilter = fieldCategory.Selected > 0 ? fieldCategory.GetItemText(fieldCategory.Selected) : "";
            string query = fieldSearch.Text.Trim();
            foreach (ObjectField field in schema)
            {
                if (!string.IsNullOrEmpty(categoryFilter) && field.CategoryName != categoryFilter)
                {
                    continue;
                }
                if (query.Length > 0
                    && field.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && field.MetaId.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && field.Field.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                fields.Add(field);
            }

            fieldTree.Clear();
            TreeItem rootItem = fieldTree.CreateItem();
            TreeItem restoreItem = null;
            for (int index = 0; index < fields.Count; index++)
            {
                ObjectField field = fields[index];
                TreeItem item = fieldTree.CreateItem(rootItem);
                item.SetText(0, field.Caption);
                item.SetText(1, editor.DisplayValue(field, category));
                item.SetText(2, field.Type);
                item.SetTooltipText(0, $"{field.MetaId}  {field.Slk}.{field.Column}");
                item.SetMetadata(0, field.EditKey);
                fieldByKey[field.EditKey] = field;
                if (selectedFieldKey == field.EditKey)
                {
                    restoreItem = item;
                }
            }
            rebuilding = false;
            if (restoreItem != null)
            {
                restoreItem.Select(0);
                ShowField(restoreItem);
            }
            else
            {
                selectedFieldKey = null;
                ClearInspector();
            }
        }

        void RebuildTree()
        {
            rebuilding = true;
            tree.Clear();
            TreeItem rootItem = tree.CreateItem();
            var groups = new Dictionary<string, TreeItem>(StringComparer.OrdinalIgnoreCase);
            var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectTreeGroup group in editor.Groups(category))
            {
                labels[group.Race + "/" + group.Sub] = group.SubLabel;
                labels[group.Race + "/"] = group.RaceLabel;
            }

            string query = search.Text.Trim();
            string selectedId = editor.Selected(category);
            var visible = new List<ObjectTreeEntry>();
            foreach (ObjectTreeEntry entry in editor.Tree(category))
            {
                if (category == ObjectCategory.Unit && !entry.Custom)
                {
                    string baseId = editor.Index.ResolveBaseId(entry.Id);
                    if (CampaignUnitIds().Contains(baseId) || HiddenUnitIds().Contains(baseId))
                    {
                        continue;
                    }
                }
                if (query.Length > 0
                    && entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && entry.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                visible.Add(entry);
            }

            var raceCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var subCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectTreeEntry entry in visible)
            {
                raceCounts[entry.Race] = raceCounts.GetValueOrDefault(entry.Race) + 1;
                string countKey = entry.Race + "/" + entry.Sub;
                subCounts[countKey] = subCounts.GetValueOrDefault(countKey) + 1;
            }

            TreeItem restore = null;
            string firstId = null;
            foreach (ObjectTreeEntry entry in visible)
            {
                string raceKey = entry.Race + "/";
                if (!groups.TryGetValue(raceKey, out TreeItem raceItem))
                {
                    raceItem = tree.CreateItem(rootItem);
                    string raceLabel = labels.TryGetValue(raceKey, out string label) ? label : entry.Race;
                    raceItem.SetText(0, $"{raceLabel}({raceCounts[entry.Race]})");
                    raceItem.SetSelectable(0, false);
                    groups[raceKey] = raceItem;
                }
                TreeItem parentItem = raceItem;
                if (!string.IsNullOrEmpty(entry.Sub))
                {
                    string subKey = entry.Race + "/" + entry.Sub;
                    if (!groups.TryGetValue(subKey, out TreeItem subItem))
                    {
                        subItem = tree.CreateItem(raceItem);
                        string subLabel = labels.TryGetValue(subKey, out string label) ? label : entry.Sub;
                        subItem.SetText(0, $"{subLabel}({subCounts[subKey]})");
                        subItem.SetSelectable(0, false);
                        subItem.Collapsed = false;
                        groups[subKey] = subItem;
                    }
                    parentItem = subItem;
                }

                TreeItem item = tree.CreateItem(parentItem);
                firstId ??= entry.Id;
                item.SetText(0, entry.Name);
                if (category is ObjectCategory.Unit or ObjectCategory.Item
                    or ObjectCategory.Ability or ObjectCategory.Buff or ObjectCategory.Upgrade)
                {
                    Texture2D icon = Palettes.UnitIcon(editor, entry.Id, category);
                    if (icon != null)
                    {
                        item.SetIcon(0, icon);
                    }
                }
                item.SetMetadata(0, entry.Id);
                if (entry.Id == selectedId)
                {
                    restore = item;
                }
            }
            if (restore != null)
            {
                restore.Select(0);
            }
            rebuilding = false;
            if (restore == null && selectedId == null && firstId != null)
            {
                editor.Select(category, firstId);
            }
        }

        void ClearInspector()
        {
            var body = inspector.GetChild(0) as Container;
            if (body == null)
            {
                return;
            }
            foreach (Node child in body.GetChildren())
            {
                body.RemoveChild(child);
                child.QueueFree();
            }
            body.AddChild(W.Dim("选择一个字段"));
        }

        void ShowField(TreeItem item)
        {
            string key = item.GetMetadata(0).AsString();
            if (string.IsNullOrEmpty(key) || !fieldByKey.TryGetValue(key, out ObjectField field))
            {
                ClearInspector();
                return;
            }
            selectedFieldKey = key;
            var body = inspector.GetChild(0) as Container;
            if (body == null)
            {
                return;
            }
            foreach (Node child in body.GetChildren())
            {
                body.RemoveChild(child);
                child.QueueFree();
            }

            body.AddChild(W.L($"{field.Caption}  [{field.Type}]", 12));
            body.AddChild(W.Dim($"编辑键：{field.MetaId} / 等级 {field.Level} / 数据 {field.DataPointer}"));
            body.AddChild(W.Dim($"基础值：{editor.Resolver.Display(editor.Resolver.BaseValue(category, editor.Selected(category), field))}"));

            string raw = editor.RawValue(field, category);
            Control input;
            if (string.Equals(field.Type, "bool", StringComparison.OrdinalIgnoreCase))
            {
                var check = W.Check("启用", raw == "1");
                body.AddChild(check);
                input = check;
            }
            else if (ObjectFieldTypes.IsList(field.Type))
            {
                var edit = W.Edit("逗号分隔的 ID");
                edit.Text = raw;
                edit.TooltipText = "列表字段暂按原始 ID 文本编辑";
                body.AddChild(edit);
                input = edit;
            }
            else if (field.Type is "doodadCategory" or "destructableCategory")
            {
                var combo = W.Combo();
                int selected = -1;
                foreach ((string categoryKey, string _) in DoodadPaletteData.Categories)
                {
                    if (field.Type == "destructableCategory" && categoryKey is not ("D" or "P" or "B"))
                    {
                        continue;
                    }
                    combo.AddItem(DoodadPaletteData.CategoryName(categoryKey));
                    combo.SetItemMetadata(combo.ItemCount - 1, categoryKey);
                    if (string.Equals(categoryKey, raw, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = combo.ItemCount - 1;
                    }
                }
                if (selected < 0 && raw.Length > 0)
                {
                    combo.AddItem(raw);
                    combo.SetItemMetadata(combo.ItemCount - 1, raw);
                    selected = combo.ItemCount - 1;
                }
                combo.Selected = Math.Max(0, selected);
                body.AddChild(combo);
                input = combo;
            }
            else if (ObjectFieldSchema.HasEnum(field.Type))
            {
                var combo = W.Combo();
                int selected = -1;
                foreach ((string keyValue, string label) in ObjectFieldSchema.EnumValues(field.Type))
                {
                    combo.AddItem(label);
                    combo.SetItemMetadata(combo.ItemCount - 1, keyValue);
                    if (string.Equals(keyValue, raw, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = combo.ItemCount - 1;
                    }
                }
                if (selected < 0 && raw.Length > 0)
                {
                    combo.AddItem(raw);
                    combo.SetItemMetadata(combo.ItemCount - 1, raw);
                    selected = combo.ItemCount - 1;
                }
                combo.Selected = Math.Max(0, selected);
                body.AddChild(combo);
                input = combo;
            }
            else if (field.Type is "int")
            {
                var spin = W.Spin(int.MinValue, int.MaxValue, 1,
                    int.TryParse(raw, out int number) ? number : 0);
                body.AddChild(spin);
                input = spin;
            }
            else if (field.Type is "string" or "stringList")
            {
                var edit = new TextEdit
                {
                    Text = editor.DisplayValue(field, category),
                    CustomMinimumSize = new Vector2(0, 70),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                };
                edit.AddThemeFontSizeOverride("font_size", 12);
                body.AddChild(edit);
                input = edit;
            }
            else
            {
                var edit = W.Edit("值");
                edit.Text = raw;
                body.AddChild(edit);
                input = edit;
            }

            var applyRow = W.Row(6);
            var apply = W.B("应用");
            apply.Pressed += () =>
            {
                string value;
                switch (input)
                {
                    case CheckBox check:
                        value = check.ButtonPressed ? "1" : "0";
                        break;
                    case OptionButton combo:
                        value = combo.GetItemMetadata(combo.Selected).AsString();
                        break;
                    case SpinBox spin:
                        value = ((int)spin.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case TextEdit text:
                        value = text.Text;
                        break;
                    default:
                        value = ((LineEdit)input).Text;
                        break;
                }
                editor.SetField(category, field, value);
                RebuildFields();
            };
            applyRow.AddChild(apply);
            applyRow.AddChild(W.Spacer());
            body.AddChild(applyRow);
        }

        tree.ItemSelected += () =>
        {
            if (rebuilding)
            {
                return;
            }
            TreeItem item = tree.GetSelected();
            string id = item?.GetMetadata(0).AsString();
            if (string.IsNullOrEmpty(id))
            {
                return;
            }
            editor.Select(category, id);
        };

        fieldTree.ItemSelected += () =>
        {
            if (rebuilding)
            {
                return;
            }
            TreeItem item = fieldTree.GetSelected();
            if (item != null)
            {
                ShowField(item);
            }
        };

        create.Pressed += () => ShowCreateDialog(editor, category, tree.GetSelected()?.GetMetadata(0).AsString(), tree);
        delete.Pressed += () =>
        {
            string id = editor.Selected(category);
            if (id != null && editor.IsCustom(category, id))
            {
                editor.DeleteObject(category, id);
            }
        };
        search.TextChanged += _ => RebuildTree();
        fieldSearch.TextChanged += _ => RebuildFields();
        fieldCategory.ItemSelected += _ =>
        {
            if (!rebuilding)
            {
                RebuildFields();
            }
        };

        void OnSelectionChanged()
        {
            RebuildFields();
        }

        void OnChanged()
        {
            RebuildTree();
            RebuildFields();
        }

        editor.SelectionChanged += OnSelectionChanged;
        editor.Changed += OnChanged;
        root.TreeExiting += () =>
        {
            editor.SelectionChanged -= OnSelectionChanged;
            editor.Changed -= OnChanged;
        };

        RebuildTree();
        RebuildFields();
        return root;
    }

    private static void StyleObjectTree(Tree tree)
    {
        StyleBoxFlat selected = UiTheme.Box(UiTheme.AccentLight, Color.FromHtml("a8d2fd"), 2);
        tree.AddThemeStyleboxOverride("selected", selected);
        tree.AddThemeStyleboxOverride("selected_focus", selected);
        tree.AddThemeStyleboxOverride("hovered", new StyleBoxEmpty());
        tree.AddThemeStyleboxOverride("hovered_dimmed", new StyleBoxEmpty());
        tree.AddThemeStyleboxOverride("hovered_selected", selected);
        tree.AddThemeStyleboxOverride("hovered_selected_focus", selected);
        tree.AddThemeStyleboxOverride("cursor", new StyleBoxEmpty());
        tree.AddThemeStyleboxOverride("cursor_unfocused", new StyleBoxEmpty());
        tree.AddThemeColorOverride("font_hovered_color", UiTheme.Text);
        tree.AddThemeColorOverride("font_hovered_dimmed_color", UiTheme.Text);
        tree.AddThemeColorOverride("font_hovered_selected_color", UiTheme.Text);
        tree.AddThemeColorOverride("font_selected_color", UiTheme.Text);
        tree.AddThemeFontSizeOverride("font_size", 11);
        tree.AddThemeConstantOverride("icon_max_width", 14);
        tree.AddThemeConstantOverride("v_separation", 1);
    }

    private static HashSet<string> CampaignUnitIds()
    {
        EnsureUnitUiFilters();
        return _unitUiFilters.Campaign;
    }

    private static HashSet<string> HiddenUnitIds()
    {
        EnsureUnitUiFilters();
        return _unitUiFilters.Hidden;
    }

    private static void EnsureUnitUiFilters()
    {
        if (_unitUiFilters.Campaign != null)
        {
            return;
        }
        var campaign = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        SlkTable unitUi = War3Tables.UnitUI();
        foreach (int row in unitUi.DataRows)
        {
            string id = (unitUi.Get(row, "unitUIID") ?? "").Trim();
            if (id.Length != 4)
            {
                continue;
            }
            string campaignValue = (unitUi.Get(row, "campaign") ?? "").Trim();
            if (campaignValue.Length > 0 && campaignValue != "0")
            {
                campaign.Add(id);
            }
            if (unitUi.GetInt(row, "hiddenInEditor", 0) != 0)
            {
                hidden.Add(id);
            }
        }
        _unitUiFilters = (campaign, hidden);
    }

    private static string CategoryLabel(ObjectCategory category)
    {
        return category switch
        {
            ObjectCategory.Unit => "单位",
            ObjectCategory.Item => "物品",
            ObjectCategory.Destructable => "可破坏物",
            ObjectCategory.Doodad => "地形装饰物",
            ObjectCategory.Ability => "技能",
            ObjectCategory.Buff => "魔法效果",
            ObjectCategory.Upgrade => "科技",
            _ => category.ToString(),
        };
    }

    private static void ShowCreateDialog(ObjectEditorController editor, ObjectCategory category, string baseId, Control host)
    {
        if (string.IsNullOrEmpty(baseId))
        {
            return;
        }

        bool hero = editor.IsHeroBase(category, baseId);
        var dialog = new ConfirmationDialog
        {
            Title = "新建对象",
            OkButtonText = "创建",
            Size = new Vector2I(360, 210),
        };
        var body = W.Col(8);
        body.AddChild(W.L($"基础对象：{editor.ObjectName(category, baseId)}  ({baseId})", 12));
        body.AddChild(W.Dim("新 ID 必须 4 字符，且不能与任何现有对象重复"));
        var idEdit = W.Edit("4 字符 ID", editor.Index.GenerateUniqueId(hero));
        var copy = W.Check("复制基础对象的已有修改", true);
        var error = W.L("", 11, UiTheme.Warn);
        body.AddChild(idEdit);
        body.AddChild(copy);
        body.AddChild(error);
        dialog.AddChild(body);
        dialog.Confirmed += () =>
        {
            string newId = idEdit.Text.Trim();
            if (editor.CreateObject(category, baseId, newId, hero, copy.ButtonPressed))
            {
                dialog.QueueFree();
                return;
            }
            error.Text = "ID 不可用：必须 4 字符、大小写符合英雄规则、且全局唯一";
            dialog.PopupCentered(new Vector2I(360, 210));
        };
        dialog.Canceled += () => dialog.QueueFree();
        host.GetTree().Root.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(360, 210));
    }
}