using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.Edit;
using WorldEdit.ObjectEditor;
using WorldEdit.World;

namespace WorldEdit;

public static class Windows
{
    public static Window Host(string title, Vector2I size, Control body, Control footer, System.Action onClose, bool modal = true)
    {
        var win = new Window
        {
            Title = title,
            Size = size,
            MinSize = new Vector2I(360, 240),
            Transient = true,
            Exclusive = modal,
            Unresizable = false,
            Theme = UiTheme.Build(),
        };
        win.CloseRequested += onClose;

        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var sb = UiTheme.Box(UiTheme.PanelBg, UiTheme.Border, 0);
        sb.ContentMarginLeft = 0;
        sb.ContentMarginRight = 0;
        sb.ContentMarginTop = 0;
        sb.ContentMarginBottom = 0;
        panel.AddThemeStyleboxOverride("panel", sb);

        var col = W.Col(0);
        var bodyWrap = W.Pad(body, 10, 10, 10, 8);
        bodyWrap.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        col.AddChild(bodyWrap);

        if (footer != null)
        {
            col.AddChild(new HSeparator());
            col.AddChild(W.Pad(footer, 10, 6, 10, 8));
        }

        panel.AddChild(col);
        win.AddChild(panel);
        return win;
    }

    public static Control Footer(System.Action ok, System.Action cancel)
    {
        var row = W.Row(6);
        row.Alignment = BoxContainer.AlignmentMode.End;
        var okBtn = W.B("确定");
        okBtn.CustomMinimumSize = new Vector2(80, 26);
        okBtn.Pressed += ok;
        var cancelBtn = W.B("取消");
        cancelBtn.CustomMinimumSize = new Vector2(80, 26);
        cancelBtn.Pressed += cancel;
        row.AddChild(okBtn);
        row.AddChild(cancelBtn);
        return row;
    }

    private static HBoxContainer Field(string label, Control input, int labelWidth = 96)
    {
        var row = W.Row(8);
        var l = W.L(label, 12, UiTheme.TextDim);
        l.CustomMinimumSize = new Vector2(labelWidth, 0);
        l.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(l);
        input.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(input);
        return row;
    }

    public static Control Note(string text)
    {
        var l = W.L(text, 11, UiTheme.Warn);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    private static Control Banner(string text)
    {
        var panel = new PanelContainer();
        var sb = UiTheme.Box(UiTheme.BannerBg, UiTheme.BannerBorder, 4);
        panel.AddThemeStyleboxOverride("panel", sb);
        var l = W.L(text, 11, UiTheme.BannerText);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        panel.AddChild(l);
        return panel;
    }

    public sealed class MapInfoView
    {
        public Control Root;
        public LineEdit Name;
    }

    public static MapInfoView MapInfo(MapDocument document)
    {
        var view = new MapInfoView();
        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        tabs.CustomMinimumSize = new Vector2(680, 440);

        var desc = W.Col(8);
        var nameEdit = W.Edit("", document?.MapName ?? "");
        nameEdit.Editable = document != null;
        nameEdit.TooltipText = document == null ? "先打开一张地图" : "改名会写进 war3map.wts，保存后生效";
        view.Name = nameEdit;
        desc.AddChild(Field("地图名称", nameEdit));
        desc.AddChild(Field("建议玩家", W.Edit("", "2")));
        var descBox = new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 110),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Text = "[打桩] 地图描述占位文本。",
        };
        descBox.AddThemeFontSizeOverride("font_size", 12);
        desc.AddChild(W.L("描述", 12, UiTheme.TextDim));
        desc.AddChild(descBox);
        desc.AddChild(Field("作者", W.Edit("", "Sekia")));
        var meta = W.Row(24);
        meta.AddChild(W.L("地图版本：28", 12, UiTheme.TextDim));
        meta.AddChild(W.L("编辑器版本：6061", 12, UiTheme.TextDim));
        desc.AddChild(meta);
        tabs.AddChild(desc);
        tabs.SetTabTitle(0, "描述");

