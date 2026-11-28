using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Assets.Generated;
using WorldEdit.Core.Formats.Slk;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.Edit;
using WorldEdit.ObjectEditor;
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

    public static Control BuildDoodads(DoodadEditController editor)
    {
        var root = W.Col(4);
        bool hasMap = editor?.Doodads != null || editor?.Terrain != null;

        var typeCombo = W.Combo();
        typeCombo.AddItem("全部类别");
        typeCombo.SetItemMetadata(0, "");
        for (int index = 0; index < DoodadPaletteData.Categories.Length; index++)
        {
            (string key, _) = DoodadPaletteData.Categories[index];
            typeCombo.AddItem(DoodadPaletteData.CategoryName(key));
            typeCombo.SetItemMetadata(index + 1, key);
            if (key == "D")
            {
                typeCombo.Selected = index + 1;
            }
        }
        root.AddChild(typeCombo);

        var tilesetCombo = W.Combo();
        tilesetCombo.AddItem("全部地形");
        IReadOnlyList<(string Key, string Name)> tilesets = DoodadPaletteData.Tilesets();
        for (int index = 0; index < tilesets.Count; index++)
        {
            tilesetCombo.AddItem($"{tilesets[index].Name} ({tilesets[index].Key})");
        }
        root.AddChild(tilesetCombo);

        var search = W.Edit("搜索装饰物/可破坏物...");
        root.AddChild(search);

        if (!hasMap)
        {
            root.AddChild(W.Dim("先打开一张地图才能放置装饰物"));
        }

        var list = new ItemList
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            AllowReselect = true,
            SameColumnWidth = true,
        };
        list.AddThemeFontSizeOverride("font_size", 12);
        root.AddChild(list);

        var variationGrid = W.Grid(4, 3);
        var variationGroup = W.Group("变体", variationGrid);
        variationGroup.Visible = false;
        root.AddChild(variationGroup);

        var infoCol = W.Col(4);
        var infoGroup = W.Group("当前选择", infoCol);
        infoGroup.Visible = false;
        root.AddChild(infoGroup);

        var status = W.Dim("0 个装饰物");
        root.AddChild(status);

        var rows = DoodadPaletteData.Rows();
        var visible = new List<DoodadPaletteRow>();
        var variationButtons = new List<Button>();

        void RefreshList()
        {
            string query = search.Text.Trim();
            string category = typeCombo.GetItemMetadata(typeCombo.Selected).AsString();
            string tileset = tilesetCombo.Selected > 0 && tilesetCombo.Selected - 1 < tilesets.Count
                ? tilesets[tilesetCombo.Selected - 1].Key
                : "";

            visible.Clear();
            foreach (DoodadPaletteRow row in rows)
            {
                if (!string.IsNullOrEmpty(category) && row.Category != category)
                {
                    continue;
                }
                if (!DoodadPaletteData.MatchesTileset(row.Tilesets, tileset))
                {
                    continue;
                }
                if (query.Length > 0
                    && row.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && row.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                visible.Add(row);
            }

            visible.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
            list.Clear();
            foreach (DoodadPaletteRow row in visible)
            {
                list.AddItem($"{row.Name}   {row.Id}");
            }
        }

        DoodadDefinition shownDefinition = null;

        void RefreshVariations()
        {
            if (shownDefinition == editor?.Definition)
            {
                return;
            }
            shownDefinition = editor?.Definition;
            foreach (Button button in variationButtons)
            {
                variationGrid.RemoveChild(button);
                button.QueueFree();
            }
            variationButtons.Clear();
            if (editor?.Definition == null || editor.Definition.Variations <= 1)
            {
                variationGroup.Visible = false;
                return;
            }

            variationGroup.Visible = true;
            for (int index = 0; index < editor.Definition.Variations; index++)
            {
                int variation = index;
                var toggle = W.B(index.ToString(), null, $"变体 {index}", true);
                toggle.ButtonPressed = editor.EnabledVariations.Contains(index);
                toggle.CustomMinimumSize = new Vector2(34, 24);
                toggle.Toggled += on => editor.SetVariationEnabled(variation, on);
                variationGrid.AddChild(toggle);
                variationButtons.Add(toggle);
            }
        }

        list.ItemSelected += index =>
        {
            if (editor == null || index < 0 || index >= visible.Count)
            {
                return;
            }
            editor.SelectDoodad(visible[(int)index].Id);
            RefreshVariations();
        };
        search.TextChanged += _ => RefreshList();
        typeCombo.ItemSelected += _ => RefreshList();
        tilesetCombo.ItemSelected += _ => RefreshList();
        RefreshList();
        if (editor != null && visible.Count > 0)
        {
            list.Select(0);
            editor.SelectDoodad(visible[0].Id);
        }
        RefreshVariations();

        LineEdit scaleX = W.Edit("X");
        LineEdit scaleY = W.Edit("Y");
        LineEdit scaleZ = W.Edit("Z");
        LineEdit angle = W.Edit("角度");
        LineEdit absolute = W.Edit("绝对高度");
        LineEdit relative = W.Edit("相对高度");
        Label selectionName = W.L("", 11);

        void ApplyScale(int component, string text)
        {
            if (editor == null || !float.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value))
            {
                return;
            }
            editor.SetSelectionScaleComponent(component, value);
        }

        scaleX.TextSubmitted += text => ApplyScale(0, text);
        scaleY.TextSubmitted += text => ApplyScale(1, text);
        scaleZ.TextSubmitted += text => ApplyScale(2, text);
        angle.TextSubmitted += text =>
        {
            if (editor != null && float.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value))
            {
                editor.SetSelectionAngleDegrees(value);
            }
        };
        absolute.TextSubmitted += text =>
        {
            if (editor != null && float.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value))
            {
                editor.SetSelectionAbsoluteHeight(value);
            }
        };
        relative.TextSubmitted += text =>
        {
            if (editor != null && float.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value))
            {
                editor.SetSelectionRelativeHeight(value);
            }
        };

        var scaleRow = W.Row(4);
        scaleRow.AddChild(scaleX);
        scaleRow.AddChild(scaleY);
        scaleRow.AddChild(scaleZ);
        infoCol.AddChild(selectionName);
        infoCol.AddChild(scaleRow);

        var angleRow = W.Row(4);
        angleRow.AddChild(angle);
        foreach (float degrees in new[] { 0f, 90f, 180f, 270f })
        {
            float value = degrees;
            var button = W.B(degrees.ToString("0"), null, $"旋转 {degrees:0} 度");
            button.CustomMinimumSize = new Vector2(34, 24);
            button.Pressed += () => editor?.SetSelectionAngleDegrees(value);
            angleRow.AddChild(button);
        }
        infoCol.AddChild(angleRow);

        var heightRow = W.Row(4);
        heightRow.AddChild(absolute);
        heightRow.AddChild(relative);
        infoCol.AddChild(heightRow);

        var groupRow = W.Row(4);
        var minimum = W.B("群组最低", null, "把选中装饰物高度设为其中最低");
        var average = W.B("群组平均", null, "把选中装饰物高度设为平均值");
        var maximum = W.B("群组最高", null, "把选中装饰物高度设为其中最高");
        minimum.Pressed += () => editor?.SetGroupHeight(DoodadGroupHeight.Minimum);
        average.Pressed += () => editor?.SetGroupHeight(DoodadGroupHeight.Average);
        maximum.Pressed += () => editor?.SetGroupHeight(DoodadGroupHeight.Maximum);
        groupRow.AddChild(minimum);
        groupRow.AddChild(average);
        groupRow.AddChild(maximum);
        infoCol.AddChild(groupRow);

        var footer = W.Row(6);
        var deleteButton = W.B("删除选中", "exit32x32");
        deleteButton.Pressed += () => editor?.DeleteSelection();
        footer.AddChild(deleteButton);
        root.AddChild(footer);

        void RefreshInfo()
        {
            int count = editor?.Selection.Count ?? 0;
            infoGroup.Visible = count > 0;
            status.Text = $"地图内 {editor?.Doodads?.Entries.Count ?? 0} 个装饰物"
                + (count > 0 ? $"，已选 {count}" : "");
            if (count == 0 || editor == null)
            {
                selectionName.Text = "";
                return;
            }

            DoodadPlacement first = editor.FirstSelection;
            selectionName.Text = editor.SelectionName();
            scaleX.Text = FormatNumber(first.ScaleX);
            scaleY.Text = FormatNumber(first.ScaleY);
            scaleZ.Text = FormatNumber(first.ScaleZ);
            angle.Text = FormatNumber(first.Angle * 180f / MathF.PI);
            absolute.Text = FormatNumber(first.Z);
            relative.Text = FormatNumber(editor.SelectionRelativeHeight());
            variationGroup.Visible = editor.Definition != null && editor.Definition.Variations > 1;
        }

        if (editor != null)
        {
            editor.BrushChanged += RefreshVariations;
            editor.SelectionChanged += RefreshInfo;
            editor.Changed += RefreshInfo;
            status.TreeExiting += () =>
            {
                editor.BrushChanged -= RefreshVariations;
                editor.SelectionChanged -= RefreshInfo;
                editor.Changed -= RefreshInfo;
            };
        }
        RefreshInfo();
        return root;
    }

    private static string FormatNumber(float value)
    {
        string text = value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return text;
    }

    public static Control BuildDoodadRibbon(DoodadEditController editor)
    {
        var row = W.Row(0);

        var selectionMode = ToggleRibbon("选择模式", "select32x32", editor?.SelectMode ?? false, "Selection Mode",
            toggled: on => editor?.SelectMode = on);
        var randomRotation = ToggleRibbon("随机旋转", "reset32x32", editor?.RandomRotation ?? true, "Random Rotation",
            toggled: on => editor?.SetRandomRotation(on));
        var randomScale = ToggleRibbon("随机缩放", "scale32x32", editor?.RandomScale ?? true, "Random Scale",
            toggled: on => editor?.SetRandomScale(on));
        var randomVariation = ToggleRibbon("随机变体", "variation32x32", editor?.RandomVariation ?? true, "Random Variation",
            toggled: on => editor?.SetRandomVariation(on));
        var lockHeight = ToggleRibbon("锁定高度", "lock32x32", editor?.LockHeight ?? false, "Lock Height",
            toggled: on => editor?.SetLockHeight(on));

        var sel = W.Section("Selection", selectionMode);
        var place = W.Section("Placement", randomRotation, randomScale, lockHeight);
        var vari = W.Section("Variations", randomVariation);
        var flags = W.Section("Flags", FlagGroup(editor));

        row.AddChild(sel);
        row.AddChild(W.VSep());
        row.AddChild(place);
        row.AddChild(W.VSep());
        row.AddChild(vari);
        row.AddChild(W.VSep());
        row.AddChild(flags);
        row.AddChild(W.Spacer());

        if (editor != null)
        {
            void Sync()
            {
                selectionMode.SetPressedNoSignal(editor.SelectMode);
                randomRotation.SetPressedNoSignal(editor.RandomRotation);
                randomScale.SetPressedNoSignal(editor.RandomScale);
                randomVariation.SetPressedNoSignal(editor.RandomVariation);
                lockHeight.SetPressedNoSignal(editor.LockHeight);
            }

            editor.BrushChanged += Sync;
            selectionMode.TreeExiting += () => editor.BrushChanged -= Sync;
            Sync();
        }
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

    private static VBoxContainer FlagGroup(DoodadEditController editor)
    {
        var list = new System.Collections.Generic.List<Button>();
        var box = W.Col(0);
        DoodadVisibility current = editor?.Visibility ?? DoodadVisibility.VisibleSolid;

        Button Make(string text, DoodadVisibility visibility)
        {
            var b = new Button
            {
                Text = text,
                ToggleMode = true,
                ButtonPressed = visibility == current,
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
                editor?.SetVisibility(visibility);
            };
            list.Add(b);
            return b;
        }

        box.AddChild(Make("不可见非实体", DoodadVisibility.InvisibleNonSolid));
        box.AddChild(Make("可见非实体", DoodadVisibility.VisibleNonSolid));
        box.AddChild(Make("可见实体", DoodadVisibility.VisibleSolid));
        return box;
    }

    public static Control BuildPathing(PathingEditController editor)
    {
        var root = W.Col(2);
        root.AddChild(W.L("笔刷操作类型", 11, UiTheme.TextDim));
        var ops = W.Col(0);
        var replace = CompactCheck("替换", editor == null || editor.Operation == PathingBrushOperation.Replace);
        var add = CompactCheck("添加", editor?.Operation == PathingBrushOperation.Add);
        var remove = CompactCheck("移除", editor?.Operation == PathingBrushOperation.Remove);
        Exclusive(replace, add, remove);
        replace.Pressed += () => editor?.SetOperation(PathingBrushOperation.Replace);
        add.Pressed += () => editor?.SetOperation(PathingBrushOperation.Add);
        remove.Pressed += () => editor?.SetOperation(PathingBrushOperation.Remove);
        ops.AddChild(replace);
        ops.AddChild(add);
        ops.AddChild(remove);
        root.AddChild(ops);

        root.AddChild(W.L("笔刷类型（可多选）", 11, UiTheme.TextDim));
        var kinds = W.Row(3);
        var walk = PathingKind("walkable", "不可行走", editor?.Unwalkable ?? true);
        var fly = PathingKind("flyable", "不可飞行", editor?.Unflyable ?? false);
        var build = PathingKind("buildable", "不可建造", editor?.Unbuildable ?? false);
        kinds.AddChild(walk);
        kinds.AddChild(fly);
        kinds.AddChild(build);
        kinds.AddChild(W.Spacer());
        root.AddChild(kinds);

        void ApplyKind()
        {
            editor?.SetKind(walk.ButtonPressed, fly.ButtonPressed, build.ButtonPressed);
        }
        walk.Toggled += _ => ApplyKind();
        fly.Toggled += _ => ApplyKind();
        build.Toggled += _ => ApplyKind();

        root.AddChild(W.L("笔刷大小（寻路格）", 11, UiTheme.TextDim));
        var sizes = W.Row(2);
        var sizeButtons = new System.Collections.Generic.List<Button>();
        foreach (var s in new[] { 1, 3, 5, 7, 9, 11 })
        {
            var b = W.B(s.ToString(), null, $"笔刷 {s}", true);
            b.CustomMinimumSize = new Vector2(28, 22);
            b.ButtonPressed = editor != null && editor.Size == s;
            sizeButtons.Add(b);
            sizes.AddChild(b);
        }
        Exclusive(sizeButtons.ToArray());
        root.AddChild(sizes);

        bool syncingSize = false;
        var spin = W.Spin(1, 64, 1, editor?.Size ?? 5);
        var slider = W.Slider(1, 64, 1, editor?.Size ?? 5);

        void ApplySize(int value)
        {
            if (syncingSize)
            {
                return;
            }
            syncingSize = true;
            spin.Value = value;
            slider.Value = value;
            foreach (Button button in sizeButtons)
            {
                button.ButtonPressed = int.TryParse(button.Text, out int parsed) && parsed == value;
            }
            syncingSize = false;
            editor?.SetSize(value);
        }

        foreach (Button button in sizeButtons)
        {
            var self = button;
            self.Pressed += () =>
            {
                if (int.TryParse(self.Text, out int parsed))
                {
                    ApplySize(parsed);
                }
            };
        }
        spin.ValueChanged += v =>
        {
            if (!syncingSize)
            {
                ApplySize((int)v);
            }
        };
        slider.ValueChanged += v =>
        {
            if (!syncingSize)
            {
                ApplySize((int)v);
            }
        };
        var sizeRow = W.Row(6);
        sizeRow.AddChild(spin);
        sizeRow.AddChild(slider);
        root.AddChild(sizeRow);

        var shapes = W.Row(3);
        var circle = BrushShape("circle", "圆形笔刷", editor == null || editor.Shape == PathingBrushShape.Circle,
            () => editor?.SetShape(PathingBrushShape.Circle));
        var square = BrushShape("square", "方形笔刷", editor?.Shape == PathingBrushShape.Square,
            () => editor?.SetShape(PathingBrushShape.Square));
        var diamond = BrushShape("diamond", "菱形笔刷", editor?.Shape == PathingBrushShape.Diamond,
            () => editor?.SetShape(PathingBrushShape.Diamond));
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
        return b;
    }

    private static readonly Dictionary<string, Texture2D> UnitIconCache = new(StringComparer.OrdinalIgnoreCase);

    public static Control BuildUnits(UnitEditController editor, ObjectEditorController objects)
    {
        var root = W.Col(4);
        if (editor == null)
        {
            root.AddChild(W.Dim("先打开一张地图才能放置单位"));
            return root;
        }

        editor.CancelUnitBrush();
        MapDocument document = editor.Document;
        WtsDocument wts = null;
        byte[] wtsData = document.Find("war3map.wts");
        if (wtsData != null)
        {
            try
            {
                wts = WtsDocument.Parse(wtsData);
            }
            catch
            {
                wts = null;
            }
        }

        var playerIds = new List<uint>();
        var playerNames = new List<string>();
        if (document.Info != null && document.Info.Players.Count > 0)
        {
            foreach (W3iPlayer player in document.Info.Players)
            {
                playerIds.Add((uint)player.Id);
                playerNames.Add($"{ResolvePlayerName(player.Name, wts, player.Id)}（{PlayerColorName((uint)player.Id)}）");
            }
        }
        else
        {
            for (uint id = 0; id < 12; id++)
            {
                playerIds.Add(id);
                playerNames.Add($"玩家 {id + 1}（{PlayerColorName(id)}）");
            }
        }
        playerIds.Add(24);
        playerNames.Add("中立敌对");
        playerIds.Add(27);
        playerNames.Add("中立被动");

        var playerRow = W.Row(6);
        var playerCombo = W.Combo(playerNames.ToArray());
        var colorSwatch = new PanelContainer { CustomMinimumSize = new Vector2(28, 22) };
        colorSwatch.AddThemeStyleboxOverride("panel", UiTheme.Box(PlayerColor((uint)editor.Player), UiTheme.Border, 1));
        int playerIndex = playerIds.IndexOf((uint)editor.Player);
        playerCombo.Selected = playerIndex >= 0 ? playerIndex : 0;
        if (playerIndex < 0 && playerIds.Count > 0)
        {
            editor.SetPlayer(playerIds[0]);
        }
        playerCombo.ItemSelected += index =>
        {
            if (index < 0 || index >= playerIds.Count)
            {
                return;
            }
            uint id = playerIds[(int)index];
            colorSwatch.AddThemeStyleboxOverride("panel", UiTheme.Box(PlayerColor(id), UiTheme.Border, 1));
            editor.SetPlayer(id);
        };
        playerRow.AddChild(playerCombo);
        playerRow.AddChild(colorSwatch);
        root.AddChild(playerRow);

        IReadOnlyList<(string Key, string Label)> races = ObjectFieldSchema.EnumValues("unitRace");
        var raceRow = W.Row(4);
        var raceCombo = W.Combo();
        raceCombo.AddItem("全部");
        raceCombo.SetItemMetadata(0, "");
        int humanIndex = 1;
        for (int index = 0; index < races.Count; index++)
        {
            raceCombo.AddItem(races[index].Label);
            raceCombo.SetItemMetadata(index + 1, races[index].Key);
            if (races[index].Key == "human")
            {
                humanIndex = index + 1;
            }
        }
        raceCombo.Selected = humanIndex;
        var modeCombo = W.Combo("对战", "战役");
        modeCombo.Selected = 0;
        raceRow.AddChild(raceCombo);
        raceRow.AddChild(modeCombo);
        root.AddChild(raceRow);

        var brushTitle = W.L("单位", 13);
        root.AddChild(brushTitle);

        var sections = W.Col(4);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        scroll.AddChild(sections);
        root.AddChild(scroll);

        var status = W.Dim("点击图标开始放置；再次点击同一图标或关闭窗口取消");
        root.AddChild(status);

        var iconButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        string currentId = null;
        string currentName = null;
        string selectedRace = races.Count > 0 && humanIndex > 0 ? "human" : "";
        bool campaignUnits = false;

        var visibleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var campaignById = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        SlkTable ui = War3Tables.UnitUI();
        foreach (int row in ui.DataRows)
        {
            string id = (ui.Get(row, "unitUIID") ?? "").Trim();
            if (id.Length != 4)
            {
                continue;
            }
            campaignById[id] = ui.GetInt(row, "campaign", 0) != 0;
            if (ui.GetInt(row, "inEditor", 1) != 0 && ui.GetInt(row, "hiddenInEditor", 0) == 0)
            {
                visibleIds.Add(id);
            }
        }

        void UpdateTitle()
        {
            brushTitle.Text = currentId == null ? "单位" : $"单位：{currentName}";
            status.Text = currentId == null
                ? "点击图标开始放置；再次点击同一图标或关闭窗口取消"
                : $"放置 {currentName}（{currentId}）· 左键放置";
        }

        void SetSelectedVisual(Button button, bool selected)
        {
            if (selected)
            {
                button.AddThemeStyleboxOverride("normal", UiTheme.Box(Color.FromHtml("ffd9d9"), Color.FromHtml("d94b4b"), 2, 2));
                button.AddThemeStyleboxOverride("hover", UiTheme.Box(Color.FromHtml("ffe3e3"), Color.FromHtml("d94b4b"), 2, 2));
                button.AddThemeStyleboxOverride("pressed", UiTheme.Box(Color.FromHtml("ffcccc"), Color.FromHtml("b03030"), 2, 2));
                button.Modulate = new Color(1f, 0.35f, 0.35f);
            }
            else
            {
                button.AddThemeStyleboxOverride("normal", UnitIconStyle(UiTheme.Border, 2));
                button.AddThemeStyleboxOverride("hover", UnitIconStyle(UiTheme.Accent, 2));
                button.AddThemeStyleboxOverride("pressed", UnitIconStyle(UiTheme.AccentDark, 2));
                button.Modulate = Colors.White;
            }
        }

        void SelectUnit(string id, string name)
        {
            foreach ((string key, Button button) in iconButtons)
            {
                SetSelectedVisual(button, key == id);
            }
            if (currentId == id)
            {
                CancelBrush();
                return;
            }
            currentId = id;
            currentName = name;
            editor.SetAddMode(true);
            editor.SelectUnit(id, false);
            UpdateTitle();
        }

        void CancelBrush()
        {
            currentId = null;
            currentName = null;
            foreach (Button button in iconButtons.Values)
            {
                SetSelectedVisual(button, false);
            }
            editor.CancelUnitBrush();
            UpdateTitle();
        }

        void RebuildSections()
        {
            foreach (Node child in sections.GetChildren())
            {
                sections.RemoveChild(child);
                child.QueueFree();
            }
            iconButtons.Clear();

            if (objects == null)
            {
                return;
            }

            var bySub = new Dictionary<string, List<ObjectTreeEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectTreeEntry entry in objects.Tree(ObjectCategory.Unit))
            {
                if (!visibleIds.Contains(entry.Id)
                    && !(objects.IsCustom(ObjectCategory.Unit, entry.Id)))
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(selectedRace)
                    && !string.Equals(entry.Race, selectedRace, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string baseId = objects.Index.ResolveBaseId(entry.Id);
                bool campaign = campaignById.TryGetValue(baseId, out bool flag) && flag;
                if (campaignUnits != campaign)
                {
                    continue;
                }
                if (!bySub.TryGetValue(entry.Sub, out List<ObjectTreeEntry> entries))
                {
                    entries = new List<ObjectTreeEntry>();
                    bySub[entry.Sub] = entries;
                }
                entries.Add(entry);
            }

            foreach (string sub in new[] { "unit", "hero", "building", "special" })
            {
                if (!bySub.TryGetValue(sub, out List<ObjectTreeEntry> entries) || entries.Count == 0)
                {
                    continue;
                }
                entries.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
                if (sub != "unit")
                {
                    sections.AddChild(W.L(SubLabel(sub), 12, UiTheme.HeaderText));
                }
                var grid = W.Grid(6, 2);
                foreach (ObjectTreeEntry entry in entries)
                {
                    Texture2D icon = UnitIcon(objects, entry.Id);
                    var button = new Button
                    {
                        Icon = icon,
                        TooltipText = $"{entry.Name}\n{entry.Id}",
                        ExpandIcon = false,
                        FocusMode = Control.FocusModeEnum.None,
                        CustomMinimumSize = new Vector2(42, 42),
                    };
                    button.AddThemeConstantOverride("icon_max_width", 40);
                    SetSelectedVisual(button, entry.Id == currentId);
                    ObjectTreeEntry captured = entry;
                    button.Pressed += () => SelectUnit(captured.Id, captured.Name);
                    iconButtons[entry.Id] = button;
                    grid.AddChild(button);
                }
                sections.AddChild(grid);
            }
        }

        raceCombo.ItemSelected += index =>
        {
            if (index < 0)
            {
                return;
            }
            CancelBrush();
            selectedRace = raceCombo.GetItemMetadata((int)index).AsString();
            RebuildSections();
        };
        modeCombo.ItemSelected += index =>
        {
            CancelBrush();
            campaignUnits = index == 1;
            RebuildSections();
        };

        RebuildSections();
        UpdateTitle();
        if (editor != null)
        {
            void OnChanged()
            {
                if (!string.IsNullOrEmpty(editor.SelectedId) && currentId == null)
                {
                    CancelBrush();
                }
            }
            editor.Changed += OnChanged;
            status.TreeExiting += () => editor.Changed -= OnChanged;
        }
        return root;
    }

    private static string SubLabel(string sub)
    {
        return sub switch
        {
            "hero" => "英雄",
            "building" => "建筑",
            "special" => "特殊",
            _ => "单位",
        };
    }

    private static StyleBoxFlat UnitIconStyle(Color border, int radius)
    {
        StyleBoxFlat box = UiTheme.Box(new Color(0, 0, 0, 0), border, radius);
        box.ContentMarginLeft = 1;
        box.ContentMarginRight = 1;
        box.ContentMarginTop = 1;
        box.ContentMarginBottom = 1;
        return box;
    }

    private static Texture2D UnitIcon(ObjectEditorController objects, string id)
    {
        string art = objects.IconPath(ObjectCategory.Unit, id);
        string path = ModelLibrary.FindImage(art);
        if (path == null)
        {
            return W.Icon("units32x32");
        }
        if (UnitIconCache.TryGetValue(path, out Texture2D cached))
        {
            return cached;
        }
        Texture2D texture = GD.Load<Texture2D>(path);
        UnitIconCache[path] = texture;
        return texture;
    }

    private static string ResolvePlayerName(string name, WtsDocument wts, int id)
    {
        if (!string.IsNullOrWhiteSpace(name) && name.StartsWith("TRIGSTR_", StringComparison.OrdinalIgnoreCase))
        {
            int stringId = W3iInfo.ExtractStringId(name);
            string resolved = stringId >= 0 ? wts?.Get(stringId) : null;
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                return resolved;
            }
        }
        return string.IsNullOrWhiteSpace(name) ? $"玩家 {id + 1}" : name;
    }

    private static Color PlayerColor(uint id)
    {
        return id switch
        {
            0 => Color.FromHtml("ff0303"),
            1 => Color.FromHtml("0042ff"),
            2 => Color.FromHtml("1ce6b9"),
            3 => Color.FromHtml("540081"),
            4 => Color.FromHtml("fffc00"),
            5 => Color.FromHtml("fe8a0e"),
            6 => Color.FromHtml("20c000"),
            7 => Color.FromHtml("e55bb0"),
            8 => Color.FromHtml("959697"),
            9 => Color.FromHtml("7eb1f3"),
            10 => Color.FromHtml("4d2903"),
            11 => Color.FromHtml("167e0e"),
            24 => Color.FromHtml("9c0000"),
            27 => Color.FromHtml("6b6b6b"),
            _ => Color.FromHtml("959697"),
        };
    }

    private static string PlayerColorName(uint id)
    {
        return id switch
        {
            0 => "红色",
            1 => "蓝色",
            2 => "青色",
            3 => "紫色",
            4 => "黄色",
            5 => "橙色",
            6 => "绿色",
            7 => "粉色",
            8 => "灰色",
            9 => "浅蓝",
            10 => "棕色",
            11 => "深绿",
            24 => "中立敌对",
            27 => "中立被动",
            _ => "灰色",
        };
    }

    public static Control BuildItems(UnitEditController editor)
{
    var root = W.Col(6);
    root.AddChild(W.Dim("选物品后开「添加物品」:左键连续放置;关掉则左键点选 · Delete 删除"));

    var classCombo = W.Combo();
    classCombo.AddItem("全部类型");
    classCombo.SetItemMetadata(0, "");
    IReadOnlyList<(string Key, string Name)> classes = ItemPaletteData.Classes();
    for (int index = 0; index < classes.Count; index++)
    {
        classCombo.AddItem(classes[index].Name);
        classCombo.SetItemMetadata(index + 1, classes[index].Key);
    }
    root.AddChild(classCombo);

    var addButton = W.B("添加物品", "doodads32x32", "开:左键在点击处放置;关:左键点选已有物品", true);
    addButton.ButtonPressed = editor?.AddMode ?? true;
    addButton.Toggled += on => editor?.SetAddMode(on);
    root.AddChild(addButton);

    var search = W.Edit("搜索物品...");
    root.AddChild(search);

    var list = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
    root.AddChild(list);

    var rows = ItemPaletteData.Rows();
    var visible = new List<ItemPaletteRow>();
    string selectedName = "";

    void Refresh()
    {
        visible.Clear();
        string query = search.Text.Trim();
        string itemClass = classCombo.GetItemMetadata(classCombo.Selected).AsString();
        foreach (ItemPaletteRow row in rows)
        {
            if (!string.IsNullOrEmpty(itemClass)
                && !string.Equals(row.Class, itemClass, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (query.Length > 0
                && row.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                && row.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }
            visible.Add(row);
        }

        visible.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        list.Clear();
        foreach (ItemPaletteRow row in visible)
        {
            list.AddItem($"{row.Name}   {row.Id}");
        }
    }

    list.ItemSelected += index =>
    {
        if (editor == null || index < 0 || index >= visible.Count)
        {
            return;
        }
        ItemPaletteRow row = visible[(int)index];
        selectedName = row.Name;
        editor.SelectItem(row.Id);
    };
    search.TextChanged += _ => Refresh();
    classCombo.ItemSelected += _ => Refresh();
    Refresh();
    if (editor != null && visible.Count > 0)
    {
        list.Select(0);
        selectedName = visible[0].Name;
        editor.SelectItem(visible[0].Id);
    }

    var footer = W.Row(6);
    var status = W.Dim("");
    var deleteButton = W.B("删除选中", "exit32x32");
    deleteButton.Pressed += () => editor?.DeleteSelected();
    footer.AddChild(deleteButton);
    footer.AddChild(status);
    root.AddChild(footer);

    void UpdateStatus()
    {
        string name = string.IsNullOrEmpty(selectedName) ? (editor?.SelectedId ?? "-") : selectedName;
        string mode = editor == null ? "" : editor.AddMode ? "放置" : "选择";
        status.Text = $"{mode}:{name} · 地图内 {editor?.ItemCount ?? 0} 个物品";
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
