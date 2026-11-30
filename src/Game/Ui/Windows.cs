using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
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
            Transient = modal,
            Exclusive = modal,
            AlwaysOnTop = !modal,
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
        public Action Apply;
    }

    public sealed class NewMapView
    {
        public Control Root;
        public Func<(string Name, int Width, int Height, char Tileset)> Value;
    }

    public static NewMapView NewMap()
    {
        var view = new NewMapView();
        var col = W.Col(8);
        col.CustomMinimumSize = new Vector2(420, 0);

        var nameEdit = W.Edit("地图名称", "未命名地图");
        var width = W.Spin(16, 480, 1, 64);
        var height = W.Spin(16, 480, 1, 64);
        var sizeRow = W.Row(6);
        sizeRow.AddChild(Field("宽（格）", width, 64));
        sizeRow.AddChild(Field("高（格）", height, 64));

        var tilesetCombo = W.Combo();
        var letters = new List<char>();
        foreach ((char letter, string label) in NewMapDefaults.Tilesets())
        {
            letters.Add(letter);
            tilesetCombo.AddItem(label);
            tilesetCombo.SetItemMetadata(tilesetCombo.ItemCount - 1, letter.ToString());
        }
        int defaultIndex = 0;
        for (int index = 0; index < letters.Count; index++)
        {
            if (letters[index] == 'L')
            {
                defaultIndex = index;
                break;
            }
        }
        tilesetCombo.Selected = defaultIndex;

        col.AddChild(Field("名称", nameEdit));
        col.AddChild(sizeRow);
        col.AddChild(Field("地形集", tilesetCombo));
        col.AddChild(W.Dim("新建地图会生成 war3map.w3e / w3i / wpm / doo；地表纹理和悬崖取所选地形集的默认集合。"));
        col.AddChild(W.Spacer());

        view.Root = col;
        view.Value = () =>
        {
            string name = nameEdit.Text.Trim();
            if (name.Length == 0)
            {
                name = "未命名地图";
            }
            char tileset = letters.Count > 0 ? letters[0] : 'L';
            if (tilesetCombo.Selected >= 0 && tilesetCombo.Selected < letters.Count)
            {
                tileset = letters[tilesetCombo.Selected];
            }
            return (name, Mathf.Clamp((int)width.Value, 16, 480), Mathf.Clamp((int)height.Value, 16, 480), tileset);
        };
        return view;
    }

    public static MapInfoView MapInfo(MapDocument document)
    {
        var view = new MapInfoView();
        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        tabs.CustomMinimumSize = new Vector2(680, 440);

        WtsDocument strings = ParseStrings(document);
        W3iInfo info = document?.Info;
        string Text(string reference) => W3iInfo.Resolve(reference, strings);

        var desc = W.Col(8);
        var nameEdit = W.Edit("", document == null ? "" : Text(info.NameRef));
        nameEdit.Editable = document != null;
        desc.AddChild(Field("地图名称", nameEdit));
        var suggestedEdit = W.Edit("", info == null ? "" : Text(info.PlayersRef));
        desc.AddChild(Field("建议玩家", suggestedEdit));
        var descBox = new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 110),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Text = info == null ? "" : Text(info.DescriptionRef),
        };
        descBox.AddThemeFontSizeOverride("font_size", 12);
        descBox.Editable = document != null;
        desc.AddChild(W.L("描述", 12, UiTheme.TextDim));
        desc.AddChild(descBox);
        var authorEdit = W.Edit("", info == null ? "" : Text(info.AuthorRef));
        authorEdit.Editable = document != null;
        desc.AddChild(Field("作者", authorEdit));
        var meta = W.Row(24);
        meta.AddChild(W.L($"地图版本：{info?.FormatVersion ?? 0}", 12, UiTheme.TextDim));
        meta.AddChild(W.L($"编辑器版本：{info?.EditorVersion ?? 0}", 12, UiTheme.TextDim));
        desc.AddChild(meta);
        tabs.AddChild(desc);
        tabs.SetTabTitle(0, "描述");

        var load = W.Col(8);
        var source = W.Combo("默认画面", "战役画面", "导入文件");
        var sourceIndex = 0;
        if (info != null && !string.IsNullOrEmpty(info.LoadingScreenModel))
        {
            sourceIndex = 2;
        }
        else if (info != null && info.CampaignBackground >= 0)
        {
            sourceIndex = 1;
        }
        source.Selected = sourceIndex;
        load.AddChild(Field("画面来源", source));

        var campaign = W.Combo();
        var campaignIndexes = new List<int>();
        campaignIndexes.Add(-1);
        campaign.AddItem("(无)");
        foreach (KeyValuePair<string, string> pair in War3Texts.Get("UIWorldEditData"))
        {
            if (!pair.Key.StartsWith("LoadingScreens.", StringComparison.OrdinalIgnoreCase)
                || pair.Key.EndsWith("NumScreens", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string tail = pair.Key["LoadingScreens.".Length..];
            if (!int.TryParse(tail, out int screenIndex))
            {
                continue;
            }
            string[] parts = pair.Value.Split(',');
            string label = ObjectFieldSchema.Localize(parts.Length > 1 ? parts[1].Trim() : pair.Value);
            campaignIndexes.Add(screenIndex);
            campaign.AddItem($"{screenIndex:00} {label}");
        }
        int selectedScreen = info == null ? -1 : info.CampaignBackground;
        for (int index = 0; index < campaignIndexes.Count; index++)
        {
            if (campaignIndexes[index] == selectedScreen)
            {
                campaign.Selected = index;
                break;
            }
        }
        load.AddChild(Field("战役画面", campaign));
        var modelEdit = W.Edit("war3map导入模型路径", info?.LoadingScreenModel ?? "");
        load.AddChild(Field("导入文件", modelEdit));
        var titleEdit = W.Edit("", info == null ? "" : Text(info.LoadingScreenTitle));
        var subtitleEdit = W.Edit("", info == null ? "" : Text(info.LoadingScreenSubtitle));
        var textBox = new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 80),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Text = info == null ? "" : Text(info.LoadingScreenText),
        };
        textBox.AddThemeFontSizeOverride("font_size", 12);
        load.AddChild(Field("标题", titleEdit));
        load.AddChild(Field("副标题", subtitleEdit));
        load.AddChild(W.L("载入文本", 12, UiTheme.TextDim));
        load.AddChild(textBox);
        var datasetCombo = W.Combo("标准", "资料片");
        datasetCombo.Selected = Math.Clamp(info?.GameDataSet ?? 0, 0, 1);
        load.AddChild(Field("数据集", datasetCombo));
        tabs.AddChild(load);
        tabs.SetTabTitle(1, "载入画面");

        var opts = W.Col(8);
        var flags = W.Col(2);
        var melee = W.Check("近战地图");
        var hideMinimap = W.Check("预览时隐藏小地图");
        var masked = W.Check("遮蔽区域半可见");
        var cliffWaves = W.Check("悬崖岸边显示水波");
        var rollingWaves = W.Check("缓坡显示水波");
        var itemClassification = W.Check("使用物品分类系统");
        var fixedPlayers = W.Check("固定玩家设置");
        flags.AddChild(melee);
        flags.AddChild(hideMinimap);
        flags.AddChild(masked);
        flags.AddChild(cliffWaves);
        flags.AddChild(rollingWaves);
        flags.AddChild(itemClassification);
        flags.AddChild(fixedPlayers);
        opts.AddChild(flags);

        bool HasFlag(int mask) => info != null && (info.Flags & mask) != 0;
        melee.ButtonPressed = HasFlag(W3iInfo.MeleeMapFlag);
        hideMinimap.ButtonPressed = HasFlag(W3iInfo.HideMinimapPreviewFlag);
        masked.ButtonPressed = HasFlag(W3iInfo.MaskedAreasPartiallyVisibleFlag);
        cliffWaves.ButtonPressed = HasFlag(W3iInfo.CliffShoreWavesFlag);
        rollingWaves.ButtonPressed = HasFlag(W3iInfo.RollingShoreWavesFlag);
        itemClassification.ButtonPressed = HasFlag(W3iInfo.ItemClassificationFlag);
        fixedPlayers.ButtonPressed = HasFlag(W3iInfo.FixedPlayerSettingsFlag);

        W3iEnvironment environment = info?.Environment ?? new W3iEnvironment();
        var fog = W.Col(6);
        var fogRow1 = W.Row(10);
        var fogStyle = W.Combo("无", "线性", "指数", "指数平方");
        fogStyle.Selected = Math.Clamp(environment.FogStyle, 0, 3);
        var fogColor = ColorPickerButtonFromBgra(environment.FogColorBgra);
        fogRow1.AddChild(Field("风格", fogStyle, 48));
        fogRow1.AddChild(Field("颜色", fogColor, 48));
        fog.AddChild(fogRow1);
        var fogRow2 = W.Row(10);
        var fogStart = W.Spin(-10000, 10000, 1, environment.FogHeightStart);
        var fogEnd = W.Spin(-10000, 10000, 1, environment.FogHeightEnd);
        var fogDensity = W.Spin(0, 1, 0.01, environment.FogDensity);
        fogRow2.AddChild(Field("Z 起点", fogStart, 56));
        fogRow2.AddChild(Field("Z 终点", fogEnd, 56));
        fogRow2.AddChild(Field("密度", fogDensity, 40));
        fog.AddChild(fogRow2);
        opts.AddChild(W.Group("地形雾", fog));

        var env = W.Col(6);
        var weatherCombo = W.Combo();
        var weatherIds = new List<string> { "" };
        weatherCombo.AddItem("无");
        SlkTable weatherTable = War3Tables.Get("TerrainArtWeather");
        if (weatherTable != null)
        {
            foreach (int row in weatherTable.DataRows)
            {
                string weatherId = (weatherTable.Get(row, "effectID") ?? "").Trim();
                if (weatherId.Length != 4)
                {
                    continue;
                }
                weatherIds.Add(weatherId);
                string label = ObjectFieldSchema.Localize(weatherTable.Get(row, "name") ?? weatherId);
                weatherCombo.AddItem(label.Length == 0 ? weatherId : label);
            }
        }
        int weatherIndex = weatherIds.FindIndex(id =>
            string.Equals(id, environment.GlobalWeather, StringComparison.OrdinalIgnoreCase));
        weatherCombo.Selected = Math.Max(0, weatherIndex);
        env.AddChild(Field("全局天气", weatherCombo));
        var soundEdit = W.Edit("环境音效 ID", environment.SoundEnvironment);
        env.AddChild(Field("声音环境", soundEdit));
        var lightEdit = W.Edit("地形集字母，留空=默认", environment.LightEnvTileset == '\0' ? "" : environment.LightEnvTileset.ToString());
        env.AddChild(Field("光照环境", lightEdit));
        var waterColor = ColorPickerButtonFromBgra(environment.WaterVertexColorBgra);
        env.AddChild(Field("水体着色", waterColor));
        opts.AddChild(W.Group("环境", env));
        opts.AddChild(W.Spacer());
        tabs.AddChild(opts);
        tabs.SetTabTitle(2, "选项");

        var size = W.Col(8);
        int mapTilesX = Math.Max(0, (document?.Terrain?.Width ?? 1) - 1);
        int mapTilesY = Math.Max(0, (document?.Terrain?.Height ?? 1) - 1);
        size.AddChild(W.Dim($"地图尺寸：{mapTilesX} × {mapTilesY}（地形尺寸修改不在本对话框）"));
        var grid = W.Grid(2, 8);
        int leftOffset = info == null ? 0 : info.CameraBoundsComplements[0];
        int rightOffset = info == null ? 0 : info.CameraBoundsComplements[1];
        int bottomOffset = info == null ? 0 : info.CameraBoundsComplements[2];
        int topOffset = info == null ? 0 : info.CameraBoundsComplements[3];
        SpinBox leftSpin = OffsetSpin("不可玩 左", leftOffset, mapTilesX);
        SpinBox rightSpin = OffsetSpin("不可玩 右", rightOffset, mapTilesX);
        SpinBox bottomSpin = OffsetSpin("不可玩 下", bottomOffset, mapTilesY);
        SpinBox topSpin = OffsetSpin("不可玩 上", topOffset, mapTilesY);
        grid.AddChild(W.L("左边界不可玩", 12, UiTheme.TextDim));
        grid.AddChild(leftSpin);
        grid.AddChild(W.L("右边界不可玩", 12, UiTheme.TextDim));
        grid.AddChild(rightSpin);
        grid.AddChild(W.L("下边界不可玩", 12, UiTheme.TextDim));
        grid.AddChild(bottomSpin);
        grid.AddChild(W.L("上边界不可玩", 12, UiTheme.TextDim));
        grid.AddChild(topSpin);
        size.AddChild(grid);
        var playableLabel = W.L("", 12, UiTheme.TextDim);
        void UpdatePlayableLabel()
        {
            int width = Math.Max(0, mapTilesX - (int)leftSpin.Value - (int)rightSpin.Value);
            int height = Math.Max(0, mapTilesY - (int)bottomSpin.Value - (int)topSpin.Value);
            playableLabel.Text = $"可玩区域：{width} × {height}";
        }
        leftSpin.ValueChanged += _ => UpdatePlayableLabel();
        rightSpin.ValueChanged += _ => UpdatePlayableLabel();
        bottomSpin.ValueChanged += _ => UpdatePlayableLabel();
        topSpin.ValueChanged += _ => UpdatePlayableLabel();
        UpdatePlayableLabel();
        size.AddChild(playableLabel);
        size.AddChild(W.Spacer());
        tabs.AddChild(size);
        tabs.SetTabTitle(3, "尺寸与边界");

        view.Root = tabs;
        view.Apply = () =>
        {
            if (document == null)
            {
                return;
            }
            document.SetInfoText(MapDocument.InfoText.Name, nameEdit.Text);
            document.SetInfoText(MapDocument.InfoText.SuggestedPlayers, suggestedEdit.Text);
            document.SetInfoText(MapDocument.InfoText.Description, descBox.Text);
            document.SetInfoText(MapDocument.InfoText.Author, authorEdit.Text);
            document.SetInfoText(MapDocument.InfoText.LoadingTitle, titleEdit.Text);
            document.SetInfoText(MapDocument.InfoText.LoadingSubtitle, subtitleEdit.Text);
            document.SetInfoText(MapDocument.InfoText.LoadingText, textBox.Text);
            document.SetLoadingScreenModel(source.Selected == 2 ? modelEdit.Text : "");

            int background = -1;
            if (source.Selected == 1 && campaign.Selected >= 0 && campaign.Selected < campaignIndexes.Count)
            {
                background = campaignIndexes[campaign.Selected];
            }
            document.SetCampaignBackground(source.Selected == 0 ? -1 : background);
            document.SetGameDataSet(datasetCombo.Selected);

            document.SetInfoFlag(W3iInfo.MeleeMapFlag, melee.ButtonPressed);
            document.SetInfoFlag(W3iInfo.HideMinimapPreviewFlag, hideMinimap.ButtonPressed);
            document.SetInfoFlag(W3iInfo.MaskedAreasPartiallyVisibleFlag, masked.ButtonPressed);
            document.SetInfoFlag(W3iInfo.CliffShoreWavesFlag, cliffWaves.ButtonPressed);
            document.SetInfoFlag(W3iInfo.RollingShoreWavesFlag, rollingWaves.ButtonPressed);
            document.SetInfoFlag(W3iInfo.ItemClassificationFlag, itemClassification.ButtonPressed);
            document.SetInfoFlag(W3iInfo.FixedPlayerSettingsFlag, fixedPlayers.ButtonPressed);

            string light = lightEdit.Text.Trim();
            document.SetInfoEnvironment(new W3iEnvironment
            {
                FogStyle = fogStyle.Selected,
                FogHeightStart = (float)fogStart.Value,
                FogHeightEnd = (float)fogEnd.Value,
                FogDensity = (float)fogDensity.Value,
                FogColorBgra = BgraFromColor(fogColor.Color),
                GlobalWeather = weatherIds.Count == 0 ? "" : weatherIds[Math.Clamp(weatherCombo.Selected, 0, weatherIds.Count - 1)],
                SoundEnvironment = soundEdit.Text.Trim(),
                LightEnvTileset = light.Length > 0 ? light[0] : '\0',
                WaterVertexColorBgra = BgraFromColor(waterColor.Color),
            });

            document.SetPlayableArea((int)leftSpin.Value, (int)rightSpin.Value,
                (int)bottomSpin.Value, (int)topSpin.Value);
        };
        return view;
    }

    private static SpinBox OffsetSpin(string label, int value, int mapTiles)
    {
        SpinBox spin = W.Spin(0, Math.Max(0, mapTiles), 1, value);
        spin.TooltipText = label;
        return spin;
    }

    private static WtsDocument ParseStrings(MapDocument document)
    {
        byte[] data = document?.Find("war3map.wts");
        if (data == null)
        {
            return null;
        }
        try
        {
            return WtsDocument.Parse(data);
        }
        catch
        {
            return null;
        }
    }

    private static ColorPickerButton ColorPickerButtonFromBgra(byte[] bgra)
    {
        var button = new ColorPickerButton
        {
            CustomMinimumSize = new Vector2(84, 26),
            EditAlpha = false,
        };
        byte[] bytes = bgra ?? new byte[4];
        button.Color = new Color(
            (bytes.Length > 2 ? bytes[2] : (byte)0) / 255f,
            (bytes.Length > 1 ? bytes[1] : (byte)0) / 255f,
            bytes.Length > 0 ? bytes[0] / 255f : 0f);
        return button;
    }

    private static byte[] BgraFromColor(Color color)
    {
        return new[]
        {
            (byte)Math.Clamp(Math.Round(color.B * 255f), 0, 255),
            (byte)Math.Clamp(Math.Round(color.G * 255f), 0, 255),
            (byte)Math.Clamp(Math.Round(color.R * 255f), 0, 255),
            (byte)255,
        };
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

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var grid = W.Grid(2, 6);
        grid.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var pads = new List<(EditorAction Action, ShortcutPad Pad)>();

        foreach (EditorAction action in EditorHotkeys.Actions)
        {
            grid.AddChild(W.L(EditorHotkeys.Label(action), 12, UiTheme.TextDim));
            var row = W.Row(4);
            EditorAction captured = action;
            var pad = new ShortcutPad(
                () => EditorHotkeys.Get(captured),
                key => EditorHotkeys.Set(captured, key));
            pad.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            if (action == EditorAction.Undo)
            {
                Windows.UndoPad = pad;
            }
            var clear = W.B("清除");
            clear.CustomMinimumSize = new Vector2(52, 26);
            clear.Pressed += pad.ClearBinding;
            var resetOne = W.B("默认");
            resetOne.CustomMinimumSize = new Vector2(52, 26);
            resetOne.Pressed += () =>
            {
                EditorHotkeys.ResetDefault(captured);
                pad.Refresh();
            };
            row.AddChild(pad);
            row.AddChild(clear);
            row.AddChild(resetOne);
            grid.AddChild(row);
            pads.Add((action, pad));
        }

        scroll.AddChild(grid);
        col.AddChild(scroll);

        var buttons = W.Row(6);
        var resetAll = W.B("恢复全部默认");
        resetAll.Pressed += () =>
        {
            EditorHotkeys.ResetDefaults();
            foreach ((EditorAction _, ShortcutPad pad) in pads)
            {
                pad.Refresh();
            }
        };
        buttons.AddChild(resetAll);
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

    public static Control Players(MapDocument document)
    {
        if (document == null)
        {
            var empty = W.Col(6);
            empty.AddChild(W.Dim("先打开一张地图才能编辑玩家与队伍"));
            return empty;
        }

        document.EnsureInfo();
        WtsDocument strings = ParseStrings(document);
        string ResolveText(string reference) => W3iInfo.Resolve(reference, strings);
        var root = W.Row(0);
        root.CustomMinimumSize = new Vector2(840, 500);

        var left = W.Col(6);
        left.CustomMinimumSize = new Vector2(420, 0);
        left.AddChild(W.L("玩家", 13, UiTheme.HeaderText));
        var playerTree = W.MakeTree(5, "槽位", "名称", "控制者", "种族", "固定出生点");
        playerTree.CustomMinimumSize = new Vector2(0, 240);
        left.AddChild(playerTree);
        var forceTitle = W.Row(8);
        forceTitle.AddChild(W.L("队伍", 13, UiTheme.HeaderText));
        var addForce = W.B("新增队伍", "new32x32");
        var removeForce = W.B("删除队伍", "exit32x32");
        forceTitle.AddChild(W.Spacer());
        forceTitle.AddChild(addForce);
        forceTitle.AddChild(removeForce);
        left.AddChild(forceTitle);
        var forceTree = W.MakeTree(3, "队伍", "玩家", "规则");
        forceTree.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        left.AddChild(forceTree);
        root.AddChild(left);

        var right = W.Col(6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var playerBody = W.Col(4);
        var playerName = W.Edit("玩家名");
        var playerController = W.Combo("用户", "电脑", "中立敌对", "可救援");
        var playerRace = W.Combo("随机", "人类", "兽族", "亡灵", "暗夜精灵");
        var playerFixed = W.Check("固定出生点");
        var playerStartX = W.Spin(-100000, 100000, 32, 0);
        var playerStartY = W.Spin(-100000, 100000, 32, 0);
        var playerStartRow = W.Row(6);
        playerStartRow.AddChild(Field("起点 X", playerStartX, 44));
        playerStartRow.AddChild(Field("起点 Y", playerStartY, 44));
        playerBody.AddChild(Field("名称", playerName));
        playerBody.AddChild(Field("控制者", playerController));
        playerBody.AddChild(Field("种族", playerRace));
        playerBody.AddChild(playerFixed);
        playerBody.AddChild(playerStartRow);
        right.AddChild(W.Group("玩家属性", playerBody));

        var forceBody = W.Col(4);
        var forceName = W.Edit("队伍名称");
        var forceRules = W.Row(10);
        var allied = W.Check("结盟");
        var alliedVictory = W.Check("结盟胜利");
        var sharedVision = W.Check("共享视野");
        var sharedControl = W.Check("共享单位控制");
        var sharedAdvanced = W.Check("共享高级单位控制");
        forceRules.AddChild(allied);
        forceRules.AddChild(alliedVictory);
        forceRules.AddChild(sharedVision);
        forceRules.AddChild(sharedControl);
        forceRules.AddChild(sharedAdvanced);
        var slotGrid = W.Grid(6, 4);
        var slotChecks = new CheckBox[12];
        for (int slot = 0; slot < slotChecks.Length; slot++)
        {
            slotChecks[slot] = W.Check($"玩家 {slot + 1}");
            slotGrid.AddChild(slotChecks[slot]);
        }
        forceBody.AddChild(Field("名称", forceName));
        forceBody.AddChild(forceRules);
        forceBody.AddChild(W.L("成员", 12, UiTheme.TextDim));
        forceBody.AddChild(slotGrid);
        right.AddChild(W.Group("队伍属性", forceBody));
        right.AddChild(W.Spacer());
        root.AddChild(right);

        bool loading = false;
        int playerIndex = -1;
        int forceIndex = -1;

        string ControllerLabel(int controller) => controller switch
        {
            1 => "用户",
            2 => "电脑",
            3 => "中立敌对",
            4 => "可救援",
            _ => $"控制者 {controller}",
        };

        string RaceLabel(int race) => race switch
        {
            0 => "随机",
            1 => "人类",
            2 => "兽族",
            3 => "亡灵",
            4 => "暗夜精灵",
            _ => $"种族 {race}",
        };

        void RefreshPlayers()
        {
            loading = true;
            playerTree.Clear();
            TreeItem treeRoot = playerTree.CreateItem();
            TreeItem restore = null;
            IReadOnlyList<W3iPlayer> players = document.Info.Players;
            for (int index = 0; index < players.Count; index++)
            {
                W3iPlayer player = players[index];
                TreeItem item = playerTree.CreateItem(treeRoot);
                item.SetText(0, $"玩家 {player.Id + 1}");
                item.SetText(1, string.IsNullOrEmpty(player.Name) ? "(未设置)" : ResolveText(player.Name));
                item.SetText(2, ControllerLabel(player.Controller));
                item.SetText(3, RaceLabel(player.Race));
                item.SetText(4, player.FixedStartPosition ? "是" : "否");
                item.SetMetadata(0, index);
                if (index == playerIndex)
                {
                    restore = item;
                }
            }
            loading = false;
            if (restore != null)
            {
                restore.Select(0);
            }
        }

        void RefreshForces()
        {
            loading = true;
            forceTree.Clear();
            TreeItem treeRoot = forceTree.CreateItem();
            TreeItem restore = null;
            IReadOnlyList<W3iForce> forces = document.Info.Forces;
            for (int index = 0; index < forces.Count; index++)
            {
                W3iForce force = forces[index];
                TreeItem item = forceTree.CreateItem(treeRoot);
                item.SetText(0, string.IsNullOrEmpty(force.Name) ? $"队伍 {index + 1}" : ResolveText(force.Name));
                var members = new List<string>();
                for (int slot = 0; slot < 12; slot++)
                {
                    if (force.ContainsPlayer(slot))
                    {
                        members.Add((slot + 1).ToString());
                    }
                }
                item.SetText(1, members.Count == 0 ? "(空)" : string.Join(",", members));
                var rules = new List<string>();
                if ((force.Flags & W3iForce.AlliedFlag) != 0) rules.Add("结盟");
                if ((force.Flags & W3iForce.AlliedVictoryFlag) != 0) rules.Add("结盟胜利");
                if ((force.Flags & W3iForce.SharedVisionFlag) != 0) rules.Add("共享视野");
                if ((force.Flags & W3iForce.SharedControlFlag) != 0) rules.Add("共享单位");
                if ((force.Flags & W3iForce.SharedAdvancedControlFlag) != 0) rules.Add("共享高级单位");
                item.SetText(2, rules.Count == 0 ? "" : string.Join(" / ", rules));
                item.SetMetadata(0, index);
                if (index == forceIndex)
                {
                    restore = item;
                }
            }
            loading = false;
            if (restore != null)
            {
                restore.Select(0);
            }
        }

        playerTree.ItemSelected += () =>
        {
            if (loading)
            {
                return;
            }
            TreeItem item = playerTree.GetSelected();
            if (item == null)
            {
                return;
            }
            playerIndex = item.GetMetadata(0).AsInt32();
            LoadPlayer(playerIndex);
        };

        forceTree.ItemSelected += () =>
        {
            if (loading)
            {
                return;
            }
            TreeItem item = forceTree.GetSelected();
            if (item == null)
            {
                return;
            }
            forceIndex = item.GetMetadata(0).AsInt32();
            LoadForce(forceIndex);
        };

        addForce.Pressed += () =>
        {
            var forces = new List<W3iForce>(document.Info.Forces);
            forces.Add(new W3iForce(0, 0, $"队伍 {forces.Count + 1}"));
            document.SetForces(forces);
            forceIndex = forces.Count - 1;
            RefreshForces();
            LoadForce(forceIndex);
        };

        removeForce.Pressed += () =>
        {
            var forces = new List<W3iForce>(document.Info.Forces);
            if (forceIndex < 0 || forceIndex >= forces.Count)
            {
                return;
            }
            forces.RemoveAt(forceIndex);
            document.SetForces(forces);
            forceIndex = -1;
            RefreshForces();
            LoadForce(-1);
        };

        void LoadPlayer(int index)
        {
            loading = true;
            bool has = index >= 0 && index < document.Info.Players.Count;
            playerName.Editable = has;
            playerController.Disabled = !has;
            playerRace.Disabled = !has;
            playerFixed.Disabled = !has;
            playerStartX.Editable = has;
            playerStartY.Editable = has;
            if (has)
            {
                W3iPlayer player = document.Info.Players[index];
                playerName.Text = ResolveText(player.Name);
                playerController.Selected = Math.Clamp(player.Controller - 1, 0, 3);
                playerRace.Selected = Math.Clamp(player.Race, 0, 4);
                playerFixed.ButtonPressed = player.FixedStartPosition;
                playerStartX.Value = player.StartX;
                playerStartY.Value = player.StartY;
            }
            loading = false;
        }

        void LoadForce(int index)
        {
            loading = true;
            bool has = index >= 0 && index < document.Info.Forces.Count;
            forceName.Editable = has;
            allied.Disabled = !has;
            alliedVictory.Disabled = !has;
            sharedVision.Disabled = !has;
            sharedControl.Disabled = !has;
            sharedAdvanced.Disabled = !has;
            foreach (CheckBox slotCheck in slotChecks)
            {
                slotCheck.Disabled = !has;
            }
            if (has)
            {
                W3iForce force = document.Info.Forces[index];
                forceName.Text = ResolveText(force.Name);
                allied.ButtonPressed = (force.Flags & W3iForce.AlliedFlag) != 0;
                alliedVictory.ButtonPressed = (force.Flags & W3iForce.AlliedVictoryFlag) != 0;
                sharedVision.ButtonPressed = (force.Flags & W3iForce.SharedVisionFlag) != 0;
                sharedControl.ButtonPressed = (force.Flags & W3iForce.SharedControlFlag) != 0;
                sharedAdvanced.ButtonPressed = (force.Flags & W3iForce.SharedAdvancedControlFlag) != 0;
                for (int slot = 0; slot < slotChecks.Length; slot++)
                {
                    slotChecks[slot].ButtonPressed = force.ContainsPlayer(slot);
                }
            }
            loading = false;
        }

        void CommitPlayer()
        {
            if (loading || playerIndex < 0 || playerIndex >= document.Info.Players.Count)
            {
                return;
            }
            W3iPlayer player = document.Info.Players[playerIndex];
            var players = new List<W3iPlayer>(document.Info.Players);
            string submittedName = playerName.Text;
            string nameValue = string.Equals(submittedName, ResolveText(player.Name), StringComparison.Ordinal)
                ? player.Name
                : submittedName;
            players[playerIndex] = new W3iPlayer(
                player.Id,
                Math.Clamp(playerController.Selected + 1, 1, 4),
                Math.Max(0, playerRace.Selected),
                playerFixed.ButtonPressed ? W3iPlayer.FixedStartPositionFlag : 0,
                nameValue,
                (float)playerStartX.Value,
                (float)playerStartY.Value,
                player.AllyLow,
                player.AllyHigh,
                player.EnemyLow,
                player.EnemyHigh);
            document.SetPlayers(players);
            RefreshPlayers();
        }

        void CommitForce()
        {
            if (loading || forceIndex < 0 || forceIndex >= document.Info.Forces.Count)
            {
                return;
            }
            uint mask = 0;
            for (int slot = 0; slot < slotChecks.Length; slot++)
            {
                if (slotChecks[slot].ButtonPressed)
                {
                    mask |= 1u << slot;
                }
            }
            int flags = 0;
            if (allied.ButtonPressed) flags |= W3iForce.AlliedFlag;
            if (alliedVictory.ButtonPressed) flags |= W3iForce.AlliedVictoryFlag;
            if (sharedVision.ButtonPressed) flags |= W3iForce.SharedVisionFlag;
            if (sharedControl.ButtonPressed) flags |= W3iForce.SharedControlFlag;
            if (sharedAdvanced.ButtonPressed) flags |= W3iForce.SharedAdvancedControlFlag;
            var forces = new List<W3iForce>(document.Info.Forces);
            W3iForce original = document.Info.Forces[forceIndex];
            string submittedName = forceName.Text;
            string nameValue = string.Equals(submittedName, ResolveText(original.Name), StringComparison.Ordinal)
                ? original.Name
                : submittedName;
            forces[forceIndex] = new W3iForce(flags, mask, nameValue);
            document.SetForces(forces);
            RefreshForces();
        }

        playerName.TextChanged += _ => CommitPlayer();
        playerController.ItemSelected += _ => CommitPlayer();
        playerRace.ItemSelected += _ => CommitPlayer();
        playerFixed.Toggled += _ => CommitPlayer();
        playerStartX.ValueChanged += _ => CommitPlayer();
        playerStartY.ValueChanged += _ => CommitPlayer();
        forceName.TextChanged += _ => CommitForce();
        allied.Toggled += _ => CommitForce();
        alliedVictory.Toggled += _ => CommitForce();
        sharedVision.Toggled += _ => CommitForce();
        sharedControl.Toggled += _ => CommitForce();
        sharedAdvanced.Toggled += _ => CommitForce();
        foreach (CheckBox slotCheck in slotChecks)
        {
            slotCheck.Toggled += _ => CommitForce();
        }

        RefreshPlayers();
        RefreshForces();
        if (document.Info.Players.Count > 0)
        {
            playerIndex = 0;
            RefreshPlayers();
            LoadPlayer(0);
        }
        if (document.Info.Forces.Count > 0)
        {
            forceIndex = 0;
            RefreshForces();
            LoadForce(0);
        }
        return root;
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

    public static Control LayerTree(UnitEditController units, DoodadEditController doodads, ViewportPanel view)
    {
        var col = W.Col(6);
        col.CustomMinimumSize = new Vector2(760, 560);
        MapDocument document = units?.Document ?? doodads?.Document;
        if (document?.Terrain == null)
        {
            col.AddChild(W.Dim("先打开一张地图才能看层级树"));
            return col;
        }

        W3eTerrain terrain = document.Terrain;
        var tree = W.MakeTree(1, "目标");
        tree.HideRoot = true;
        tree.CustomMinimumSize = new Vector2(0, 520);
        col.AddChild(tree);
        col.AddChild(W.Dim("单击选中场景中的目标，双击把相机移到目标位置"));

        var targets = new List<object>();
        var itemNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ItemPaletteRow row in ItemPaletteData.Rows())
        {
            itemNames[row.Id] = row.Name;
        }
        bool refreshScheduled = false;

        void ScheduleRefresh()
        {
            if (refreshScheduled)
            {
                return;
            }
            SceneTree treeRoot = tree.GetTree();
            if (treeRoot == null)
            {
                return;
            }
            refreshScheduled = true;
            treeRoot.CreateTimer(0.15).Timeout += () =>
            {
                refreshScheduled = false;
                if (GodotObject.IsInstanceValid(tree))
                {
                    BuildTree();
                }
            };
        }

        string ItemName(string id)
        {
            return itemNames.TryGetValue(id, out string name) && !string.IsNullOrWhiteSpace(name) ? name : id;
        }

        string DoodadName(string id)
        {
            return DoodadPaletteData.DisplayName(id, DoodadMeshLibrary.Describe(id));
        }

        float GridX(float value) => (value - terrain.OffsetX) / MapWorldBuilder.CellSize;
        float GridY(float value) => (value - terrain.OffsetY) / MapWorldBuilder.CellSize;

        static float Degrees(float radians)
        {
            float degrees = radians * 180f / MathF.PI % 360f;
            return degrees < 0f ? degrees + 360f : degrees;
        }

        TreeItem AddLeaf(TreeItem parent, object target, float gridX, float gridY, float radians)
        {
            TreeItem item = tree.CreateItem(parent);
            item.SetText(0, $"({gridX:0.0}, {gridY:0.0}) - {Degrees(radians):0}°");
            targets.Add(target);
            item.SetMetadata(0, targets.Count - 1);
            return item;
        }

        TreeItem FindByMeta(TreeItem node, int index)
        {
            if (node == null)
            {
                return null;
            }
            Variant meta = node.GetMetadata(0);
            if (meta.VariantType == Variant.Type.Int && meta.AsInt32() == index)
            {
                return node;
            }
            foreach (TreeItem child in node.GetChildren())
            {
                TreeItem found = FindByMeta(child, index);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        void HighlightSelection()
        {
            object current = null;
            if (units != null && units.Selection.Count > 0)
            {
                current = units.Selection[0];
            }
            else if (doodads != null && doodads.Selection.Count > 0)
            {
                current = doodads.Selection[0];
            }
            if (current == null)
            {
                return;
            }
            int index = targets.IndexOf(current);
            if (index < 0)
            {
                return;
            }
            TreeItem found = FindByMeta(tree.GetRoot(), index);
            if (found != null)
            {
                found.Select(0);
                tree.ScrollToItem(found);
            }
        }

        void BuildTree()
        {
            tree.Clear();
            targets.Clear();
            TreeItem root = tree.CreateItem();

            var unitsByPlayer = new SortedDictionary<uint, Dictionary<string, List<UnitPlacement>>>();
            var itemsByType = new Dictionary<string, List<UnitPlacement>>(StringComparer.OrdinalIgnoreCase);
            int unitCount = 0;
            int itemCount = 0;
            if (document.Units != null)
            {
                foreach (UnitPlacement entry in document.Units.Entries)
                {
                    if (entry.IsItem)
                    {
                        itemCount++;
                        string itemType = ItemName(entry.Id);
                        if (!itemsByType.TryGetValue(itemType, out List<UnitPlacement> itemList))
                        {
                            itemList = new List<UnitPlacement>();
                            itemsByType[itemType] = itemList;
                        }
                        itemList.Add(entry);
                        continue;
                    }
                    if (entry.Id == "sloc")
                    {
                        continue;
                    }
                    unitCount++;
                    if (!unitsByPlayer.TryGetValue(entry.Player, out Dictionary<string, List<UnitPlacement>> byType))
                    {
                        byType = new Dictionary<string, List<UnitPlacement>>(StringComparer.OrdinalIgnoreCase);
                        unitsByPlayer[entry.Player] = byType;
                    }
                    string typeName = units.DisplayName(entry.Id);
                    if (!byType.TryGetValue(typeName, out List<UnitPlacement> list))
                    {
                        list = new List<UnitPlacement>();
                        byType[typeName] = list;
                    }
                    list.Add(entry);
                }
            }

            if (unitCount > 0)
            {
                TreeItem unitsNode = tree.CreateItem(root);
                unitsNode.SetText(0, $"单位({unitCount})");
                unitsNode.SetSelectable(0, false);
                foreach (KeyValuePair<uint, Dictionary<string, List<UnitPlacement>>> player in unitsByPlayer)
                {
                    int playerCount = 0;
                    foreach (List<UnitPlacement> list in player.Value.Values)
                    {
                        playerCount += list.Count;
                    }
                    TreeItem playerNode = tree.CreateItem(unitsNode);
                    playerNode.SetText(0, $"{PlayerLabel(player.Key)}({playerCount})");
                    playerNode.SetSelectable(0, false);
                    foreach (KeyValuePair<string, List<UnitPlacement>> type in player.Value)
                    {
                        List<UnitPlacement> list = type.Value;
                        TreeItem typeNode = tree.CreateItem(playerNode);
                        typeNode.SetText(0, $"{type.Key}({list.Count})");
                        typeNode.SetSelectable(0, false);
                        list.Sort((left, right) => GridX(left.X).CompareTo(GridX(right.X)));
                        foreach (UnitPlacement entry in list)
                        {
                            AddLeaf(typeNode, entry, GridX(entry.X), GridY(entry.Y), entry.Angle);
                        }
                    }
                }
            }

            if (itemCount > 0)
            {
                TreeItem itemsNode = tree.CreateItem(root);
                itemsNode.SetText(0, $"物品({itemCount})");
                itemsNode.SetSelectable(0, false);
                foreach (KeyValuePair<string, List<UnitPlacement>> type in itemsByType)
                {
                    List<UnitPlacement> list = type.Value;
                    TreeItem typeNode = tree.CreateItem(itemsNode);
                    typeNode.SetText(0, $"{type.Key}({list.Count})");
                    typeNode.SetSelectable(0, false);
                    foreach (UnitPlacement entry in list)
                    {
                        AddLeaf(typeNode, entry, GridX(entry.X), GridY(entry.Y), entry.Angle);
                    }
                }
            }

            if (document.Doodads != null && document.Doodads.Entries.Count > 0)
            {
                var byType = new Dictionary<string, List<DoodadPlacement>>(StringComparer.OrdinalIgnoreCase);
                int doodadCount = 0;
                foreach (DoodadPlacement entry in document.Doodads.Entries)
                {
                    if (entry.Hidden || entry.Dead)
                    {
                        continue;
                    }
                    doodadCount++;
                    string typeName = DoodadName(entry.Id);
                    if (!byType.TryGetValue(typeName, out List<DoodadPlacement> list))
                    {
                        list = new List<DoodadPlacement>();
                        byType[typeName] = list;
                    }
                    list.Add(entry);
                }
                if (doodadCount > 0)
                {
                    TreeItem doodadsNode = tree.CreateItem(root);
                    doodadsNode.SetText(0, $"装饰物({doodadCount})");
                    doodadsNode.SetSelectable(0, false);
                    foreach (KeyValuePair<string, List<DoodadPlacement>> type in byType)
                    {
                        List<DoodadPlacement> list = type.Value;
                        TreeItem typeNode = tree.CreateItem(doodadsNode);
                        typeNode.SetText(0, $"{type.Key}({list.Count})");
                        typeNode.SetSelectable(0, false);
                        foreach (DoodadPlacement entry in list)
                        {
                            AddLeaf(typeNode, entry, GridX(entry.X), GridY(entry.Y), entry.Angle);
                        }
                    }
                }
            }

            HighlightSelection();
        }

        object TargetOf(TreeItem item)
        {
            if (item == null)
            {
                return null;
            }
            Variant meta = item.GetMetadata(0);
            if (meta.VariantType != Variant.Type.Int)
            {
                return null;
            }
            int index = meta.AsInt32();
            return index >= 0 && index < targets.Count ? targets[index] : null;
        }

        tree.ItemSelected += () =>
        {
            object target = TargetOf(tree.GetSelected());
            if (target is UnitPlacement unit)
            {
                units?.SelectEntries(new[] { unit });
            }
            else if (target is DoodadPlacement doodad)
            {
                doodads?.SelectOnly(new[] { doodad });
            }
        };

        tree.ItemActivated += () =>
        {
            TreeItem item = tree.GetSelected();
            object target = TargetOf(item);
            if (view == null || target == null)
            {
                return;
            }
            if (target is UnitPlacement unit)
            {
                view.FocusOn(new Vector2(GridX(unit.X), GridY(unit.Y)));
            }
            else if (target is DoodadPlacement doodad)
            {
                view.FocusOn(new Vector2(GridX(doodad.X), GridY(doodad.Y)));
            }
        };

        if (units != null)
        {
            units.Changed += ScheduleRefresh;
        }
        if (doodads != null)
        {
            doodads.Changed += ScheduleRefresh;
            doodads.SelectionChanged += ScheduleRefresh;
        }
        tree.TreeExiting += () =>
        {
            if (units != null)
            {
                units.Changed -= ScheduleRefresh;
            }
            if (doodads != null)
            {
                doodads.Changed -= ScheduleRefresh;
                doodads.SelectionChanged -= ScheduleRefresh;
            }
        };

        BuildTree();
        return col;
    }

    private static string PlayerLabel(uint player)
    {
        return player switch
        {
            <= 11 => $"玩家 {player + 1}",
            24 => "中立敌对",
            27 => "中立无敌意",
            _ => $"玩家 {player}",
        };
    }
}