        var load = W.Col(8);
        var radios = W.Col(4);
        radios.AddChild(new CheckBox { Text = "使用默认画面", ButtonPressed = true });
        radios.AddChild(new CheckBox { Text = "使用战役画面" });
        radios.AddChild(new CheckBox { Text = "使用导入的文件" });
        load.AddChild(radios);
        load.AddChild(Field("战役画面", W.Combo("(无)", "人类战役", "兽族战役", "不死族战役")));
        load.AddChild(Field("导入文件", W.Combo("(无)")));
        load.AddChild(Field("标题", W.Edit("", "洛丹伦的夏天")));
        load.AddChild(Field("副标题", W.Edit("", "")));
        load.AddChild(W.L("载入文本", 12, UiTheme.TextDim));
        load.AddChild(new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 80),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Text = "[打桩]",
        });
        tabs.AddChild(load);
        tabs.SetTabTitle(1, "载入画面");

        var opts = W.Col(8);
        var flags = W.Col(2);
        flags.AddChild(new CheckBox { Text = "近战地图" });
        flags.AddChild(new CheckBox { Text = "预览时隐藏小地图" });
        flags.AddChild(new CheckBox { Text = "遮蔽区域半可见" });
        flags.AddChild(new CheckBox { Text = "悬崖岸边显示水波", ButtonPressed = true });
        flags.AddChild(new CheckBox { Text = "缓坡显示水波", ButtonPressed = true });
        flags.AddChild(new CheckBox { Text = "使用物品分类系统" });
        opts.AddChild(flags);

        var fog = W.Col(6);
        var fogRow1 = W.Row(10);
        fogRow1.AddChild(Field("风格", W.Combo("线性", "指数", "指数平方"), 48));
        fogRow1.AddChild(Field("颜色", W.B("选择颜色…"), 48));
        fog.AddChild(fogRow1);
        var fogRow2 = W.Row(10);
        fogRow2.AddChild(Field("Z 起点", W.Spin(-10000, 10000, 1, 0), 56));
        fogRow2.AddChild(Field("Z 终点", W.Spin(-10000, 10000, 1, 5000), 56));
        fogRow2.AddChild(Field("密度", W.Spin(0, 1, 0.01, 0.5), 40));
        fog.AddChild(fogRow2);
        opts.AddChild(W.Group("地形雾", fog));

        var env = W.Col(6);
        env.AddChild(Field("全局天气", W.Combo("无", "小雨", "暴雨", "雪")));
        env.AddChild(Field("声音环境", W.Combo("默认", "森林", "洞穴", "城市")));
        env.AddChild(Field("光照环境", W.Combo("默认", "白天", "黄昏", "夜晚")));
        env.AddChild(Field("数据集", W.Combo("标准", "资料片")));
        env.AddChild(Field("水体着色", W.B("选择颜色…")));
        opts.AddChild(W.Group("环境", env));
        opts.AddChild(W.Spacer());
        tabs.AddChild(opts);
        tabs.SetTabTitle(2, "选项");

        var size = W.Col(8);
        size.AddChild(Banner("HiveWE 0.6 的这个页签只有一个「?」标签，尺寸与相机边界没有实现。这里是按官方 WE 的字段预排的界面。"));
        var grid = W.Grid(2, 8);
        grid.AddChild(W.L("左边界", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 32, 32));
        grid.AddChild(W.L("下边界", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 32, 32));
        grid.AddChild(W.L("右边界", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 32, 32));
        grid.AddChild(W.L("上边界", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 32, 32));
        grid.AddChild(W.L("可玩区域 左", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 16, 0));
        grid.AddChild(W.L("可玩区域 下", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 16, 0));
        grid.AddChild(W.L("可玩区域 右", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 16, 0));
        grid.AddChild(W.L("可玩区域 上", 12, UiTheme.TextDim));
        grid.AddChild(W.Spin(0, 480, 16, 0));
        size.AddChild(grid);
        size.AddChild(W.Spacer());
        tabs.AddChild(size);
        tabs.SetTabTitle(3, "尺寸与边界");

        view.Root = tabs;
        return view;
    }

    public static Control TriggerEditor()
    {
        var split = W.Row(0);
        split.CustomMinimumSize = new Vector2(960, 520);

        var left = W.Col(6);
        left.CustomMinimumSize = new Vector2(250, 0);
        left.AddChild(W.Edit("搜索触发器…"));
        var tree = W.MakeTree(1, "触发器");
        var rootItem = tree.CreateItem();
        var mapCat = tree.CreateItem(rootItem);
        mapCat.SetText(0, "地图");
        foreach (var t in Defs.TriggerTree)
        {
            var it = tree.CreateItem(mapCat);
            it.SetText(0, t);
        }
        var varCat = tree.CreateItem(rootItem);
        varCat.SetText(0, "变量（211）");
        tree.ItemSelected += () => Stub.Fire("trigger.select");
        left.AddChild(tree);
        split.AddChild(left);

        var right = W.Col(4);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var toolbar = W.Row(4);
        var newGui = W.B("新建触发器", "new32x32");
        var newScript = W.B("新建脚本", "triggereditor32x32");
        var comment = W.B("注释", "description32x32");
        var generate = W.B("生成脚本", "save32x32");
        newGui.Pressed += () => Stub.Fire("trigger.new");
        newScript.Pressed += () => Stub.Fire("trigger.new_script");
        comment.Pressed += () => Stub.Fire("trigger.new_comment");
        generate.Pressed += () => Stub.Fire("trigger.generate");
        toolbar.AddChild(newGui);
        toolbar.AddChild(newScript);
        toolbar.AddChild(comment);
        toolbar.AddChild(W.Spacer());
        toolbar.AddChild(generate);
        right.AddChild(toolbar);

        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var eca = W.Row(0);
        var ecaTree = W.MakeTree(2, "事件 / 条件 / 动作", "参数");
        ecaTree.CustomMinimumSize = new Vector2(420, 0);
        var ecaRoot = ecaTree.CreateItem();
        var ev = ecaTree.CreateItem(ecaRoot);
        ev.SetText(0, "事件");
        var evItem = ecaTree.CreateItem(ev);
        evItem.SetText(0, "地图初始化");
        var cd = ecaTree.CreateItem(ecaRoot);
        cd.SetText(0, "条件");
        var ac = ecaTree.CreateItem(ecaRoot);
        ac.SetText(0, "动作");
        var a1 = ecaTree.CreateItem(ac);
        a1.SetText(0, "设置天气效果");
        a1.SetText(1, "小雨");
        var a2 = ecaTree.CreateItem(ac);
        a2.SetText(0, "创建单位");
        a2.SetText(1, "步兵 @ 出生点");
        eca.AddChild(ecaTree);

        var param = W.Col(6);
        param.CustomMinimumSize = new Vector2(240, 0);
        param.AddChild(W.L("参数", 12, UiTheme.HeaderText));
        param.AddChild(Field("天气", W.Combo("无", "小雨", "暴雨"), 48));
        param.AddChild(Field("单位", W.Combo("步兵", "弓箭手", "骑士"), 48));
        param.AddChild(W.Spacer());
        eca.AddChild(param);
        tabs.AddChild(eca);
        tabs.SetTabTitle(0, "触发编辑器");

        var script = new TextEdit
        {
            Text = "function Trig_Melee_Initialization_Actions takes nothing returns nothing\n    call MeleeStartingVisibility(  )\n    call MeleeStartingHeroLimit(  )\n    call MeleeGrantItemsToHero(  )\nendfunction\n\n//===========================================================================\nfunction InitTrig_Melee_Initialization takes nothing returns nothing\n    set gg_trg_Melee_Initialization = CreateTrigger(  )\n    call TriggerAddAction( gg_trg_Melee_Initialization, function Trig_Melee_Initialization_Actions )\nendfunction\n",
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Editable = true,
        };
        script.AddThemeFontSizeOverride("font_size", 12);
        tabs.AddChild(script);
        tabs.SetTabTitle(1, "脚本");

        right.AddChild(tabs);
        split.AddChild(right);
        return split;
    }

    public static Control ImportManager()
    {
        var col = W.Col(8);
        col.CustomMinimumSize = new Vector2(760, 430);

        var row = W.Row(6);
        var newFolder = W.B("新建文件夹", "new32x32");
        var import = W.B("导入文件", "open32x32");
        var exportAll = W.B("导出全部", "saveas32x32");
        var openExplorer = W.B("在资源管理器中打开");
        newFolder.Pressed += () => Stub.Fire("import.new_folder");
        import.Pressed += () => Stub.Fire("import.import_files");
        exportAll.Pressed += () => Stub.Fire("import.export_all");
        openExplorer.Pressed += () => Stub.Fire("import.open_explorer");
        row.AddChild(newFolder);
        row.AddChild(import);
        row.AddChild(exportAll);
        row.AddChild(W.Spacer());
        row.AddChild(openExplorer);
        col.AddChild(row);

        col.AddChild(W.Dim("0.6 的导入管理器已经退化成文件浏览器，导入/导出按钮的连接被注释掉了。"));

        var tree = W.MakeTree(3, "名称", "大小", "来源");
        var root = tree.CreateItem();
        foreach (var (name, size) in new[]
                 {
                     ("war3map.j", "42.1 KB"), ("war3map.w3e", "32.7 KB"), ("war3map.doo", "18.4 KB"),
                     ("war3mapUnits.doo", "2.1 KB"), ("war3map.w3i", "1.2 KB"), ("war3map.wpm", "48.0 KB"),
                     ("war3map.wtg", "26.8 KB"), ("war3map.wct", "1.0 KB"), ("war3map.wts", "3.4 KB"),
                     ("_Locales/enUS.w3mod/war3map.wts", "3.4 KB"), ("_Locales/zhCN.w3mod/war3map.wts", "3.4 KB"),
                 })
        {
            var it = tree.CreateItem(root);
            it.SetText(0, name);
            it.SetText(1, size);
            it.SetText(2, "地图");
        }
        tree.ItemSelected += () => Stub.Fire("import.select");
        col.AddChild(tree);
        return col;
    }

    public static int SettingsTab;
    public static ShortcutPad UndoPad;

    public static Control Settings(ViewportPanel view)
    {
        var tabs = new TabContainer { CustomMinimumSize = new Vector2(500, 330), SizeFlagsVertical = Control.SizeFlags.ExpandFill };

        var general = W.Col(10);
        general.AddChild(Field("主题", W.Combo("暗色", "亮色")));
        general.AddChild(new CheckBox { Text = "生成脚本时写入注释" });
        general.AddChild(W.Spacer());
        tabs.AddChild(general);
        tabs.SetTabTitle(0, "常规");

        tabs.AddChild(CameraSettingsBody(view));
        tabs.SetTabTitle(1, "相机");

        var test = W.Col(10);
        test.AddChild(Field("测试参数", W.Edit("-window")));
        test.AddChild(W.Dim("启动客户端时追加到命令行。"));
        test.AddChild(W.Spacer());
        tabs.AddChild(test);
        tabs.SetTabTitle(2, "测试");

        tabs.AddChild(HotkeysSettingsBody());
        tabs.SetTabTitle(3, "快捷键");

        tabs.CurrentTab = SettingsTab;
        return tabs;
    }

    public static Control HotkeysSettingsBody()
    {
        var col = W.Col(8);
        col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var undoPad = new ShortcutPad(
            () => new InputEventKey
            {
                Keycode = EditorHotkeys.UndoKey,
                CtrlPressed = EditorHotkeys.UndoCtrl,
                ShiftPressed = EditorHotkeys.UndoShift,
                AltPressed = EditorHotkeys.UndoAlt,
                MetaPressed = EditorHotkeys.UndoMeta,
            },
            EditorHotkeys.SetUndo);
        Windows.UndoPad = undoPad;
        col.AddChild(Field("撤销", undoPad, 116));

        var redoPad = new ShortcutPad(
            () => new InputEventKey
            {
                Keycode = EditorHotkeys.RedoKey,
                CtrlPressed = EditorHotkeys.RedoCtrl,
                ShiftPressed = EditorHotkeys.RedoShift,
                AltPressed = EditorHotkeys.RedoAlt,
                MetaPressed = EditorHotkeys.RedoMeta,
            },
            EditorHotkeys.SetRedo);
        col.AddChild(Field("重做", redoPad, 116));

        var buttons = W.Row(6);
        var clearUndo = W.B("清除撤销键");
        clearUndo.Pressed += undoPad.ClearBinding;
        var clearRedo = W.B("清除重做键");
        clearRedo.Pressed += redoPad.ClearBinding;
        var reset = W.B("恢复默认");
        reset.Pressed += () =>
        {
            EditorHotkeys.ResetDefaults();
            undoPad.Refresh();
            redoPad.Refresh();
        };
        buttons.AddChild(clearUndo);
        buttons.AddChild(clearRedo);
        buttons.AddChild(reset);
        buttons.AddChild(W.Spacer());
        col.AddChild(buttons);

        col.AddChild(W.Dim("点击按键框后按下新的组合键,按 Esc 取消本次录制,清除后该操作不再响应键盘。"));
        col.AddChild(W.Dim("录制时 Ctrl/Shift/Alt 会作为组合键的一部分,需要与字母、数字或功能键一起按下。"));
        col.AddChild(W.Spacer());
        return col;
    }

    private static Control CameraSettingsBody(ViewportPanel view)
    {
        var camera = W.Col(8);
        camera.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var fov = W.Spin(20, 120, 0.1, view.Fov);
        fov.ValueChanged += value => view.SetFov((float)value);
        camera.AddChild(Field("视野 FOV", fov, 116));
        camera.AddChild(W.Dim("垂直视角（度）。默认 50.705° 是 HiveWE 的实际视角（它把度数当弧度传了）；官方 WE 更接近 70°。"));

        var distance = W.Spin(0.5, 1000, 0.1, view.Distance / ViewportPanel.CellSize);
        distance.ValueChanged += value => view.SetDistance((float)value * ViewportPanel.CellSize);
        camera.AddChild(Field("相机距离（格）", distance, 116));

        var yaw = W.Spin(-180, 180, 1, view.Yaw);
        var pitch = W.Spin(-88, -6, 0.1, view.Pitch);
        yaw.ValueChanged += value => view.SetOrbit((float)value, (float)pitch.Value);
        pitch.ValueChanged += value => view.SetOrbit((float)yaw.Value, (float)value);
        camera.AddChild(Field("水平角", yaw, 116));
        camera.AddChild(Field("俯角", pitch, 116));
        camera.AddChild(W.Dim("初始朝向：水平角 180°、俯角 -55.98°（= HiveWE 的 vertical_angle -0.977）。"));

        var targetHeight = W.Spin(-200, 30000, 10, view.TargetHeight);
        targetHeight.ValueChanged += value => view.SetTargetHeight((float)value);
        camera.AddChild(Field("视觉中心高度", targetHeight, 116));

        var maxHeight = W.Spin(500, 30000, 100, view.MaxCameraHeight);
        maxHeight.ValueChanged += value => view.MaxCameraHeight = (float)value;
        camera.AddChild(Field("相机最高高度", maxHeight, 116));
        camera.AddChild(W.Dim("相机能抬到的最高世界单位（1 格 = 128）。滚轮、旋转、Shift 升降都受它约束。"));

        foreach (Control spin in new Control[] { fov, distance, yaw, pitch, targetHeight, maxHeight })
        {
            spin.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            spin.CustomMinimumSize = new Vector2(120, 26);
        }

        Label live = W.L("", 11, UiTheme.TextDim);
        System.Action refresh = () =>
        {
            if (!GodotObject.IsInstanceValid(live))
            {
                return;
            }
            Vector2 tile = view.TargetTile;
            live.Text = $"当前：相机 ({view.CameraPosition.X:0}, {view.CameraPosition.Y:0}, {view.CameraPosition.Z:0})"
                        + $"  中心格 ({tile.X:0.0}, {tile.Y:0.0})  FOV {view.Fov:0}";
        };
        view.CameraChanged += refresh;
        live.TreeExiting += () => view.CameraChanged -= refresh;
        refresh();
        camera.AddChild(live);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        scroll.AddChild(camera);
        return scroll;
    }

    private static Button TileIconButton(string tileId, int size, bool selected, System.Action pressed)
    {
        Texture2D icon = GroundTextureCatalog.Icon(tileId);
        Button b = icon != null
            ? W.TextureSwatch(icon, GroundTextureCatalog.NameOf(tileId), size)
            : W.B(tileId, null, GroundTextureCatalog.NameOf(tileId), true);
        if (icon == null)
        {
            b.CustomMinimumSize = new Vector2(size, size);
        }
        b.ButtonPressed = selected;
        b.Pressed += () => pressed?.Invoke();
        return b;
    }

    private static void ClearChildren(Node host)
    {
        foreach (Node child in host.GetChildren())
        {
            host.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static string ShortTileLabel(string tileId)
    {
        string name = GroundTextureCatalog.NameOf(tileId);
        int bracket = name.IndexOf('（');
        return bracket > 0 ? name[..bracket] : name;
    }

    public sealed class TilesetEditorView
    {
        public Control Root;
        public System.Func<bool> Commit;
    }

    public static TilesetEditorView TilesetEditor(W3eTerrain terrain, System.Action<string[], int[]> apply)
    {
        string[] original = terrain.GroundTextures.ToArray();
        var tiles = new List<string>(original);
        var removed = new List<string>();
        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string selected = null;
        foreach (string tile in tiles)
        {
            if (tile != GroundTextureCatalog.BlightId)
            {
                selected = tile;
                break;
            }
        }
        string available = null;
        char letter = selected != null && selected.Length > 0 ? char.ToUpperInvariant(selected[0]) : 'L';

        var root = W.Col(6);
        root.CustomMinimumSize = new Vector2(700, 420);
        root.AddChild(W.Dim("设置地表纹理列表，删除旧纹理时可选择替代纹理。"));

        root.AddChild(W.L("当前地表纹理", 12, UiTheme.HeaderText));
        var currentRow = W.Row(8);
        var currentHost = W.Col(4);
        var ops = W.Col(4);
        currentRow.AddChild(currentHost);
        currentRow.AddChild(ops);
        root.AddChild(currentRow);

        var removedHost = W.Col(4);
        root.AddChild(removedHost);

        var tilesetCombo = W.Combo();
        IReadOnlyList<(char Letter, string Name)> tilesets = GroundTextureCatalog.Tilesets();
        int tilesetIndex = 0;
        for (int index = 0; index < tilesets.Count; index++)
        {
            tilesetCombo.AddItem($"{tilesets[index].Name}（{tilesets[index].Letter}）");
            if (tilesets[index].Letter == letter)
            {
                tilesetIndex = index;
            }
        }
        tilesetCombo.Selected = tilesetIndex;
        var addRow = W.Row(8);
        addRow.AddChild(tilesetCombo);
        root.AddChild(addRow);
        var availableHost = W.Grid(10, 4);
        root.AddChild(availableHost);

        void Move(int delta)
        {
            if (selected == null)
            {
                return;
            }
            int index = tiles.IndexOf(selected);
            int target = index + delta;
            if (index < 0 || target < 0 || target >= tiles.Count)
            {
                return;
            }
            (tiles[index], tiles[target]) = (tiles[target], tiles[index]);
            Rebuild();
        }

        void Remove()
        {
            if (selected == null || selected == GroundTextureCatalog.BlightId)
            {
                return;
            }
            tiles.Remove(selected);
            if (!removed.Contains(selected))
            {
                removed.Add(selected);
            }
            string fallback = null;
            foreach (string tile in tiles)
            {
                if (tile != GroundTextureCatalog.BlightId)
                {
                    fallback = tile;
                    break;
                }
            }
            replacements[selected] = fallback ?? "";
            selected = tiles.Count > 0 ? tiles[0] : null;
            Rebuild();
        }

        void Add(string tile)
        {
            if (tile == null || tiles.Count >= 16 || tiles.Contains(tile))
            {
                return;
            }
            int blight = tiles.IndexOf(GroundTextureCatalog.BlightId);
            if (blight >= 0)
            {
                tiles.Insert(blight, tile);
            }
            else
            {
                tiles.Add(tile);
            }
            selected = tile;
            Rebuild();
        }

        void RebuildRemoved()
        {
            ClearChildren(removedHost);
            if (removed.Count == 0)
            {
                return;
            }
            removedHost.AddChild(W.L("被移除的纹理", 12, UiTheme.HeaderText));
            foreach (string tile in removed)
            {
                var row = W.Row(6);
                row.AddChild(W.L($"{ShortTileLabel(tile)} →", 11, UiTheme.TextDim));
                var combo = W.Combo();
                int pick = 0;
                for (int index = 0; index < tiles.Count; index++)
                {
                    combo.AddItem(ShortTileLabel(tiles[index]));
                    if (string.Equals(tiles[index], replacements.GetValueOrDefault(tile), StringComparison.OrdinalIgnoreCase))
                    {
                        pick = index;
                    }
                }
                combo.Selected = pick;
                replacements[tile] = tiles.Count > 0 ? tiles[pick] : "";
                combo.ItemSelected += index =>
                {
                    if (index >= 0 && index < tiles.Count)
                    {
                        replacements[tile] = tiles[(int)index];
                    }
                };
                row.AddChild(combo);
                row.AddChild(W.Spacer());
                removedHost.AddChild(row);
            }
        }

        void RebuildAvailable()
        {
            ClearChildren(availableHost);
            char current = tilesetIndex < tilesets.Count ? tilesets[tilesetIndex].Letter : letter;
            int added = 0;
            foreach (string tile in GroundTextureCatalog.Tiles(current))
            {
                if (tiles.Contains(tile))
                {
                    continue;
                }
                Button b = TileIconButton(tile, 44, tile == available, () =>
                {
                    available = tile;
                    Add(tile);
                });
                availableHost.AddChild(b);
                added++;
            }
            if (added == 0)
            {
                availableHost.AddChild(W.Dim("该地形集没有更多可用纹理"));
            }
        }

        void Rebuild()
        {
            ClearChildren(currentHost);
            var grid = W.Grid(8, 4);
            foreach (string tile in tiles)
            {
                string captured = tile;
                grid.AddChild(TileIconButton(tile, 52, tile == selected, () =>
                {
                    selected = captured;
                    Rebuild();
                }));
            }
            currentHost.AddChild(grid);

            ClearChildren(ops);
            Button left = W.B("左移");
            left.Pressed += () => Move(-1);
            Button right = W.B("右移");
            right.Pressed += () => Move(1);
            Button remove = W.B("移除");
            remove.Disabled = selected == null || selected == GroundTextureCatalog.BlightId;
            remove.Pressed += Remove;
            ops.AddChild(left);
            ops.AddChild(right);
            ops.AddChild(remove);
            ops.AddChild(W.Dim(selected == null ? "未选中纹理" : $"已选：{GroundTextureCatalog.NameOf(selected)}"));

            RebuildRemoved();
            RebuildAvailable();
        }

        tilesetCombo.ItemSelected += index =>
        {
            tilesetIndex = (int)index;
            available = null;
            RebuildAvailable();
        };

        Rebuild();

        return new TilesetEditorView
        {
            Root = root,
            Commit = () =>
            {
                var oldToNew = new int[original.Length];
                for (int index = 0; index < original.Length; index++)
                {
                    int mapped = tiles.IndexOf(original[index]);
                    if (mapped < 0)
                    {
                        string replacement = replacements.GetValueOrDefault(original[index]);
                        mapped = string.IsNullOrEmpty(replacement) ? -1 : tiles.IndexOf(replacement);
                    }
                    oldToNew[index] = Math.Max(mapped, 0);
                }
                apply(tiles.ToArray(), oldToNew);
                return true;
            },
        };
    }

    public static Control TilePatherEditor(W3eTerrain terrain, TilePathingTable table)
    {
        var root = W.Col(6);
        root.CustomMinimumSize = new Vector2(620, 320);
        root.AddChild(W.Dim("设置每种地表纹理自带的寻路规则，对接下来该纹理的笔刷操作生效。"));

        string selected = terrain.GroundTextures.Count > 0 ? terrain.GroundTextures[0] : null;
        var row = W.Row(12);
        var left = W.Col(4);
        left.AddChild(W.L("地表纹理", 12, UiTheme.HeaderText));
        var grid = W.Grid(8, 4);
        left.AddChild(grid);
        row.AddChild(left);

        var right = W.Col(6);
        right.AddChild(W.L("寻路规则", 12, UiTheme.HeaderText));
        var unwalkable = W.Check("不可行走");
        var unflyable = W.Check("不可飞行");
        var unbuildable = W.Check("不可建造");
        var status = W.Dim("未选择纹理");
        right.AddChild(unwalkable);
        right.AddChild(unflyable);
        right.AddChild(unbuildable);
        right.AddChild(status);
        row.AddChild(right);
        row.AddChild(W.Spacer());
        root.AddChild(row);

        void Push()
        {
            if (selected == null)
            {
                return;
            }
            byte mask = 0;
            if (unwalkable.ButtonPressed)
            {
                mask |= W3mPathing.Unwalkable;
            }
            if (unflyable.ButtonPressed)
            {
                mask |= W3mPathing.Unflyable;
            }
            if (unbuildable.ButtonPressed)
            {
                mask |= W3mPathing.Unbuildable;
            }
            table.Set(selected, mask);
            status.Text = $"{GroundTextureCatalog.NameOf(selected)}：{MaskText(mask)}"
                + (table.IsCustom(selected) ? "（已自定义）" : "");
        }

        void Select(string tile)
        {
            selected = tile;
            byte mask = table.Mask(tile);
            unwalkable.SetPressedNoSignal((mask & W3mPathing.Unwalkable) != 0);
            unflyable.SetPressedNoSignal((mask & W3mPathing.Unflyable) != 0);
            unbuildable.SetPressedNoSignal((mask & W3mPathing.Unbuildable) != 0);
            status.Text = $"{GroundTextureCatalog.NameOf(tile)}：{MaskText(mask)}"
                + (table.IsCustom(tile) ? "（已自定义）" : "");
            RebuildGrid();
        }

        void RebuildGrid()
        {
            ClearChildren(grid);
            foreach (string tile in terrain.GroundTextures)
            {
                string captured = tile;
                grid.AddChild(TileIconButton(tile, 48, tile == selected, () => Select(captured)));
            }
        }

        unwalkable.Toggled += _ => Push();
        unflyable.Toggled += _ => Push();
        unbuildable.Toggled += _ => Push();

        RebuildGrid();
        if (selected != null)
        {
            Select(selected);
        }
        return root;
    }

    private static string MaskText(byte mask)
    {
        var parts = new List<string>();
        if ((mask & W3mPathing.Unwalkable) != 0)
        {
            parts.Add("不可走");
        }
        if ((mask & W3mPathing.Unflyable) != 0)
        {
            parts.Add("不可飞");
        }
        if ((mask & W3mPathing.Unbuildable) != 0)
        {
            parts.Add("不可建");
        }
        return parts.Count == 0 ? "全部可通行" : string.Join(" + ", parts);
    }

    public static Control HeightmapImport(W3eTerrain terrain, System.Action pick)
    {
        var root = W.Col(8);
        root.CustomMinimumSize = new Vector2(460, 140);
        root.AddChild(W.L("导入高度图", 13, UiTheme.HeaderText));
        root.AddChild(W.Dim("选择一张图片，分辨率为地图尺寸（当前地图的实际尺寸），将R通道映射为地形高度。"));
        root.AddChild(W.Dim($"当前地图尺寸：{terrain.Width} x {terrain.Height}（角点），高度范围 -16 ~ +16"));
        var button = W.B("选择图片");
        button.CustomMinimumSize = new Vector2(120, 28);
        button.Pressed += pick;
        root.AddChild(button);
        return root;
    }

    public static Control ObjectEditor(ObjectEditorController editor)
    {
        return ObjectEditorView.Build(editor);
    }

    public static Control Players()
    {
        var col = W.Col(8);
        col.CustomMinimumSize = new Vector2(720, 470);
        col.AddChild(Banner("玩家与队伍（Forces）在 0.6 里只有数据读写，没有编辑界面。这里按官方 WE 的「玩家属性」预排。"));
        var tree = W.MakeTree(4, "槽位", "控制者", "种族", "固定出生点");
        tree.CustomMinimumSize = new Vector2(0, 380);
        var r = tree.CreateItem();
        for (int i = 0; i < 12; i++)
        {
            var it = tree.CreateItem(r);
            it.SetText(0, $"玩家 {i + 1}");
            it.SetText(1, i == 0 ? "用户" : "计算机");
            it.SetText(2, "人类");
            it.SetText(3, i == 0 ? "是" : "否");
        }
        col.AddChild(tree);
        return col;
    }

    public static Control ModelPreview()
    {
        var col = W.Col(8);
        col.CustomMinimumSize = new Vector2(820, 560);
        col.AddChild(Banner("模型预览尚未实现。后续要解析 MDX 的 GEOS / MTLS / BONE / SEQS，直接在 Godot 里搭骨骼与材质。"));
        var preview = new PanelContainer { CustomMinimumSize = new Vector2(0, 360), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var sb = UiTheme.Box(Color.FromHtml("1b2026"), Color.FromHtml("3a3a3a"), 4);
        preview.AddThemeStyleboxOverride("panel", sb);
        var l = W.L("（模型预览占位）", 13, UiTheme.TextDim);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.VerticalAlignment = VerticalAlignment.Center;
        preview.AddChild(l);
        col.AddChild(preview);
        var seq = W.Row(6);
        seq.AddChild(W.L("序列", 12, UiTheme.TextDim));
        seq.AddChild(W.Combo("Stand", "Walk", "Attack", "Death"));
        seq.AddChild(W.Slider(0, 100, 1, 0));
        col.AddChild(seq);
        return col;
    }

    public static Control LayerTree(UnitEditController units, ViewportPanel view)
    {
        var col = W.Col(6);
        col.CustomMinimumSize = new Vector2(760, 560);
        MapDocument document = units?.Document;
        if (document?.Terrain == null)
        {
            col.AddChild(W.Dim("先打开一张地图才能看层级树"));
            return col;
        }

        var tree = W.MakeTree(3, "层级", "数量", "说明");
        tree.HideRoot = false;
        tree.CustomMinimumSize = new Vector2(0, 500);
        TreeItem root = tree.CreateItem();
        root.SetText(0, string.IsNullOrEmpty(document.MapName) ? Path.GetFileName(document.SourcePath) : document.MapName);
        root.SetText(2, document.SourcePath);

        W3eTerrain terrain = document.Terrain;
        float tileCount = Math.Max(0, terrain.Width - 1) * Math.Max(0, terrain.Height - 1);
        TreeItem terrainNode = tree.CreateItem(root);
        terrainNode.SetText(0, "地形");
        terrainNode.SetText(1, $"{tileCount:0}");
        terrainNode.SetText(2, $"{terrain.Width}x{terrain.Height} 角点，地表 {terrain.GroundTextures.Count} 种，悬崖 {terrain.CliffTextures.Count} 组");

        TreeItem unitsNode = tree.CreateItem(root);
        unitsNode.SetText(0, "单位");
        int unitCount = 0;
        var unitsByPlayer = new SortedDictionary<uint, List<UnitPlacement>>();
        var items = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int itemCount = 0;
        if (document.Units != null)
        {
            foreach (UnitPlacement entry in document.Units.Entries)
            {
                if (entry.IsItem)
                {
                    itemCount++;
                    items[entry.Id] = items.TryGetValue(entry.Id, out int seen) ? seen + 1 : 1;
                    continue;
                }
                if (entry.Id == "sloc")
                {
                    continue;
                }
                unitCount++;
                if (!unitsByPlayer.TryGetValue(entry.Player, out List<UnitPlacement> bucket))
                {
                    bucket = new List<UnitPlacement>();
                    unitsByPlayer[entry.Player] = bucket;
                }
                bucket.Add(entry);
            }
        }
        unitsNode.SetText(1, $"{unitCount}");
        unitsNode.SetText(2, $"按玩家分 {unitsByPlayer.Count} 组，双击条目可定位");
        foreach (KeyValuePair<uint, List<UnitPlacement>> pair in unitsByPlayer)
        {
            TreeItem playerNode = tree.CreateItem(unitsNode);
            playerNode.SetText(0, PlayerLabel(pair.Key));
            playerNode.SetText(1, $"{pair.Value.Count}");
            pair.Value.Sort((left, right) => string.CompareOrdinal(left.Id, right.Id));
            foreach (UnitPlacement entry in pair.Value)
            {
                float gridX = (entry.X - terrain.OffsetX) / MapWorldBuilder.CellSize;
                float gridY = (entry.Y - terrain.OffsetY) / MapWorldBuilder.CellSize;
                float degrees = entry.Angle * 180f / MathF.PI % 360f;
                if (degrees < 0f)
                {
                    degrees += 360f;
                }
                TreeItem item = tree.CreateItem(playerNode);
                item.SetText(0, $"{units.DisplayName(entry.Id)}（{entry.Id}）");
                item.SetText(2, $"格({gridX:0.0}, {gridY:0.0}) 朝向 {degrees:0}°");
                item.SetMetadata(0, new Vector2(gridX, gridY));
            }
        }

        TreeItem itemsNode = tree.CreateItem(root);
        itemsNode.SetText(0, "物品");
        itemsNode.SetText(1, $"{itemCount}");
        itemsNode.SetText(2, $"{items.Count} 种");

        TreeItem doodadsNode = tree.CreateItem(root);
        doodadsNode.SetText(0, "装饰物");
        int doodadCount = document.Doodads?.Entries.Count ?? 0;
        var doodads = new List<(string Id, int Count)>();
        if (document.Doodads != null)
        {
            var tally = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DoodadPlacement entry in document.Doodads.Entries)
            {
                tally[entry.Id] = tally.TryGetValue(entry.Id, out int seen) ? seen + 1 : 1;
            }
            foreach (KeyValuePair<string, int> pair in tally)
            {
                doodads.Add((pair.Key, pair.Value));
            }
            doodads.Sort((left, right) => right.Count.CompareTo(left.Count));
        }
        doodadsNode.SetText(1, $"{doodadCount}");
        doodadsNode.SetText(2, $"{doodads.Count} 种");
        foreach ((string id, int count) in doodads)
        {
            TreeItem item = tree.CreateItem(doodadsNode);
            item.SetText(0, id);
            item.SetText(1, $"{count}");
        }

        TreeItem pathingNode = tree.CreateItem(root);
        pathingNode.SetText(0, "寻路");
        if (document.Pathing == null)
        {
            pathingNode.SetText(2, "这张图没有 war3map.wpm");
        }
        else
        {
            pathingNode.SetText(1, $"{document.Pathing.Width}x{document.Pathing.Height}");
            pathingNode.SetText(2, "寻路格，四分之一格精度");
        }

        TreeItem objectsNode = tree.CreateItem(root);
        objectsNode.SetText(0, "对象数据");
        objectsNode.SetText(1, $"{document.ObjectData.Count}");
        objectsNode.SetText(2, "war3map.w3u / w3t / w3d / w3b / w3a / w3q");

        TreeItem importsNode = tree.CreateItem(root);
        importsNode.SetText(0, "导入");
        int importCount = document.Imports?.Entries.Count ?? 0;
        importsNode.SetText(1, $"{importCount}");
        importsNode.SetText(2, "war3map.imp");

        tree.ItemActivated += () =>
        {
            TreeItem selected = tree.GetSelected();
            if (selected == null || view == null)
            {
                return;
            }
            Variant meta = selected.GetMetadata(0);
            if (meta.VariantType != Variant.Type.Vector2)
            {
                return;
            }
            view.FocusOn(meta.AsVector2());
        };

        col.AddChild(tree);
        col.AddChild(W.Dim("双击单位条目把相机移到该单位"));
        return col;
    }

    private static string PlayerLabel(uint player)
    {
        return player switch
        {
            <= 11 => $"玩家 {player + 1}",
            24 => "中立敌对",
            27 => "中立被动",
            _ => $"玩家 {player}",
        };
    }
}
