using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Edit;
using WorldEdit.World;

namespace WorldEdit;

public static class Palettes
{

    private static Button IconButton(string terrainIcon, string tip, bool toggle = true, int size = 48)
    {
        var b = new Button
        {
            Icon = W.TerrainIcon(terrainIcon),
            TooltipText = tip,
            ToggleMode = toggle,
            FocusMode = Control.FocusModeEnum.None,
            ExpandIcon = false,
            CustomMinimumSize = new Vector2(size, size),
        };
        b.AddThemeConstantOverride("icon_max_width", size - 6);
        return b;
    }

    private static void Exclusive(params Button[] buttons)
    {
        foreach (var b in buttons)
        {
            var self = b;
            self.Pressed += () =>
            {
                self.ButtonPressed = true;
                foreach (var other in buttons)
                {
                    if (other != self)
                    {
                        other.ButtonPressed = false;
                    }
                }
            };
        }
    }

    private static Control Header(string subtitle)
    {
        var l = W.Dim(subtitle);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    public static Control BuildTerrain(TerrainEditController editor)
    {
        var root = W.Col(3);
        TerrainBrushSettings settings = editor?.Settings;
        bool hasMap = editor?.Terrain != null;
        bool syncingChecks = false;

        var textureCheck = W.Check("纹理", settings?.ApplyTexture ?? true);
        root.AddChild(textureCheck);

        var texRow = W.Row(4);
        var texGrid = W.Grid(4, 3);
        var groundButtons = new System.Collections.Generic.List<Button>();
        var groundIds = new System.Collections.Generic.List<string>();
        if (hasMap)
        {
            int count = Mathf.Min(16, editor.Terrain.GroundTextures.Count);
            for (int i = 0; i < count; i++)
            {
                string tileId = editor.Terrain.GroundTextures[i];
                var swatch = W.TextureSwatch(GroundThumbnail(tileId),
                    $"地面纹理：{TerrainTextureLoader.NameFor(tileId)}");
                swatch.ButtonPressed = settings.GroundTileId == tileId && !settings.ApplyBlight;
                groundButtons.Add(swatch);
                groundIds.Add(tileId);
                texGrid.AddChild(swatch);
            }
        }
        if (groundButtons.Count == 0)
        {
            texGrid.AddChild(W.L(hasMap ? "无地表纹理" : "请先打开地图", 11, UiTheme.TextDim));
        }
        texRow.AddChild(texGrid);

        var texSide = W.Col(3);
        var blight = new Button
        {
            Icon = W.Icon("water32x32"),
            TooltipText = "疫病地表",
            ToggleMode = true,
            ButtonPressed = settings?.ApplyBlight ?? false,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(48, 48),
        };
        blight.AddThemeConstantOverride("icon_max_width", 40);
        var addBoundary = IconButton("boundary_place", "放置地图边界", false);
        var removeBoundary = IconButton("boundary_remove", "移除地图边界", false);
        texSide.AddChild(blight);
        texSide.AddChild(addBoundary);
        texSide.AddChild(removeBoundary);
        texRow.AddChild(texSide);
        texRow.AddChild(W.Spacer());
        root.AddChild(texRow);

        var cliffCheck = W.Check("悬崖", settings?.ApplyCliff ?? false);
        var deformCheck = W.Check("形变", settings?.ApplyHeight ?? false);
        root.AddChild(cliffCheck);

        var cliffOps = W.Row(3);
        var lower2 = IconButton("lower2", "悬崖下降两级");
        var lower1 = IconButton("lower1", "悬崖下降一级");
        var level = IconButton("level", "压平");
        var raise1 = IconButton("raise1", "悬崖上升一级");
        var raise2 = IconButton("raise2", "悬崖上升两级");
        cliffOps.AddChild(lower2);
        cliffOps.AddChild(lower1);
        cliffOps.AddChild(level);
        cliffOps.AddChild(raise1);
        cliffOps.AddChild(raise2);
        root.AddChild(cliffOps);

        var waterOps = W.Row(3);
        var deepWater = IconButton("deep_water", "深水悬崖");
        var shallowWater = IconButton("shallow_water", "浅水悬崖");
        var ramp = IconButton("ramp", "生成坡道");
        waterOps.AddChild(deepWater);
        waterOps.AddChild(shallowWater);
        waterOps.AddChild(ramp);
        waterOps.AddChild(W.Spacer());
        root.AddChild(waterOps);

        var cliffTypes = W.Grid(4, 3);
        var cliffButtons = new System.Collections.Generic.List<Button>();
        if (hasMap)
        {
            for (int i = 0; i < editor.Terrain.CliffTextures.Count; i++)
            {
                int index = i;
                string cliffId = editor.Terrain.CliffTextures[i];
                Color color = Defs.CliffTypes.Length > 0
                    ? Defs.CliffTypes[i % Defs.CliffTypes.Length].Color
                    : UiTheme.PanelAlt;
                var swatch = W.TileSwatch(color, $"{cliffId}", $"悬崖类型：{cliffId}", 48, true);
                swatch.ButtonPressed = settings.CliffIndex == index;
                swatch.Pressed += () =>
                {
                    settings.CliffIndex = index;
                    settings.ApplyCliff = true;
                    settings.ApplyHeight = false;
                    syncingChecks = true;
                    cliffCheck.ButtonPressed = true;
                    deformCheck.ButtonPressed = false;
                    syncingChecks = false;
                    SelectOnly(cliffButtons, swatch);
                    Notify();
                };
                cliffButtons.Add(swatch);
                cliffTypes.AddChild(swatch);
            }
        }
        if (cliffButtons.Count == 0)
        {
            foreach (var (name, color) in Defs.CliffTypes)
            {
                var cell = W.Col(1);
                cell.AddChild(W.TileSwatch(color, $"悬崖类型：{name}（未打开地图）", 48));
                cell.AddChild(W.L(name.Replace("悬崖", ""), 9, UiTheme.TextDim));
                cliffTypes.AddChild(cell);
            }
        }
        root.AddChild(cliffTypes);

        root.AddChild(deformCheck);

        var deformOps = W.Row(3);
        var raise = IconButton("brush_raise", "抬高");
        var lower = IconButton("brush_lower", "降低");
        var ripple = IconButton("brush_ripple", "波纹");
        var plateau = IconButton("brush_plateau", "平台");
        var smooth = IconButton("brush_smooth", "平滑");
        foreach (var b in new[] { raise, lower, ripple, plateau, smooth })
        {
            deformOps.AddChild(b);
        }
        root.AddChild(deformOps);

        root.AddChild(W.L("笔刷大小", 11, UiTheme.TextDim));
        var sizes = W.Row(3);
        var sizeButtons = new System.Collections.Generic.List<Button>();
        foreach (int s in new[] { 1, 3, 5, 7, 9, 11 })
        {
            int value = s;
            var b = W.B(s.ToString(), null, $"笔刷大小 {s}", true);
            b.CustomMinimumSize = new Vector2(38, 24);
            sizeButtons.Add(b);
            sizes.AddChild(b);
        }
        sizes.AddChild(W.Spacer());
        root.AddChild(sizes);

        var sizeRow = W.Row(6);
        var spin = W.Spin(1, 1000, 1, settings?.Size ?? 5);
        var slider = W.Slider(1, 1000, 1, settings?.Size ?? 5);
        sizeRow.AddChild(spin);
        sizeRow.AddChild(slider);
        root.AddChild(sizeRow);

        root.AddChild(W.L("笔刷形状", 11, UiTheme.TextDim));
        var shapes = W.Row(4);
        var circle = BrushShape("circle", "圆形笔刷", settings?.Shape == TerrainBrushShape.Circle, () =>
        {
            if (settings != null) settings.Shape = TerrainBrushShape.Circle;
            Notify();
        });
        var square = BrushShape("square", "方形笔刷", settings?.Shape == TerrainBrushShape.Square, () =>
        {
            if (settings != null) settings.Shape = TerrainBrushShape.Square;
            Notify();
        });
        var diamond = BrushShape("diamond", "菱形笔刷", settings?.Shape == TerrainBrushShape.Diamond, () =>
        {
            if (settings != null) settings.Shape = TerrainBrushShape.Diamond;
            Notify();
        });
        Exclusive(circle, square, diamond);
        shapes.AddChild(circle);
        shapes.AddChild(square);
        shapes.AddChild(diamond);
        shapes.AddChild(W.Spacer());
        root.AddChild(shapes);

        var tileSelectors = new System.Collections.Generic.List<Button>(groundButtons) { blight };

        for (int i = 0; i < groundButtons.Count; i++)
        {
            var swatch = groundButtons[i];
            string tileId = groundIds[i];
            swatch.Pressed += () =>
            {
                if (settings == null)
                {
                    return;
                }
                settings.GroundTileId = tileId;
                settings.ApplyBlight = false;
                settings.ApplyTexture = true;
                textureCheck.ButtonPressed = true;
                blight.ButtonPressed = false;
                SelectOnly(tileSelectors, swatch);
                Notify();
            };
        }

        blight.Pressed += () =>
        {
            if (settings == null)
            {
                return;
            }
            settings.ApplyBlight = blight.ButtonPressed;
            if (settings.ApplyBlight)
            {
                settings.ApplyTexture = true;
                textureCheck.ButtonPressed = true;
                SelectOnly(tileSelectors, blight);
            }
            Notify();
        };

        textureCheck.Toggled += on =>
        {
            if (settings == null)
            {
                return;
            }
            settings.ApplyTexture = on;
            if (!on)
            {
                settings.ApplyBlight = false;
                blight.ButtonPressed = false;
            }
            Notify();
        };
        cliffCheck.Toggled += on =>
        {
            if (settings == null || syncingChecks)
            {
                return;
            }
            settings.ApplyCliff = on;
            if (on)
            {
                settings.ApplyHeight = false;
                syncingChecks = true;
                deformCheck.ButtonPressed = false;
                syncingChecks = false;
            }
            Notify();
        };
        deformCheck.Toggled += on =>
        {
            if (settings == null || syncingChecks)
            {
                return;
            }
            settings.ApplyHeight = on;
            if (on)
            {
                settings.ApplyCliff = false;
                syncingChecks = true;
                cliffCheck.ButtonPressed = false;
                syncingChecks = false;
            }
            Notify();
        };

        void SyncCliffButtons()
        {
            if (settings == null)
            {
                return;
            }
            lower2.ButtonPressed = settings.CliffMode == TerrainCliffMode.LowerTwo;
            lower1.ButtonPressed = settings.CliffMode == TerrainCliffMode.LowerOne;
            level.ButtonPressed = settings.CliffMode == TerrainCliffMode.Level;
            raise1.ButtonPressed = settings.CliffMode == TerrainCliffMode.RaiseOne;
            raise2.ButtonPressed = settings.CliffMode == TerrainCliffMode.RaiseTwo;
            deepWater.ButtonPressed = settings.CliffMode == TerrainCliffMode.DeepWater;
            shallowWater.ButtonPressed = settings.CliffMode == TerrainCliffMode.ShallowWater;
            ramp.ButtonPressed = settings.CliffMode == TerrainCliffMode.Ramp;
        }

        void SetCliffMode(TerrainCliffMode mode)
        {
            if (settings == null)
            {
                return;
            }
            settings.CliffMode = mode;
            settings.ApplyCliff = true;
            settings.ApplyHeight = false;
            syncingChecks = true;
            cliffCheck.ButtonPressed = true;
            deformCheck.ButtonPressed = false;
            syncingChecks = false;
            SyncCliffButtons();
            Notify();
        }

        foreach (var (button, mode) in new[]
        {
            (lower2, TerrainCliffMode.LowerTwo),
            (lower1, TerrainCliffMode.LowerOne),
            (level, TerrainCliffMode.Level),
            (raise1, TerrainCliffMode.RaiseOne),
            (raise2, TerrainCliffMode.RaiseTwo),
            (deepWater, TerrainCliffMode.DeepWater),
            (shallowWater, TerrainCliffMode.ShallowWater),
            (ramp, TerrainCliffMode.Ramp),
        })
        {
            button.Pressed += () => SetCliffMode(mode);
        }

        void SyncHeightButtons()
        {
            if (settings == null)
            {
                return;
            }
            raise.ButtonPressed = settings.HeightMode == TerrainHeightMode.Raise;
            lower.ButtonPressed = settings.HeightMode == TerrainHeightMode.Lower;
            ripple.ButtonPressed = settings.HeightMode == TerrainHeightMode.Ripple;
            plateau.ButtonPressed = settings.HeightMode == TerrainHeightMode.Plateau;
            smooth.ButtonPressed = settings.HeightMode == TerrainHeightMode.Smooth;
        }

        void SetHeightMode(TerrainHeightMode mode)
        {
            if (settings == null)
            {
                return;
            }
            settings.HeightMode = mode;
            settings.ApplyHeight = true;
            settings.ApplyCliff = false;
            syncingChecks = true;
            deformCheck.ButtonPressed = true;
            cliffCheck.ButtonPressed = false;
            syncingChecks = false;
            SyncHeightButtons();
            Notify();
        }

        foreach (var (button, mode) in new[]
        {
            (raise, TerrainHeightMode.Raise),
            (lower, TerrainHeightMode.Lower),
            (ripple, TerrainHeightMode.Ripple),
            (plateau, TerrainHeightMode.Plateau),
            (smooth, TerrainHeightMode.Smooth),
        })
        {
            button.Pressed += () => SetHeightMode(mode);
        }

        bool syncingSize = false;

        void SyncSizeButtons()
        {
            if (settings == null)
            {
                return;
            }
            foreach (var b in sizeButtons)
            {
                b.ButtonPressed = int.TryParse(b.Text, out int parsed) && parsed == settings.Size;
            }
        }

        void ApplySize(int value)
        {
            if (settings == null)
            {
                return;
            }
            settings.Size = value;
            syncingSize = true;
            spin.Value = value;
            slider.Value = value;
            syncingSize = false;
            SyncSizeButtons();
            Notify();
        }

        foreach (var b in sizeButtons)
        {
            var self = b;
            self.Pressed += () =>
            {
                if (int.TryParse(self.Text, out int value))
                {
                    ApplySize(value);
                }
            };
        }

        spin.ValueChanged += v =>
        {
            if (syncingSize)
            {
                return;
            }
            slider.Value = v;
            ApplySize((int)v);
        };
        slider.ValueChanged += v =>
        {
            if (syncingSize)
            {
                return;
            }
            spin.Value = v;
            ApplySize((int)v);
        };

        SyncCliffButtons();
        SyncHeightButtons();
        SyncSizeButtons();

        void Notify()
        {
            editor?.NotifySettingsChanged();
        }

        return root;
    }

    private static void SelectOnly(System.Collections.Generic.IReadOnlyList<Button> buttons, Button target)
    {
        foreach (var b in buttons)
        {
            b.ButtonPressed = b == target;
        }
    }

    private static Texture2D GroundThumbnail(string tileId)
    {
        Image image = new TerrainTextureLoader().Get(tileId);
        if (image == null)
        {
            return null;
        }
        int size = image.GetHeight() / 4;
        if (size > 0 && image.GetWidth() >= size)
        {
            image = image.GetRegion(new Rect2I(0, 0, size, size));
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static Button BrushShape(string icon, string tip, bool on, Action pressed = null)
    {
        var b = new Button
        {
            Icon = W.BrushIcon(icon),
            TooltipText = tip,
            ToggleMode = true,
            ButtonPressed = on,
            ExpandIcon = false,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(48, 40),
        };
        b.AddThemeConstantOverride("icon_max_width", 32);
        if (pressed != null)
        {
            b.Pressed += pressed;
        }
        else
        {
            b.Pressed += () => Stub.Fire($"terrain.shape={tip}");
        }
        return b;
    }

    public static Control BuildTerrainRibbon(TerrainEditController editor)
    {
        TerrainBrushSettings settings = editor?.Settings;
        var row = W.Row(0);
        var general = W.Section("General",
            ToggleRibbon("强制水位限制", "water32x32",
                settings?.EnforceWaterHeightLimit ?? true, "Enforce Water Height Limit",
                toggled: v =>
                {
                    if (settings == null) return;
                    settings.EnforceWaterHeightLimit = v;
                    editor.NotifySettingsChanged();
                }),
            ToggleRibbon("更新装饰物 Z", "changeheight32x32", settings?.UpdateDoodadZ ?? true, "Update Doodad Z",
                toggled: v => SetFlag(editor, value => settings.UpdateDoodadZ = value, v)));
        var cliff = W.Section("Cliff",
            ToggleRibbon("相对高度", "changeheight32x32", false, "Relative Height（0.6 里是禁用状态）", disabled: true));
        var pathing = W.Section("Pathing",
            ToggleRibbon("悬崖寻路", "pathing32x32", settings?.CliffPathing ?? true, "Cliff Pathing",
                toggled: v => SetFlag(editor, value => settings.CliffPathing = value, v)),
            ToggleRibbon("瓦片寻路", "tileset32x32", settings?.TilePathing ?? true, "Tile Pathing",
                toggled: v => SetFlag(editor, value => settings.TilePathing = value, v)),
            ToggleRibbon("水面寻路", "water32x32", settings?.WaterPathing ?? true, "Water Pathing",
                toggled: v => SetFlag(editor, value => settings.WaterPathing = value, v)));
        row.AddChild(general);
        row.AddChild(W.VSep());
        row.AddChild(cliff);
        row.AddChild(W.VSep());
        row.AddChild(pathing);
        row.AddChild(W.Spacer());
        return W.Pad(row, 6, 4, 6, 2);
    }

    private static void SetFlag(TerrainEditController editor, Action<bool> apply, bool value)
    {
        if (editor?.Settings == null)
        {
            return;
        }
        apply(value);
        editor.NotifySettingsChanged();
    }

    private static Button ToggleRibbon(string text, string icon, bool on, string tip,
        bool disabled = false, Action<bool> toggled = null)
    {
        var b = W.Big(text, icon, tip, true);
        b.ButtonPressed = on;
        b.Disabled = disabled;
        if (toggled != null)
        {
            b.Toggled += v => toggled(v);
        }
        else
        {
            b.Toggled += v => Stub.Fire($"flag.{tip}={v}");
        }
        return b;
    }

    public static Control BuildDoodads()
    {
        var root = W.Col(4);
        root.AddChild(W.Combo("洛丹伦的夏天", "灰谷", "菲拉斯", "北裂境", "城市"));
        root.AddChild(W.Combo("树木", "灌木", "岩石", "建筑", "道具", "装饰", "特效", "可破坏物"));
        root.AddChild(W.Edit("搜索…"));

        var list = new ItemList
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            AllowReselect = true,
            SameColumnWidth = true,
        };
        list.AddThemeFontSizeOverride("font_size", 12);
        foreach (var (cat, items) in Defs.DoodadTree)
        {
            foreach (var name in items)
            {
                list.AddItem(name);
            }
        }
        list.ItemSelected += idx => Stub.Fire($"doodad.select[{idx}]");
        root.AddChild(list);

        var brush = W.Col(4);
        var sizes = W.Row(3);
        foreach (var s in new[] { 1, 2, 3, 5, 8, 11 })
        {
            var b = W.B(s.ToString(), null, $"笔刷 {s}", true);
            b.CustomMinimumSize = new Vector2(34, 24);
            sizes.AddChild(b);
        }
        brush.AddChild(sizes);
        brush.AddChild(W.Slider(1, 32, 1, 2));
        var group = W.Group("Brush", brush);
        group.Visible = false;
        root.AddChild(group);

        return root;
    }

    public static Control BuildDoodadRibbon()
    {
        var row = W.Row(0);
        var sel = W.Section("Selection", ToggleRibbon("选择模式", "select32x32", false, "Selection Mode"));
        var place = W.Section("Placement",
            ToggleRibbon("随机旋转", "reset32x32", true, "Random Rotation"),
            ToggleRibbon("随机缩放", "scale32x32", true, "Random Scale"));
        var vari = W.Section("Variations", ToggleRibbon("随机变体", "variation32x32", true, "Random Variation"));
        var flags = W.Section("Flags", FlagGroup());
        var pathing = W.Section("Pathing", ToggleRibbon("寻路贴图", "pathing32x32", true, "Show Pathing Texture"));
        row.AddChild(sel);
        row.AddChild(W.VSep());
        row.AddChild(place);
        row.AddChild(W.VSep());
        row.AddChild(vari);
        row.AddChild(W.VSep());
        row.AddChild(flags);
        row.AddChild(W.VSep());
        row.AddChild(pathing);
        row.AddChild(W.Spacer());
        return W.Pad(row, 6, 4, 6, 2);
    }

    private static StyleBoxFlat Compact(Color bg)
    {
        var sb = UiTheme.Box(bg, UiTheme.Border, 3);
        sb.ContentMarginTop = 0;
        sb.ContentMarginBottom = 0;
        sb.ContentMarginLeft = 4;
        sb.ContentMarginRight = 4;
        return sb;
    }

    private static VBoxContainer FlagGroup()
    {
        var list = new System.Collections.Generic.List<Button>();
        var box = W.Col(0);

        Button Make(string text, bool on)
        {
            var b = new Button
            {
                Text = text,
                ToggleMode = true,
                ButtonPressed = on,
                CustomMinimumSize = new Vector2(112, 15),
                FocusMode = Control.FocusModeEnum.None,
            };
            b.AddThemeFontSizeOverride("font_size", 9);
            b.AddThemeStyleboxOverride("normal", Compact(UiTheme.PanelAlt));
            b.AddThemeStyleboxOverride("hover", Compact(Color.FromHtml("edf4fc")));
            b.AddThemeStyleboxOverride("pressed", Compact(UiTheme.AccentDark));
            b.Pressed += () =>
            {
                foreach (var other in list)
                {
                    if (other != b)
                    {
                        other.ButtonPressed = false;
                    }
                }
                Stub.Fire($"doodad.state={text}");
            };
            list.Add(b);
            return b;
        }

        box.AddChild(Make("不可见非实体", false));
        box.AddChild(Make("可见非实体", false));
        box.AddChild(Make("可见实体", true));
        return box;
    }

    public static Control BuildPathing()
    {
        var root = W.Col(2);
        root.AddChild(W.L("笔刷操作类型", 11, UiTheme.TextDim));
        var ops = W.Col(0);
        var replace = CompactCheck("替换", true);
        var add = CompactCheck("添加", false);
        var remove = CompactCheck("移除", false);
        Exclusive(replace, add, remove);
        ops.AddChild(replace);
        ops.AddChild(add);
        ops.AddChild(remove);
        root.AddChild(ops);

        root.AddChild(W.L("笔刷类型", 11, UiTheme.TextDim));
        var kinds = W.Row(3);
        var walk = PathingKind("walkable", "不可行走", true);
        var fly = PathingKind("flyable", "不可飞行", false);
        var build = PathingKind("buildable", "不可建造", false);
        Exclusive(walk, fly, build);
        kinds.AddChild(walk);
        kinds.AddChild(fly);
        kinds.AddChild(build);
        kinds.AddChild(W.Spacer());
        root.AddChild(kinds);

        root.AddChild(W.L("笔刷", 11, UiTheme.TextDim));
        var sizes = W.Row(2);
        var sizeButtons = new System.Collections.Generic.List<Button>();
        foreach (var s in new[] { 1, 3, 5, 7, 9, 11 })
        {
            var b = W.B(s.ToString(), null, $"笔刷 {s}", true);
            b.CustomMinimumSize = new Vector2(32, 24);
            sizeButtons.Add(b);
            sizes.AddChild(b);
        }
        Exclusive(sizeButtons.ToArray());
        root.AddChild(sizes);

        var sizeRow = W.Row(6);
        var spin = W.Spin(1, 1000, 1, 5);
        var slider = W.Slider(1, 1000, 1, 5);
        spin.ValueChanged += v => slider.Value = v;
        slider.ValueChanged += v => spin.Value = v;
        sizeRow.AddChild(spin);
        sizeRow.AddChild(slider);
        root.AddChild(sizeRow);

        var shapes = W.Row(3);
        var circle = BrushShape("circle", "圆形笔刷", true);
        var square = BrushShape("square", "方形笔刷", false);
        var diamond = BrushShape("diamond", "菱形笔刷", false);
        Exclusive(circle, square, diamond);
        shapes.AddChild(circle);
        shapes.AddChild(square);
        shapes.AddChild(diamond);
        shapes.AddChild(W.Spacer());
        root.AddChild(shapes);

        return root;
    }

    private static CheckBox CompactCheck(string text, bool on)
    {
        var b = new CheckBox { Text = text, ButtonPressed = on, CustomMinimumSize = new Vector2(0, 18) };
        b.AddThemeFontSizeOverride("font_size", 11);
        b.AddThemeStyleboxOverride("normal", Compact(new Color(0, 0, 0, 0)));
        b.AddThemeStyleboxOverride("hover", Compact(new Color(1, 1, 1, 0.06f)));
        b.AddThemeStyleboxOverride("pressed", Compact(new Color(1, 1, 1, 0.06f)));
        return b;
    }

    private static Button PathingKind(string icon, string tip, bool on)
    {
        var b = new Button
        {
            Icon = W.PathingIcon(icon),
            TooltipText = tip,
            ToggleMode = true,
            ButtonPressed = on,
            ExpandIcon = false,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(38, 36),
        };
        b.AddThemeConstantOverride("icon_max_width", 32);
        b.Pressed += () => Stub.Fire($"pathing.kind={tip}");
        return b;
    }

    public static Control BuildUnits(UnitEditController editor)
    {
        var root = W.Col(6);
        root.AddChild(W.Dim("选单位后开「添加单位」:左键连续放置;关掉则左键点选 · Delete 删除"));

        string[] raceNames = { "全部", "人族", "兽族", "不死族", "暗夜精灵", "中立" };
        string[] raceKeys = { "", "human", "orc", "undead", "nightelf", "neutral" };
        var raceCombo = W.Combo(raceNames);
        root.AddChild(raceCombo);

        uint[] playerIds = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 24, 25, 27 };
        string[] playerNames =
        {
            "玩家 1", "玩家 2", "玩家 3", "玩家 4", "玩家 5", "玩家 6",
            "玩家 7", "玩家 8", "玩家 9", "玩家 10", "玩家 11", "玩家 12",
            "中立被动", "中立敌对", "中立特殊",
        };
        var addButton = W.B("添加单位", "units32x32", "开:左键在点击处放置;关:左键点选已有单位", true);
        addButton.ButtonPressed = editor?.AddMode ?? true;
        addButton.Toggled += on => editor?.SetAddMode(on);
        root.AddChild(addButton);

        var playerCombo = W.Combo(playerNames);
        playerCombo.ItemSelected += index =>
        {
            if (index >= 0 && index < playerIds.Length)
            {
                editor?.SetPlayer(playerIds[(int)index]);
            }
        };
        root.AddChild(playerCombo);

        var search = W.Edit("搜索单位...");
        root.AddChild(search);

        var list = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        root.AddChild(list);

        var rows = LoadUnitPaletteRows();
        var visible = new List<(string Id, string Race, string Name)>();

        void Refresh()
        {
            visible.Clear();
            string query = search.Text.Trim();
            int raceIndex = (int)Math.Clamp(raceCombo.Selected, 0, raceKeys.Length - 1);
            string raceFilter = raceKeys[raceIndex];
            foreach ((string id, string race, string name) in rows)
            {
                if (raceFilter.Length > 0 && !string.Equals(race, raceFilter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (query.Length > 0
                    && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                visible.Add((id, race, name));
            }

            list.Clear();
            foreach ((string id, string _, string name) in visible)
            {
                list.AddItem($"{name}   {id}");
            }
        }

        list.ItemSelected += index =>
        {
            if (index >= 0 && index < visible.Count)
            {
                editor?.SelectUnit(visible[(int)index].Id, false);
            }
        };
        search.TextChanged += _ => Refresh();
        raceCombo.ItemSelected += _ => Refresh();
        Refresh();

        var footer = W.Row(6);
        var status = W.Dim("");
        var deleteButton = W.B("删除选中", "exit32x32");
        deleteButton.Pressed += () => editor?.DeleteSelected();
        footer.AddChild(deleteButton);
        footer.AddChild(status);
        root.AddChild(footer);

        void UpdateStatus()
        {
            string id = editor?.SelectedId ?? "-";
            string name = editor == null ? id : editor.DisplayName(id);
            string mode = editor == null ? "" : editor.AddMode ? "放置" : "选择";
            status.Text = $"{mode}:{name} · 地图内 {editor?.PlacedCount ?? 0} 个单位";
        }

        if (editor != null)
        {
            editor.Changed += UpdateStatus;
            status.TreeExiting += () => editor.Changed -= UpdateStatus;
        }
        UpdateStatus();
        return root;
    }

    private static List<(string Id, string Race, string Name)> LoadUnitPaletteRows()
    {
        var rows = new List<(string Id, string Race, string Name)>();
        SlkTable unitTable = War3Tables.UnitData();
        var raceById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (int row in unitTable.DataRows)
        {
            string id = unitTable.Get(row, "unitID");
            if (!string.IsNullOrEmpty(id))
            {
                raceById[id] = unitTable.Get(row, "race");
            }
        }

        SlkTable ui = War3Tables.UnitUI();
        foreach (int row in ui.DataRows)
        {
            string id = ui.Get(row, "unitUIID");
            if (string.IsNullOrEmpty(id) || ui.GetInt(row, "inEditor", 1) == 0 || ui.GetInt(row, "hiddenInEditor", 0) != 0)
            {
                continue;
            }

            string race = raceById.TryGetValue(id, out string known) ? known : null;
            string name = War3Texts.TryGet(UnitEditController.RaceTextTable(race), id + ".Name", out string resolved)
                ? resolved
                : ui.Get(row, "name") ?? id;
            rows.Add((id, race ?? "", name));
        }

        return rows;
    }

    public static Control BuildRegions()
    {
        var root = W.Col(6);
        root.AddChild(W.Dim("Region · 0.6 只读写 w3r，没有界面"));
        var list = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        foreach (var (name, kind) in new[] { ("出生点_玩家1", "矩形"), ("刷怪区_北", "矩形"), ("Boss 房间", "圆形") })
        {
            list.AddItem($"{name}  ({kind})");
        }
        root.AddChild(list);

        var btns = W.Row(4);
        var add = W.B("新建", "new32x32");
        var del = W.B("删除", "exit32x32");
        add.Pressed += () => Stub.Fire("region.add");
        del.Pressed += () => Stub.Fire("region.remove");
        btns.AddChild(add);
        btns.AddChild(del);
        btns.AddChild(W.Spacer());
        root.AddChild(btns);

        var nameRow = W.Row(6);
        nameRow.AddChild(W.L("名称", 11, UiTheme.TextDim));
        nameRow.AddChild(W.Edit("region_1"));
        root.AddChild(nameRow);
        var colorRow = W.Row(6);
        colorRow.AddChild(W.L("颜色", 11, UiTheme.TextDim));
        colorRow.AddChild(W.Combo("蓝色", "红色", "绿色", "黄色"));
        root.AddChild(colorRow);
        return root;
    }
}
