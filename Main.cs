using Godot;
using System;
using System.Diagnostics;
using System.IO;
using WorldEdit.Core.Edit;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.Core.Tools;
using WorldEdit.Edit;
using WorldEdit.World;

namespace WorldEdit;

public partial class Main : Control
{
    private Ribbon _ribbon;
    private ViewportPanel _view;
    private Window _paletteWindow;
    private Window _currentWindow;
    private MinimapPanel _minimap;

    private Label _lblMap;
    private Label _lblBrush;
    private Label _lblCoord;
    private Label _lblFps;
    private Label _lblHint;

    private PanelContainer _toast;
    private Label _toastLabel;
    private double _toastLeft;

    private string _paletteId;
    private bool _pathingGroundVisibleBefore;
    private double _fpsTimer;
    private int _fpsFrames;
    private int _frames;

    private bool _cameraTest;
    private bool _tooltipProbe;
    private string _startupMap;
    private string _terrainEditTest;
    private bool _smokePending;
    private string _startupScene;
    private bool _noBrush;
    private string _pendingWindow;
    private float _startupDistance = -1f;
    private Vector2 _startupFocus = new Vector2(-1f, -1f);
    private Vector3? _startupCamera;
    private float _startupYaw = float.NaN;
    private float _startupPitch = float.NaN;
    private bool _startupMinimap = true;
    private bool _startupLighting = true;
    private float _startupFov;
    private string _reopenPath;
    private MapDocument _currentMap;
    private TerrainEditController _terrainEditor;
    private UnitEditController _unitEditor;
    private DoodadEditController _doodadEditor;
    private PathingEditController _pathingEditor;
    private RegionEditController _regionEditor;
    private ObjectEditor.ObjectEditorController _objectEditor;
    private string _mapDisplayName = "未打开地图";
    private string _lastTitle;
    private bool _checkTabs;
    private int _probeFrame;
    private int _probeTab;
    private string _shotPath;
    private string _selectUnitId;
    private bool _shotView;
    private Vector2I _viewSize;
    private int _shotFrames = 24;
    private bool _hotkeyTest;
    private bool _doodadBrushCheck;
    private bool _itemBrushCheck;
    private bool _unitPlaceCheck;
    private string _clickCheck;
    private string _deleteDoodadCheck;
    private bool _pressOpenCheck;
    private bool _flattenCliffCheck;
    private bool _brushProbe;
    private bool _marqueeCheck;
    private bool _tilesetLiveCheck;

    public override void _Ready()
    {

        Assets.ExternalAssets.Mount();

        ThemeDB.FallbackFont = UiTheme.Font;
        ThemeDB.FallbackFontSize = 12;

        Theme = UiTheme.Build();
        BuildUi();

        Stub.Fired += OnStubFired;

        ParseCommandLine();

        if (_terrainEditTest != null)
        {
            TerrainEditProbe.Run(Core.Tools.CliPath.Resolve(_terrainEditTest));
            GetTree().Quit();
            return;
        }

        if (_hotkeyTest)
        {
            HotkeyProbe.Run(this);
            GetTree().Quit();
            return;
        }

        if (_tooltipProbe)
        {
            BuildTooltipProbe();
        }

        if (_shotPath != null)
        {
            GetTree().CreateTimer(30).Timeout += () =>
            {
                GD.Print("[SHOT] watchdog timeout, quitting");
                GetTree().Quit();
            };
        }
    }

    public void RunHotkeyInputProbe() => HotkeyProbe.RunInputPath(this);

    private void RunMarqueeCheck()
    {
        if (_currentMap == null || _view == null)
        {
            GD.Print("[MARQUEE] 没有地图");
            return;
        }
        var full = new Rect2(Vector2.Zero, _view.Size);
        int units = _view.PickUnitsInRect(full).Count;
        int doodads = _view.PickDoodadsInRect(full).Count;
        _unitEditor?.SelectInRect(full, false);
        int unitSelected = _unitEditor?.Selection.Count ?? 0;
        _doodadEditor?.SelectInRect(full, false);
        int doodadSelected = _doodadEditor?.Selection.Count ?? 0;
        bool rings = _view.UnitSelectionVisible;
        _view.BeginMarquee(new Vector2(120f, 140f));
        bool active = _view.UpdateMarquee(new Vector2(_view.Size.X * 0.75f, _view.Size.Y * 0.8f));
        GD.Print($"[MARQUEE] 视口 {_view.Size} 单位节点 {units} 装饰物节点 {doodads} "
            + $"单位框选 {unitSelected} 装饰物框选 {doodadSelected} 选中圈={(rings ? "有" : "无")} 框选矩形={(active ? "有" : "无")}");
        GD.Print($"[MARQUEE] 结论={(active && rings ? "通过" : "失败")}");
        _unitEditor.SetAddMode(true);
        _unitEditor.Placing = true;
        Vector3 ghost = new(-_view.TargetTile.X * MapWorldBuilder.CellSize, _view.TargetHeight,
            _view.TargetTile.Y * MapWorldBuilder.CellSize);
        string color0 = GhostTeamColor(ghost, 0);
        string color1 = GhostTeamColor(ghost, 1);
        _unitEditor.SetPlayer(0);
        OnUnitBrushChanged();
        string expect0 = "#" + UnitTeamColor.ColorOf(0).ToHtml(false);
        string expect1 = "#" + UnitTeamColor.ColorOf(1).ToHtml(false);
        bool ghostOk = color0 == expect0 && color1 == expect1 && color0 != color1;
        GD.Print($"[GHOST] 建造虚影队伍色 玩家0={color0} 玩家1={color1} 期望={expect0}/{expect1} "
            + $"结论={(ghostOk ? "通过" : "失败")}");
    }

    private string GhostTeamColor(Vector3 position, uint player)
    {
        _unitEditor.SetPlayer(player);
        OnUnitBrushChanged();
        _view.ClearUnitBrushPreview();
        _view.SetUnitBrushPreview("hfoo", false, Mathf.Pi * 1.5f, position);
        Node3D ghostNode = _view.FindChild("UnitBrushPreview", true, false) as Node3D;
        if (ghostNode == null)
        {
            return "none";
        }
        foreach (Node child in ghostNode.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.GetSurfaceOverrideMaterial(surface) is ShaderMaterial material
                    && material.GetShaderParameter("use_team_color").AsBool())
                {
                    return "#" + material.GetShaderParameter("team_color").AsColor().ToHtml(false);
                }
            }
        }
        return "none";
    }

    private void RunBrushProbe()
    {
        if (_currentMap?.Terrain == null || _terrainEditor == null)
        {
            GD.Print("[BRUSHPROBE] 没有地形");
            return;
        }

        W3eTerrain terrain = _currentMap.Terrain;
        int w = terrain.Width - 1;
        int h = terrain.Height - 1;
        int target = terrain.GroundTextures.Count > 1 ? 1 : 0;
        TerrainBrushSettings settings = _terrainEditor.Settings;
        settings.ApplyTexture = true;
        settings.ApplyHeight = false;
        settings.ApplyCliff = false;
        settings.ApplyBlight = false;
        settings.Shape = TerrainBrushShape.Circle;
        settings.Size = 5;
        settings.GroundTileId = terrain.GroundTextures[target];

        (string Name, Vector2I Tile)[] spots =
        {
            ("下1/6", new Vector2I(w / 4, h / 6)),
            ("中1/2", new Vector2I(w / 4, h / 2)),
            ("上5/6", new Vector2I(w / 4, 5 * h / 6)),
            ("右上", new Vector2I(3 * w / 4, 5 * h / 6)),
            ("右下", new Vector2I(3 * w / 4, h / 6)),
        };

        foreach ((string name, Vector2I tile) in spots)
        {
            int index = tile.Y * terrain.Width + tile.X;
            byte before = (byte)(terrain.Corners[index].TextureFlags & 0x0F);
            _terrainEditor.BeginStroke(tile);
            _terrainEditor.EndStroke();
            byte after = (byte)(terrain.Corners[index].TextureFlags & 0x0F);
            GD.Print($"[BRUSHPROBE] {name} 格({tile.X},{tile.Y}) 纹理 {before} -> {after} 改变={before != after}");
        }
    }

    private void RunFlattenCliffCheck()
    {
        if (_currentMap?.Terrain == null || _terrainEditor == null)
        {
            GD.Print("[FLATTEN] 没有地形");
            return;
        }

        W3eTerrain terrain = _currentMap.Terrain;
        int width = terrain.Width;
        Vector2I found = new(-1, -1);
        for (int radius = 0; radius < 40 && found.X < 0; radius++)
        {
            for (int y = terrain.Height / 2 - radius; y <= terrain.Height / 2 + radius && found.X < 0; y++)
            {
                for (int x = width / 2 - radius; x <= width / 2 + radius && found.X < 0; x++)
                {
                    if (x < 2 || y < 2 || x >= width - 3 || y >= terrain.Height - 3)
                    {
                        continue;
                    }
                    int min = int.MaxValue;
                    int max = int.MinValue;
                    for (int dy = 0; dy <= 1; dy++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int layer = terrain.Corners[(y + dy) * width + x + dx].LayerHeight;
                            min = Math.Min(min, layer);
                            max = Math.Max(max, layer);
                        }
                    }
                    if (max - min >= 2)
                    {
                        found = new Vector2I(x, y);
                    }
                }
            }
        }

        if (found.X < 0)
        {
            GD.Print("[FLATTEN] 没找到悬崖格");
            return;
        }

        _view.FocusOn(new Vector2(found.X, found.Y));
        _view.SetDistance(1100f);
        TerrainBrushSettings settings = _terrainEditor.Settings;
        settings.ApplyTexture = false;
        settings.ApplyHeight = false;
        settings.ApplyCliff = true;
        settings.ApplyBlight = false;
        settings.CliffMode = TerrainCliffMode.Level;
        settings.Shape = TerrainBrushShape.Circle;
        settings.Size = 7;
        _terrainEditor.BeginStroke(found);
        _terrainEditor.EndStroke();
        GD.Print($"[FLATTEN] 压平悬崖格 ({found.X},{found.Y}) 完成");
    }

    private void RunPressOpen()
    {
        foreach (Node node in _ribbon.FindChildren("*", "Button", true, false))
        {
            if (node is not Button button || button.Text != "打开")
            {
                continue;
            }
            Vector2 center = button.GetGlobalRect().Position + button.Size * 0.5f;
            DisplayServer.WindowMoveToForeground(GetWindow().GetWindowId());
            GetWindow().GrabFocus();
            Input.WarpMouse(center);
            GetViewport().PushInput(new InputEventMouseMotion { Position = center, GlobalPosition = center });
            GetTree().CreateTimer(0.9).Timeout += () => ClickOpenButton(center);
            GD.Print($"[PRESS-OPEN] 悬停 {button.Text} 于 {center}");
            return;
        }
        GD.Print("[PRESS-OPEN] 没找到按钮");
    }

    private void ClickOpenButton(Vector2 center)
    {
        {
            GetViewport().PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                ButtonMask = MouseButtonMask.Left,
                Pressed = true,
                Position = center,
                GlobalPosition = center,
            });
            GetViewport().PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Pressed = false,
                Position = center,
                GlobalPosition = center,
            });
            GD.Print($"[PRESS-OPEN] 点击于 {center}");
        }
    }

    private void BuildTooltipProbe()
    {

        Button owner = null;
        foreach (var n in _ribbon.FindChildren("*", "Button", true, false))
        {
            if (n is Button b && !string.IsNullOrEmpty(b.TooltipText))
            {
                owner = b;
                break;
            }
        }
        if (owner == null)
        {
            GD.Print("[TIP] 没找到带 Tooltip 的按钮");
            return;
        }

        var popup = new PopupPanel { ThemeTypeVariation = "TooltipPanel", Visible = false };
        var text = new Label { ThemeTypeVariation = "TooltipLabel", Text = "新建空白地图（打桩）" };
        popup.AddChild(text);
        owner.AddChild(popup);

        var sb = popup.GetThemeStylebox("panel");
        string panel = sb is StyleBoxFlat flat
            ? $"bg={flat.BgColor} border={flat.BorderColor}"
            : sb?.GetType().Name ?? "null";
        var font = text.GetThemeFont("font");
        GD.Print($"[TIP] 弹出层解析: panel {panel} | text={text.GetThemeColor("font_color")} | font={font?.GetFontName()} 有中文={font?.HasChar('新')}");

        var visual = new PanelContainer { ThemeTypeVariation = "TooltipPanel", Position = new Vector2(430, 250) };
        AddChild(visual);
        visual.AddChild(new Label { ThemeTypeVariation = "TooltipLabel", Text = "新建空白地图（打桩）" });
    }

    private void BuildUi()
    {
        var bg = new ColorRect { Color = UiTheme.WindowBg, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var root = new VBoxContainer();
        root.SetAnchorsPreset(LayoutPreset.FullRect);
        root.AddThemeConstantOverride("separation", 0);
        AddChild(root);

        _ribbon = new Ribbon();
        root.AddChild(_ribbon);

        var mainArea = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        mainArea.AddThemeConstantOverride("separation", 0);
        root.AddChild(mainArea);

        var viewWrap = new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ClipContents = true,
        };
        mainArea.AddChild(viewWrap);

        _view = new ViewportPanel();
        _view.SetAnchorsPreset(LayoutPreset.FullRect);
        _view.CursorMoved += OnCursorMoved;
        _view.BrushPressed += OnBrushPressed;
        _view.BrushDragged += OnBrushDragged;
        _view.BrushReleased += OnBrushReleased;
        _view.WorldPressed += OnWorldPressed;
        _view.WorldDragged += OnWorldDragged;
        _view.WorldReleased += OnWorldReleased;
        _view.MarqueeReleased += OnMarqueeReleased;
        _view.WheelHandler = OnViewWheel;
        _ribbon.MinimapToggled += SetMinimapVisible;
        _ribbon.LightingToggled += _view.SetLighting;
        _ribbon.UnitsToggled += on =>
        {
            _view.SetUnitsVisible(on);
            ShowToast(on ? "显示单位" : "隐藏单位");
        };
        _ribbon.DoodadsToggled += on =>
        {
            _view.SetDoodadsVisible(on);
            ShowToast(on ? "显示装饰物" : "隐藏装饰物");
        };
        _ribbon.ParticlesToggled += on =>
        {
            _view.SetParticlesVisible(on);
            ShowToast(on ? "显示粒子" : "隐藏粒子");
        };
        _ribbon.WaterToggled += on =>
        {
            _view.SetWaterVisible(on);
            ShowToast(on ? "显示水面" : "隐藏水面");
        };
        _ribbon.ShadowToggled += on =>
        {
            _view.SetShadowVisible(on);
            ShowToast(on ? "显示地形阴影" : "隐藏地形阴影");
        };
        _ribbon.PathingToggled += (layer, on) =>
        {
            _view.SetPathingVisible(layer, on);
            ShowToast($"{ViewportPanel.LayerName(layer)}寻路 {(on ? "开" : "关")}");
        };
        _ribbon.WireframeToggled += _view.SetWireframe;
        _ribbon.GridToggled += SetGridVisible;
        _view.CameraChanged += UpdateWindowTitle;
        viewWrap.AddChild(_view);
        _ribbon.SetUnitsToggle(_view.UnitsVisible);
        _ribbon.SetDoodadsToggle(_view.DoodadsVisible);
        _ribbon.SetParticlesToggle(_view.ParticlesVisible);
        _ribbon.SetWaterToggle(_view.WaterVisible);
        _ribbon.SetShadowToggle(_view.ShadowVisible);
        _ribbon.SetPathingToggle(PathingLayer.Ground, _view.PathingVisible(PathingLayer.Ground));
        _ribbon.SetPathingToggle(PathingLayer.Building, _view.PathingVisible(PathingLayer.Building));
        _ribbon.SetPathingToggle(PathingLayer.Flying, _view.PathingVisible(PathingLayer.Flying));
        _ribbon.SetWireframeToggle(_view.Wireframe);

        _minimap = new MinimapPanel();
        _minimap.SetAnchorsPreset(LayoutPreset.TopLeft);
        _minimap.Position = new Vector2(10, 10);
        _minimap.MapClicked += tile => _view.FocusOn(tile);
        viewWrap.AddChild(_minimap);

        BuildStatusBar(root);
        BuildToast(viewWrap);
        ApplyBrushState();

    }

    private static readonly bool ShowStatusBar = false;

    private void BuildStatusBar(Control parent)
    {
        if (!ShowStatusBar)
        {
            return;
        }
        var bar = new PanelContainer { CustomMinimumSize = new Vector2(0, 26) };
        var sb = UiTheme.Box(UiTheme.PanelAlt, UiTheme.Border, 0);
        sb.ContentMarginLeft = 8;
        sb.ContentMarginRight = 8;
        sb.ContentMarginTop = 2;
        sb.ContentMarginBottom = 2;
        bar.AddThemeStyleboxOverride("panel", sb);

        var row = W.Row(14);
        _lblMap = W.L("地图：未打开（打桩）", 11, UiTheme.TextDim);
        _lblBrush = W.L("笔刷：圆形 · 5", 11, UiTheme.TextDim);
        _lblCoord = W.L("坐标：—", 11, UiTheme.TextDim);
        _lblHint = W.L("就绪", 11, Color.FromHtml("3d7a35"));
        _lblFps = W.L("60 FPS", 11, UiTheme.TextDim);

        row.AddChild(_lblMap);
        row.AddChild(W.Dim("│", 11));
        row.AddChild(_lblBrush);
        row.AddChild(W.Dim("│", 11));
        row.AddChild(_lblCoord);
        row.AddChild(W.Dim("│", 11));
        row.AddChild(_lblHint);
        row.AddChild(W.Spacer());
        row.AddChild(_lblFps);

        bar.AddChild(row);
        parent.AddChild(bar);
    }

    private void BuildToast(Control parent)
    {
        _toast = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        var sb = UiTheme.Box(Color.FromHtml("fffef7"), UiTheme.BorderLight, 4);
        sb.ContentMarginLeft = 14;
        sb.ContentMarginRight = 14;
        sb.ContentMarginTop = 7;
        sb.ContentMarginBottom = 7;
        _toast.AddThemeStyleboxOverride("panel", sb);

        _toastLabel = W.L("", 12);
        _toast.AddChild(_toastLabel);
        _toast.SetAnchorsPreset(LayoutPreset.CenterBottom);
        _toast.GrowHorizontal = GrowDirection.Both;
        _toast.GrowVertical = GrowDirection.Begin;
        _toast.OffsetBottom = -28;
        _toast.OffsetTop = -60;
        parent.AddChild(_toast);
    }

    private static readonly (string Id, string Label)[] BrushPages =
    {
        ("terrain", "地形面板"),
        ("pathing", "寻路面板"),
        ("units", "单位面板"),
        ("doodads", "地形装饰物面板"),
        ("regions", "区域面板"),
    };

    private OptionButton _paletteCombo;
    private VBoxContainer _paletteHost;
    private bool _paletteSwitching;
    private bool _paletteItemMode;

    private void OpenPalette(string id)
    {
        string target = id == "items" ? "units" : id;
        bool known = false;
        foreach ((string pageId, _) in BrushPages)
        {
            if (pageId == target)
            {
                known = true;
                break;
            }
        }
        if (!known)
        {
            target = "terrain";
        }
        bool itemMode = id == "items";

        if (_paletteWindow != null && IsInstanceValid(_paletteWindow))
        {
            if (_paletteId == target && !itemMode)
            {
                ClosePalette();
                return;
            }
            ClosePalette();
        }

        var win = new Window
        {
            Title = "工具面板",
            Size = new Vector2I(360, 740),
            Exclusive = false,
            AlwaysOnTop = true,
            Theme = UiTheme.Build(),
        };
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(LayoutPreset.FullRect);
        var sb = UiTheme.Box(UiTheme.PanelBg, UiTheme.Border, 0);
        sb.ContentMarginLeft = 6;
        sb.ContentMarginRight = 6;
        sb.ContentMarginTop = 6;
        sb.ContentMarginBottom = 6;
        panel.AddThemeStyleboxOverride("panel", sb);

        var col = W.Col(4);
        _paletteCombo = W.Combo();
        foreach ((string pageId, string label) in BrushPages)
        {
            _paletteCombo.AddItem(label);
            _paletteCombo.SetItemMetadata(_paletteCombo.ItemCount - 1, pageId);
        }
        _paletteCombo.ItemSelected += index =>
        {
            if (_paletteSwitching || index < 0)
            {
                return;
            }
            string pageId = _paletteCombo.GetItemMetadata((int)index).AsString();
            SwitchBrushPage(pageId, false);
        };
        col.AddChild(_paletteCombo);

        _paletteHost = W.Col(4);
        _paletteHost.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        col.AddChild(_paletteHost);

        panel.AddChild(col);
        win.AddChild(panel);
        win.CloseRequested += ClosePalette;
        AddChild(win);

        var main = GetWindow();
        win.Position = new Vector2I(
            main.Position.X + main.Size.X - win.Size.X - 10,
            main.Position.Y + 116 + 29);
        _paletteWindow = win;
        BringToFront(win);

        SwitchBrushPage(target, itemMode);
    }

    private void SwitchBrushPage(string id, bool itemMode)
    {
        _paletteId = id;
        _paletteItemMode = itemMode;
        _paletteSwitching = true;
        for (int index = 0; index < _paletteCombo.ItemCount; index++)
        {
            if (_paletteCombo.GetItemMetadata(index).AsString() == id)
            {
                _paletteCombo.Selected = index;
                break;
            }
        }
        _paletteSwitching = false;

        foreach (Node child in _paletteHost.GetChildren())
        {
            _paletteHost.RemoveChild(child);
            child.QueueFree();
        }

        if (id == "pathing")
        {
            _pathingGroundVisibleBefore = _view.PathingVisible(PathingLayer.Ground);
            _view.SetPathingVisible(PathingLayer.Ground, true);
            _ribbon.SetPathingToggle(PathingLayer.Ground, true);
        }
        ApplyBrushState();

        Control page = null;
        switch (id)
        {
            case "terrain":
            {
                Control strip = Palettes.BuildTerrainRibbon(_terrainEditor);
                if (strip != null)
                {
                    _paletteHost.AddChild(WrapBrushStrip(strip));
                }
                page = Palettes.BuildTerrain(_terrainEditor);
                break;
            }
            case "doodads":
            {
                Control strip = Palettes.BuildDoodadRibbon(_doodadEditor);
                if (strip != null)
                {
                    _paletteHost.AddChild(WrapBrushStrip(strip));
                }
                page = Palettes.BuildDoodads(_doodadEditor);
                break;
            }
            case "units":
                page = Palettes.BuildUnits(_unitEditor, _objectEditor, itemMode);
                break;
            case "pathing":
                page = Palettes.BuildPathing(_pathingEditor);
                break;
            case "regions":
                page = Palettes.BuildRegions(_regionEditor);
                break;
        }
        if (page != null)
        {
            page.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _paletteHost.AddChild(page);
        }
    }

    private void ShowBrushPanel()
    {
        if (_paletteWindow != null && IsInstanceValid(_paletteWindow))
        {
            BringToFront(_paletteWindow);
            return;
        }
        OpenPalette("terrain");
    }

    private static Control WrapBrushStrip(Control strip)
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 74),
        };
        scroll.AddChild(strip);
        return scroll;
    }


    private void ClosePalette()
    {
        string closing = _paletteId;
        _paletteId = null;
        _unitEditor?.EndUnitDrag();
        _terrainEditor?.CancelStroke();
        if (closing == "pathing" && !_pathingGroundVisibleBefore)
        {
            _view.SetPathingVisible(PathingLayer.Ground, false);
            _ribbon.SetPathingToggle(PathingLayer.Ground, false);
        }
        _pathingGroundVisibleBefore = false;
        ApplyBrushState();
        _paletteHost = null;
        _paletteCombo = null;

        if (_paletteWindow != null && IsInstanceValid(_paletteWindow))
        {
            var win = _paletteWindow;
            _paletteWindow = null;
            RemoveChild(win);
            win.QueueFree();
        }
        _paletteWindow = null;
    }

    private void ApplyBrushState()
    {
        bool placingUnits = _paletteId == "units";
        if (_unitEditor != null)
        {
            _unitEditor.Placing = placingUnits;
            if (!placingUnits)
            {
                _unitEditor.CancelUnitBrush();
            }
        }
        if (_doodadEditor != null)
        {
            _doodadEditor.Placing = _paletteId == "doodads";
        }
        if (_pathingEditor != null)
        {
            _pathingEditor.Placing = _paletteId == "pathing";
        }
        if (_regionEditor != null)
        {
            _regionEditor.Placing = _paletteId == "regions";
            if (_paletteId != "regions")
            {
                _regionEditor.CancelPlace();
                _view.SetRegionPreview(null);
            }
        }
        if (_paletteId != "pathing")
        {
            _view.HidePathingBrushPreview();
        }
        if (_paletteId != "doodads")
        {
            _view.HideDoodadBrushPreview();
        }
        _view.SetBrushCursorEnabled(_paletteId == "terrain");
        OnUnitBrushChanged();
        GD.Print($"[BRUSH] 当前笔刷={_paletteId ?? "无"} 地形={SwitchLabel(_paletteId == "terrain")} "
            + $"单位={SwitchLabel(placingUnits)} 装饰物={SwitchLabel(_paletteId == "doodads")} "
            + $"寻路={SwitchLabel(_paletteId == "pathing")}");
    }

    private static string SwitchLabel(bool on) => on ? "开" : "关";

    private void OpenWindow(string id)
    {
        CloseWindow();

        Window host;
        switch (id)
        {
            case "newmap":
            {
                Windows.NewMapView view = Windows.NewMap();
                host = Windows.Host("新建地图", new Vector2I(460, 320), view.Root,
                    Windows.Footer(() =>
                    {
                        CloseWindow();
                        StartNewMapFileDialog(view);
                    }, CloseWindow), CloseWindow);
                break;
            }
            case "mapinfo":
            {
                Windows.MapInfoView view = Windows.MapInfo(_currentMap);
                host = Windows.Host("地图信息", new Vector2I(720, 560), view.Root,
                    Windows.Footer(() =>
                    {
                        view.Apply?.Invoke();
                        ApplyMapName(_currentMap.MapName);
                        ShowToast("地图信息已应用");
                        GD.Print($"[MAP] 地图信息已应用 名称={_currentMap.MapName}");
                        CloseWindow();
                    }, CloseWindow), CloseWindow);
                break;
            }
            case "trigger":
            {
                var body = Windows.TriggerEditor();
                host = Windows.Host("触发器编辑器", new Vector2I(1000, 640), body, null, CloseWindow, modal: false);
                break;
            }
            case "import":
            {
                var body = Windows.ImportManager(_currentMap, _objectEditor, OpenObjectSelection);
                host = Windows.Host("导入管理器", new Vector2I(940, 620), body, null, CloseWindow, modal: false);
                break;
            }
            case "settings":
            {
                var body = Windows.Settings(_view);
                host = Windows.Host("设置", new Vector2I(560, 470), body,
                    Windows.Footer(() =>
                    {
                        ShowToast("设置已应用");
                        CloseWindow();
                    }, CloseWindow), CloseWindow);
                break;
            }
            case "tilesetter":
            {
                if (_currentMap?.Terrain == null)
                {
                    ShowToast("还没有打开地图");
                    return;
                }
                Windows.TilesetEditorView editor = Windows.TilesetEditor(_currentMap.Terrain, ApplyGroundTextures);
                host = Windows.Host("修改地形集", new Vector2I(760, 560), editor.Root,
                    Windows.Footer(() => { if (editor.Commit()) CloseWindow(); }, CloseWindow), CloseWindow);
                break;
            }
            case "tilepather":
            {
                if (_currentMap?.Terrain == null)
                {
                    ShowToast("还没有打开地图");
                    return;
                }
                var body = Windows.TilePatherEditor(_currentMap.Terrain, _terrainEditor.TilePathing);
                host = Windows.Host("瓦片寻路", new Vector2I(660, 420), body,
                    Windows.Footer(CloseWindow, CloseWindow), CloseWindow);
                break;
            }
            case "heightmap":
            {
                if (_currentMap?.Terrain == null)
                {
                    ShowToast("还没有打开地图");
                    return;
                }
                var body = Windows.HeightmapImport(_currentMap.Terrain, BeginHeightmapPick);
                host = Windows.Host("导入高度图", new Vector2I(520, 240), body,
                    Windows.Footer(CloseWindow, CloseWindow), CloseWindow);
                break;
            }
            case "objecteditor":
            {
                var body = Windows.ObjectEditor(_objectEditor);
                host = Windows.Host("对象编辑器", new Vector2I(1100, 700), body, null, CloseWindow, modal: false);
                break;
            }
            case "soundeditor":
            {
                var body = SoundEditorView.Build();
                host = Windows.Host("声音编辑器", new Vector2I(900, 640), body, null, CloseWindow, modal: false);
                break;
            }
            case "players":
            {
                var body = Windows.Players(_currentMap);
                host = Windows.Host("玩家与队伍", new Vector2I(980, 600), body, null, CloseWindow, modal: false);
                break;
            }
            case "model":
            {
                var body = Windows.ModelPreview();
                host = Windows.Host("模型预览（规划中）", new Vector2I(860, 620), body, null, CloseWindow, modal: false);
                break;
            }
            case "hierarchy":
            {
                var body = Windows.LayerTree(_unitEditor, _doodadEditor, _view);
                host = Windows.Host("层级树", new Vector2I(760, 640), body, null, CloseWindow, modal: false);
                break;
            }
            default:
                return;
        }

        AddChild(host);
        CenterOnMainWindow(host);
        BringToFront(host);
        _currentWindow = host;

        if (OS.GetEnvironment("WE_LAYOUT") == "1")
        {
            CallDeferred(nameof(DumpLayout));
        }
    }

    private void OpenObjectSelection(ObjectEditor.ObjectCategory category, string id)
    {
        if (_objectEditor == null)
        {
            ShowToast("先打开一张地图才能编辑对象");
            return;
        }
        _objectEditor.Select(category, id);
        OpenWindow("objecteditor");
    }

    private void CenterOnMainWindow(Window win)
    {
        var main = GetWindow();
        var offset = (main.Size - win.Size) / 2;
        win.Position = main.Position + offset;
    }

    private void BringToFront(Window win)
    {
        if (!win.Exclusive)
        {
            win.AlwaysOnTop = _mainActive;
        }
        int id = win.GetWindowId();
        int main = GetWindow().GetWindowId();
        if (id != main)
        {
            DisplayServer.WindowMoveToForeground(id);
        }
        win.GrabFocus();
    }

    private bool _mainActive = true;
    private bool _focusSeen;

    private void TickToolWindowFocus()
    {
        bool active = DisplayServer.WindowIsFocused(GetWindow().GetWindowId());
        if (!active)
        {
            foreach (Node node in FindChildren("*", "Window", true, false))
            {
                if (node is Window win && win.Visible && DisplayServer.WindowIsFocused(win.GetWindowId()))
                {
                    active = true;
                    break;
                }
            }
        }
        if (active)
        {
            _focusSeen = true;
        }
        else if (!_focusSeen)
        {
            return;
        }
        if (active == _mainActive)
        {
            return;
        }
        _mainActive = active;
        foreach (Node node in FindChildren("*", "Window", true, false))
        {
            if (node is Window win && !win.Exclusive)
            {
                win.AlwaysOnTop = active;
            }
        }
    }

    private void DumpLayout()
    {
        if (_currentWindow == null)
        {
            return;
        }
        GD.Print($"[LAYOUT] window={_currentWindow.Size}");
        foreach (var n in _currentWindow.FindChildren("*", "Control", true, false))
        {
            if (n is Control c && (c is Container || c is TabContainer || c.Name == "MapInfoTabs"))
            {
                GD.Print($"[LAYOUT] {c.GetType().Name,-16} name={c.Name,-14} size={c.Size} min={c.GetCombinedMinimumSize()} parent={c.GetParent()?.GetType().Name}");
            }
        }
    }

    private void CloseWindow()
    {
        if (_currentWindow == null)
        {
            return;
        }
        var win = _currentWindow;
        _currentWindow = null;
        Windows.UndoPad = null;
        RemoveChild(win);
        win.QueueFree();
    }

    private void OnStubFired(string id)
    {
        switch (id)
        {
            case "ui.terrain":
                OpenPalette("terrain");
                return;
            case "ui.brush":
                ShowBrushPanel();
                return;
            case "ui.doodads":
                OpenPalette("doodads");
                return;
            case "ui.pathing":
                OpenPalette("pathing");
                return;
            case "ui.units":
                OpenPalette("units");
                return;
            case "ui.items":
                OpenPalette("items");
                return;
            case "ui.regions":
                OpenPalette("regions");
                return;
            case "ui.mapinfo":
                OpenWindow("mapinfo");
                return;
            case "ui.trigger":
                OpenWindow("trigger");
                return;
            case "ui.import":
                OpenWindow("import");
                return;
            case "ui.settings":
                OpenWindow("settings");
                return;
            case "tools.import_heightmap":
                OpenWindow("heightmap");
                return;
            case "ui.tilesetter":
                OpenWindow("tilesetter");
                return;
            case "ui.tilepather":
                OpenWindow("tilepather");
                return;
            case "ui.objecteditor":
                OpenWindow("objecteditor");
                return;
            case "ui.soundeditor":
                OpenWindow("soundeditor");
                return;
            case "ui.players":
                OpenWindow("players");
                return;
            case "ui.hierarchy":
                OpenWindow("hierarchy");
                return;
            case "edit.undo":
                UndoTerrainEdit();
                return;
            case "edit.redo":
                RedoTerrainEdit();
                return;
            case "file.new":
                OpenWindow("newmap");
                return;
            case "file.open":
                ShowOpenMapDialog();
                return;
            case "file.save":
                SaveCurrentMap(false);
                return;
            case "file.save_as":
                SaveCurrentMap(true);
                return;
            case "file.test":
                TestCurrentMap();
                return;
            case "view.reset_camera":
                _view.ResetCamera();
                ShowToast("相机已重置");
                return;
            case "view.switch_camera":
                ShowToast("切换相机：打桩（当前只有轨道相机）");
                return;
        }

        ShowToast($"[打桩] {id}");
    }

    private void OpenMapFile(string path)
    {
        string resolvedPath = Core.Tools.CliPath.Resolve(path);
        DetachTerrainEditor();
        _view.UnloadMap();
        _minimap.ClearMap();
        _currentMap?.Release();
        _currentMap = null;
        ApplyMapName(null);
        GC.Collect();

        try
        {
            MapDocument document = MapDocument.Load(resolvedPath);
            _currentMap = document;
            _view.LoadMap(document);
            DetachUnitEditor();
            DetachRegionEditor();
            _terrainEditor = new TerrainEditController(document, _view);
            _terrainEditor.SettingsChanged += OnTerrainSettingsChanged;
            _terrainEditor.HistoryChanged += OnTerrainHistoryChanged;
            _unitEditor = new UnitEditController(document, _view);
            _view.ViewPlayer = _unitEditor.Player;
            _unitEditor.Changed += OnUnitBrushChanged;
            _doodadEditor = new DoodadEditController(document, _view);
            _pathingEditor = new PathingEditController(document, _view);
            _regionEditor = new RegionEditController(document, _view);
            _objectEditor = new ObjectEditor.ObjectEditorController(document);
            if (_selectUnitId != null && document.Units != null)
            {
                foreach (WorldEdit.Core.Formats.W3x.UnitPlacement placement in document.Units.Entries)
                {
                    if (placement.Id == _selectUnitId)
                    {
                        _view.ShowUnitSelection(placement);
                        GD.Print($"[SELECT] {_selectUnitId} tile=({placement.X / 128f:0},{placement.Y / 128f:0}) Z={placement.Z:0.00}");
                        break;
                    }
                }
            }
            OnTerrainSettingsChanged();
            OnTerrainHistoryChanged();
            if (_doodadBrushCheck)
            {
                _doodadBrushCheck = false;
                DoodadBrushCheck.Run(_doodadEditor, document, _view);
                GetTree().Quit();
                return;
            }
            if (_itemBrushCheck)
            {
                _itemBrushCheck = false;
                ItemBrushCheck.Run(_unitEditor, document);
                GetTree().Quit();
                return;
            }
            if (_unitPlaceCheck)
            {
                _unitPlaceCheck = false;
                RunUnitPlaceCheck(document);
                if (_shotPath == null)
                {
                    GetTree().Quit();
                }
            }
            if (_paletteId != null)
            {
                string reopen = _paletteItemMode ? "items" : _paletteId;
                ClosePalette();
                OpenPalette(reopen);
            }

            if (_clickCheck != null)
            {
                string target = _clickCheck;
                _clickCheck = null;
                GetTree().CreateTimer(0.25).Timeout += () => RunClickCheck(target);
            }

            if (_deleteDoodadCheck != null)
            {
                string target = _deleteDoodadCheck;
                _deleteDoodadCheck = null;
                GetTree().CreateTimer(0.25).Timeout += () => RunDeleteDoodadCheck(target);
            }

            if (document.Terrain != null)
            {
                _minimap.LoadMap(document);
            }

            string name = document.MapName;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = Path.GetFileNameWithoutExtension(resolvedPath);
            }
            ApplyMapName(name);

            GD.Print($"[MAP] 打开 {resolvedPath} 名称='{name}' 文件数={document.Entries.Count} 尺寸={document.Terrain?.Width}x{document.Terrain?.Height}");
            foreach (string warning in document.Warnings)
            {
                GD.PushWarning($"[MAP] 条目未能载入 {warning}");
            }
            ShowToast($"已打开 {name}");

            ApplyStartupView();

            if (_smokePending)
            {
                _smokePending = false;
                RunSmokeTest();
            }
        }
        catch (Exception e)
        {
            DetachTerrainEditor();
            _currentMap?.Release();
            _currentMap = null;
            GD.PushError($"[MAP] 打开失败 {resolvedPath}: {e.GetType().Name} {e.Message}");
            ShowToast($"打开失败：{e.Message}");
        }
    }

    private void OpenSceneFile(string path)
    {
        _view.LoadScene(path);
        ApplyMapName(Path.GetFileNameWithoutExtension(path));
        ApplyStartupView();
    }

    private void ApplyStartupView()
    {
        if (!float.IsNaN(_startupYaw) || !float.IsNaN(_startupPitch))
        {
            _view.SetOrbit(
                float.IsNaN(_startupYaw) ? _view.Yaw : _startupYaw,
                float.IsNaN(_startupPitch) ? _view.Pitch : _startupPitch);
        }

        if (_startupCamera.HasValue)
        {

            _view.SetCameraPosition(_startupCamera.Value);
        }
        else if (_startupFocus.X >= 0f)
        {
            _view.FocusOn(_startupFocus);
        }
        if (_startupDistance > 0f)
        {
            _view.SetDistance(_startupDistance);
        }

        if (_cameraTest)
        {
            _view.RunCameraSelfTest();
            GetTree().Quit();
        }

        if (_pendingWindow != null)
        {
            string pending = _pendingWindow;
            _pendingWindow = null;
            OpenWindow(pending);
        }
    }

    private void ShowOpenMapDialog()
    {
        if (HasFileDialog)
        {
            _fileDialog.GrabFocus();
            return;
        }

        string gmapDir = Assets.ExternalAssets.GmapDir;
        string documents = OS.GetSystemDir(OS.SystemDir.Documents);
        FileDialog dialog = NewFileDialog("打开地图", FileDialog.FileModeEnum.OpenFile);
        dialog.CurrentDir = Directory.Exists(gmapDir) ? gmapDir : documents;
        dialog.FileSelected += path =>
        {
            CloseFileDialog();
            OpenMapFile(path);
        };
        dialog.Canceled += CloseFileDialog;
        PopupFileDialog(dialog);
    }

    private void StartNewMapFileDialog(Windows.NewMapView view)
    {
        if (view?.Value == null || HasFileDialog)
        {
            return;
        }
        (string name, int width, int height, char tileset) = view.Value();
        string gmapDir = Assets.ExternalAssets.GmapDir;
        string documents = OS.GetSystemDir(OS.SystemDir.Documents);
        FileDialog dialog = NewFileDialog("新建地图", FileDialog.FileModeEnum.SaveFile);
        dialog.CurrentDir = Directory.Exists(gmapDir) ? gmapDir : documents;
        dialog.CurrentFile = SanitizeFileName(name) + ".gmap";
        dialog.FileSelected += path =>
        {
            CloseFileDialog();
            string output = path.EndsWith(".gmap", StringComparison.OrdinalIgnoreCase) ? path : path + ".gmap";
            CreateNewMap(output, name, width, height, tileset);
        };
        dialog.Canceled += CloseFileDialog;
        PopupFileDialog(dialog);
    }

    private void CreateNewMap(string path, string name, int widthTiles, int heightTiles, char tileset)
    {
        try
        {
            System.Collections.Generic.List<string> grounds = Assets.NewMapDefaults.Grounds(tileset);
            System.Collections.Generic.List<string> cliffs = Assets.NewMapDefaults.Cliffs(tileset, grounds);
            MapDocument document = MapDocument.CreateNew(name, widthTiles, heightTiles, tileset, grounds, cliffs);
            document.Replace("war3mapMap.png", MinimapPanel.BuildMapPreviewPng(document.Terrain));
            document.Save(path, Assets.ExternalAssets.ExtractPack);
            document.Release();
            GD.Print($"[MAP] 新建 {path} {widthTiles}x{heightTiles} 地形集={tileset} "
                + $"地表={grounds.Count} 悬崖={cliffs.Count}");
            OpenMapFile(path);
            ShowToast($"已新建 {Path.GetFileName(path)}");
        }
        catch (Exception e)
        {
            GD.PushError($"[MAP] 新建失败 {path}: {e.GetType().Name} {e.Message}");
            ShowToast($"新建失败：{e.Message}");
        }
    }

    private static string SanitizeFileName(string name)
    {
        string value = string.IsNullOrWhiteSpace(name) ? "未命名地图" : name.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        foreach (char c in invalid)
        {
            value = value.Replace(c, '_');
        }
        return value;
    }

    private FileDialog _fileDialog;

    private bool HasFileDialog => _fileDialog != null && IsInstanceValid(_fileDialog);

    private FileDialog NewFileDialog(string title, FileDialog.FileModeEnum mode,
        string filter = "*.gmap", string filterLabel = "War3 地图 (*.gmap)")
    {
        var dialog = new FileDialog
        {
            Size = new Vector2I(900, 600),
            UseNativeDialog = false,
            Exclusive = false,
            FileMode = mode,
            Access = FileDialog.AccessEnum.Filesystem,
            Theme = UiTheme.Build(),
        };
        AddChild(dialog);
        dialog.AddFilter(filter, filterLabel);
        dialog.Title = title;
        dialog.TreeExited += () =>
        {
            if (_fileDialog == dialog)
            {
                _fileDialog = null;
            }
        };
        return dialog;
    }

    private void PopupFileDialog(FileDialog dialog)
    {
        _fileDialog = dialog;
        dialog.CallDeferred(Window.MethodName.PopupCentered);
    }

    private void CloseFileDialog()
    {
        FileDialog dialog = _fileDialog;
        _fileDialog = null;
        if (dialog != null && IsInstanceValid(dialog))
        {
            dialog.Hide();
            dialog.QueueFree();
        }
    }

    private void SaveCurrentMap(bool saveAs)
    {
        if (_currentMap == null)
        {
            ShowToast("还没有打开地图");
            return;
        }

        if (saveAs)
        {
            if (HasFileDialog)
            {
                _fileDialog.GrabFocus();
                return;
            }
            string defaultDir = Path.GetDirectoryName(_currentMap.SourcePath);
            if (string.IsNullOrEmpty(defaultDir) || !Directory.Exists(defaultDir))
            {
                defaultDir = Assets.ExternalAssets.GmapDir;
            }
            FileDialog dialog = NewFileDialog("地图另存为", FileDialog.FileModeEnum.SaveFile);
            dialog.CurrentDir = Directory.Exists(defaultDir) ? defaultDir : OS.GetSystemDir(OS.SystemDir.Documents);
            dialog.CurrentFile = Path.GetFileName(_currentMap.SourcePath);
            dialog.FileSelected += path =>
            {
                CloseFileDialog();
                string output = path.EndsWith(".gmap", StringComparison.OrdinalIgnoreCase) ? path : path + ".gmap";
                WriteMap(output);
            };
            dialog.Canceled += CloseFileDialog;
            PopupFileDialog(dialog);
            return;
        }

        WriteMap(_currentMap.SourcePath);
    }

    private bool WriteMap(string path)
    {
        try
        {
            RefreshMapPreview();
            _currentMap.Save(path, Assets.ExternalAssets.ExtractPack);
            ShowToast($"已保存到 {Path.GetFileName(path)}");
            GD.Print($"[MAP] 保存 {path}");
            return true;
        }
        catch (Exception e)
        {
            GD.PushError($"[MAP] 保存失败 {path}: {e.Message}");
            ShowToast($"保存失败：{e.Message}");
            return false;
        }
    }

    private void RefreshMapPreview()
    {
        if (_currentMap?.Terrain == null)
        {
            return;
        }
        _currentMap.Replace("war3mapMap.png", MinimapPanel.BuildMapPreviewPng(_currentMap.Terrain));
    }

    private void TestCurrentMap()
    {
        if (_currentMap == null)
        {
            ShowToast("先打开地图再测试");
            return;
        }
        if (string.IsNullOrEmpty(_currentMap.SourcePath))
        {
            ShowToast("请先保存地图");
            SaveCurrentMap(true);
            return;
        }
        if (!WriteMap(_currentMap.SourcePath))
        {
            return;
        }
        string launcherDir = Path.Combine(Assets.ExternalAssets.WorkspaceDir, "Launcher");
        if (!Directory.Exists(launcherDir))
        {
            ShowToast($"找不到 Launcher 工程：{launcherDir}");
            return;
        }
        string godot = ResolveGodotBinary();
        if (godot == null)
        {
            ShowToast("找不到 Godot_mono，请设置 GODOT_BIN");
            return;
        }
        string mapPath = Path.GetFullPath(_currentMap.SourcePath).Replace('\\', '/');
        if (!BuildLauncher(launcherDir))
        {
            return;
        }
        var run = new ProcessStartInfo(godot)
        {
            WorkingDirectory = launcherDir,
            UseShellExecute = false,
        };
        run.ArgumentList.Add("--path");
        run.ArgumentList.Add(".");
        run.ArgumentList.Add("--");
        run.ArgumentList.Add("--play=" + mapPath);
        Process.Start(run);
        ShowToast($"已保存 {Path.GetFileName(mapPath)}，正在启动 Launcher");
        GD.Print($"[TEST] 启动 Launcher: {godot} --path {launcherDir} -- --play={mapPath}");
    }

    private static bool BuildLauncher(string launcherDir)
    {
        var build = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = launcherDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        build.ArgumentList.Add("build");
        build.ArgumentList.Add("Launcher.csproj");
        build.ArgumentList.Add("-v");
        build.ArgumentList.Add("q");
        build.ArgumentList.Add("--nologo");

        try
        {
            using Process process = Process.Start(build);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            if (process.ExitCode == 0)
            {
                return true;
            }
            GD.PushError($"[TEST] Launcher 编译失败 exit={process.ExitCode}\n{output.Result}{error.Result}");
            return false;
        }
        catch (Exception e)
        {
            GD.PushError($"[TEST] 无法编译 Launcher: {e.Message}");
            return false;
        }
    }

    private static string ResolveGodotBinary()
    {
        string env = OS.GetEnvironment("GODOT_BIN");
        if (!string.IsNullOrEmpty(env) && File.Exists(env))
        {
            return env;
        }
        string executable = OS.GetExecutablePath();
        if (Path.GetFileNameWithoutExtension(executable).StartsWith("Godot", StringComparison.OrdinalIgnoreCase))
        {
            return executable;
        }
        string userLocal = Path.Combine(OS.GetEnvironment("HOME"), "Applications/Godot_mono.app/Contents/MacOS/Godot");
        if (File.Exists(userLocal))
        {
            return userLocal;
        }
        return File.Exists("/Applications/Godot_mono.app/Contents/MacOS/Godot") ? "/Applications/Godot_mono.app/Contents/MacOS/Godot" : null;
    }

    private void ApplyMapName(string name)
    {
        _mapDisplayName = string.IsNullOrEmpty(name) ? "未打开地图" : name;
        if (_lblMap != null)
        {
            _lblMap.Text = _mapDisplayName;
        }
        UpdateWindowTitle();
    }

    private void UpdateWindowTitle()
    {
        if (_view == null)
        {
            return;
        }
        Vector3 cam = _view.CameraPosition;
        string title = $"WorldEditor - {_mapDisplayName} - 相机坐标：({cam.X:0}, {cam.Y:0}, {cam.Z:0})";
        if (title == _lastTitle)
        {
            return;
        }
        _lastTitle = title;
        GetWindow().Title = title;
    }

    private void SetMinimapVisible(bool visible)
    {
        if (_minimap != null)
        {
            _minimap.Visible = visible;
        }
    }

    private void ToggleUnitsVisible()
    {
        bool next = !_view.UnitsVisible;
        _view.SetUnitsVisible(next);
        _ribbon.SetUnitsToggle(next);
        ShowToast(next ? "显示单位" : "隐藏单位");
    }

    private void ToggleDoodadsVisible()
    {
        bool next = !_view.DoodadsVisible;
        _view.SetDoodadsVisible(next);
        _ribbon.SetDoodadsToggle(next);
        ShowToast(next ? "显示装饰物" : "隐藏装饰物");
    }

    private void TogglePathingLayer(PathingLayer layer)
    {
        bool next = !_view.PathingVisible(layer);
        _view.SetPathingVisible(layer, next);
        _ribbon.SetPathingToggle(layer, next);
        ShowToast($"{ViewportPanel.LayerName(layer)}寻路 {(next ? "开" : "关")}");
    }

    private void ToggleWireframe()
    {
        bool next = !_view.Wireframe;
        _view.SetWireframe(next);
        _ribbon.SetWireframeToggle(next);
        ShowToast(next ? "线框开" : "线框关");
    }

    private void SetGridVisible(bool on)
    {
        _view.SetGridVisible(on);
        _ribbon.SetGridToggle(on);
        ShowToast(on ? "栅格开" : "栅格关");
    }

    private void ToggleGrid()
    {
        SetGridVisible(!_view.GridVisible);
    }

    private void OnCursorMoved(Vector2 cell, float height)
    {
        if (_lblCoord != null)
        {
            _lblCoord.Text = $"坐标：{cell.X:0.0}, {cell.Y:0.0}  高度 {height:0.0}";
        }
    }

    private void OnWorldPressed(Vector3 world)
    {
        if (_paletteId == "regions" && _regionEditor != null)
        {
            if (_regionEditor.Placing)
            {
                _regionEditor.Press(world);
            }
            return;
        }
        if (_pathingEditor != null && _pathingEditor.Placing)
        {
            _pathingEditor.Press(world);
            return;
        }
        if (_doodadEditor != null && _doodadEditor.Placing)
        {
            if (!_doodadEditor.Press(world, Input.IsKeyPressed(Key.Shift), Input.IsKeyPressed(Key.Ctrl)))
            {
                _view.BeginMarquee();
            }
            return;
        }
        if (_unitEditor == null)
        {
            return;
        }
        bool toggle = Input.IsKeyPressed(Key.Ctrl);
        if (!_unitEditor.Placing)
        {
            if (TerrainBrushActive)
            {
                return;
            }
            if (_view.PickTargetUnderMouse(out SelectTarget hit))
            {
                if (hit.Kind == SelectTargetKind.Unit)
                {
                    _unitEditor.ApplySelection(hit.Unit, toggle);
                    if (!toggle)
                    {
                        _unitEditor.TryBeginUnitDrag(world, Input.IsKeyPressed(Key.Alt));
                    }
                }
                else if (_doodadEditor != null)
                {
                    _doodadEditor.ApplySelection(hit.Doodad, toggle, !toggle, world);
                }
                return;
            }
            if (_unitEditor.TrySelectNear(world, toggle))
            {
                return;
            }
            if (!toggle)
            {
                _unitEditor.ClearSelection();
                _doodadEditor?.ClearSelection();
            }
            _view.BeginMarquee();
            return;
        }
        if (!_unitEditor.PressUnit(world, toggle))
        {
            _view.BeginMarquee();
        }
    }

    private void CopySelection()
    {
        int units = _unitEditor?.CopySelection() ?? 0;
        if (units > 0)
        {
            ShowToast($"已复制 {units} 个单位");
            return;
        }
        int doodads = _doodadEditor?.CopySelection() ?? 0;
        if (doodads > 0)
        {
            ShowToast($"已复制 {doodads} 个装饰物");
            return;
        }
        ShowToast("没有选中目标");
    }

    private void PasteSelection()
    {
        if (_unitEditor != null && _unitEditor.ClipboardCount > 0 && _unitEditor.PasteClipboard())
        {
            ShowToast($"已粘贴 {_unitEditor.Selection.Count} 个单位");
            return;
        }
        if (_doodadEditor != null && _doodadEditor.ClipboardCount > 0 && _doodadEditor.PasteClipboard())
        {
            ShowToast($"已粘贴 {_doodadEditor.Selection.Count} 个装饰物");
            return;
        }
        ShowToast("剪贴板是空的");
    }

    private bool OnViewWheel(int step)
    {
        if (_unitEditor != null && _unitEditor.Selection.Count > 0
            && _unitEditor.RotateSelection(step * Mathf.DegToRad(15f)))
        {
            return true;
        }
        if (_doodadEditor != null && _doodadEditor.Selection.Count > 0
            && _doodadEditor.RotateSelectionByDegrees(step * 15f))
        {
            return true;
        }
        return false;
    }

    private void OnMarqueeReleased(Rect2 rect)
    {
        if (_paletteId == "regions")
        {
            return;
        }
        if (rect.Size.X < 4f || rect.Size.Y < 4f)
        {
            return;
        }
        bool additive = Input.IsKeyPressed(Key.Shift) || Input.IsKeyPressed(Key.Ctrl);
        if (_doodadEditor != null && _doodadEditor.Placing)
        {
            _doodadEditor.CancelPendingPlace();
            _doodadEditor.SelectInRect(rect, additive);
            ShowToast($"框选 {_doodadEditor.Selection.Count} 个装饰物");
            return;
        }
        if (_unitEditor != null)
        {
            _unitEditor.CancelPendingPlace();
            var targets = new System.Collections.Generic.List<SelectTarget>();
            _view.PickTargetsInRect(rect, targets);
            var units = new System.Collections.Generic.List<UnitPlacement>();
            var doodads = new System.Collections.Generic.List<WorldEdit.Core.Formats.W3x.DoodadPlacement>();
            foreach (SelectTarget target in targets)
            {
                if (target.Kind == SelectTargetKind.Unit)
                {
                    units.Add(target.Unit);
                }
                else
                {
                    doodads.Add(target.Doodad);
                }
            }
            _unitEditor.ApplyRectSelection(units, additive);
            _doodadEditor?.ApplyRectSelection(doodads, additive);
            ShowToast($"框选 {units.Count} 个单位、{doodads.Count} 个装饰物");
        }
    }

    private void MoveMouseAwayFromUnits()
    {
        Vector2[] candidates =
        {
            new(8f, _view.Size.Y - 8f),
            new(_view.Size.X - 8f, _view.Size.Y - 8f),
            new(8f, 8f),
        };
        foreach (Vector2 candidate in candidates)
        {
            Vector2 windowPoint = _view.GetGlobalRect().Position + candidate;
            Input.WarpMouse(windowPoint);
            GetViewport().PushInput(new InputEventMouseMotion
            {
                Position = windowPoint,
                GlobalPosition = windowPoint,
            });
            if (!_view.PickUnitUnderMouse(out _))
            {
                return;
            }
        }
    }

    private void RunDeleteDoodadCheck(string doodadId)
    {
        if (_currentMap?.Doodads == null || _currentMap.Terrain == null)
        {
            GD.Print("[DELDOODAD] 没有装饰物数据");
            return;
        }

        W3eTerrain terrain = _currentMap.Terrain;
        Vector2 center = _view.TargetTile;
        int removed = 0;
        var victims = new System.Collections.Generic.List<WorldEdit.Core.Formats.W3x.DoodadPlacement>();
        foreach (WorldEdit.Core.Formats.W3x.DoodadPlacement entry in _currentMap.Doodads.Entries)
        {
            if (entry.Hidden || entry.Dead)
            {
                continue;
            }
            if (!string.IsNullOrEmpty(doodadId) && doodadId != "*" && entry.Id != doodadId)
            {
                continue;
            }
            float gx = (entry.X - terrain.OffsetX) / MapWorldBuilder.CellSize;
            float gy = (entry.Y - terrain.OffsetY) / MapWorldBuilder.CellSize;
            if (Math.Abs(gx - center.X) > 4f || Math.Abs(gy - center.Y) > 4f)
            {
                continue;
            }
            victims.Add(entry);
        }

        foreach (WorldEdit.Core.Formats.W3x.DoodadPlacement entry in victims)
        {
            _currentMap.Doodads.Entries.Remove(entry);
            _view.RemoveDoodad(entry);
            removed++;
        }
        GD.Print($"[DELDOODAD] 删除 {removed} 个（目标 {doodadId}，中心格 {center}）");
    }

    private void RunClickCheck(string pickId)
    {
        if (_unitEditor?.Units == null || _currentMap?.Terrain == null)
        {
            GD.Print("[CLICK] 没有地图或单位控制器");
            return;
        }

        string brushType = null;
        if (pickId.Contains(':'))
        {
            string[] parts = pickId.Split(':');
            brushType = parts[0];
            pickId = parts[1];
        }
        if (!string.IsNullOrEmpty(brushType))
        {
            _unitEditor.SetAddMode(true);
            _unitEditor.SelectUnit(brushType, false);
        }

        W3eTerrain terrain = _currentMap.Terrain;
        WorldEdit.Core.Formats.W3x.UnitPlacement target = null;
        Vector2 local = Vector2.Zero;
        Rect2 rect = new(Vector2.Zero, _view.Size);
        foreach (WorldEdit.Core.Formats.W3x.UnitPlacement entry in _unitEditor.Units.Entries)
        {
            if (entry.IsItem || entry.Id == "sloc")
            {
                continue;
            }
            if (!string.IsNullOrEmpty(pickId) && pickId != "*" && entry.Id != pickId)
            {
                continue;
            }
            var world = new Vector3(-(entry.X - terrain.OffsetX), entry.Z + 40f, entry.Y - terrain.OffsetY);
            Vector2 screen = _view.WorldToScreen(world);
            if (!rect.HasPoint(screen))
            {
                continue;
            }
            target = entry;
            local = screen;
            break;
        }

        if (target == null)
        {
            GD.Print($"[CLICK] 屏幕上没找到单位 目标={pickId}");
            return;
        }

        Vector2 windowPoint = _view.GetGlobalRect().Position + local;
        Input.WarpMouse(windowPoint);
        GetViewport().PushInput(new InputEventMouseMotion
        {
            Position = windowPoint,
            GlobalPosition = windowPoint,
        });
        GetViewport().PushInput(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left,
            ButtonMask = MouseButtonMask.Left,
            Pressed = true,
            Position = windowPoint,
            GlobalPosition = windowPoint,
        });
        GetViewport().PushInput(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left,
            Pressed = false,
            Position = windowPoint,
            GlobalPosition = windowPoint,
        });

        GD.Print($"[CLICK] 目标={target.Id} 视口内坐标={local} 窗口坐标={windowPoint} "
            + $"鼠标局部={_view.GetLocalMousePosition()} 笔刷={_paletteId ?? "无"} 放置中={_unitEditor.Placing}");
        GD.Print($"[CLICK] 结果 选中={_unitEditor.Selected?.Id ?? "none"} 选中圈={_view.UnitSelectionVisible} "
            + $"单位数={_unitEditor.PlacedCount}");
    }

    private void RunUnitPlaceCheck(MapDocument document)
    {
        W3eTerrain terrain = document.Terrain;
        _unitEditor.SelectUnit("hfoo", false);
        _unitEditor.SetAddMode(true);
        _unitEditor.Placing = true;
        Vector2 tile = _view.TargetTile;
        Vector3 world = new Vector3(
            -tile.X * MapWorldBuilder.CellSize,
            _view.TargetHeight,
            tile.Y * MapWorldBuilder.CellSize);
        if (document.Pathing != null)
        {
            int cx = (int)(-world.X / (MapWorldBuilder.CellSize * 0.25f));
            int cy = (int)(world.Z / (MapWorldBuilder.CellSize * 0.25f));
            var line = new System.Text.StringBuilder();
            for (int y = cy - 2; y <= cy + 2; y++)
            {
                for (int x = cx - 2; x <= cx + 2; x++)
                {
                    line.Append(document.Pathing.At(x, y).ToString("X2")).Append(' ');
                }
                line.Append('|');
            }
            GD.Print($"[UNITPLACE] path cell=({cx},{cy}) grid {line}");
        }
        string check = _unitEditor.CheckPlacement(world);
        int before = _unitEditor.Units?.Entries.Count ?? -1;
        MoveMouseAwayFromUnits();
        OnWorldPressed(world);
        OnWorldReleased();
        int after = _unitEditor.Units?.Entries.Count ?? -1;
        GD.Print($"[UNITPLACE] target tile=({tile.X:0},{tile.Y:0}) world=({world.X:0},{world.Y:0},{world.Z:0}) "
            + $"check={check ?? "none"} placed={(after == before + 1)} error={_unitEditor.PlacementError ?? "none"} "
            + $"units={before}->{after} nodes={_view.UnitNodeCount} screen={_view.WorldToScreen(world)}");
        Vector2 screen = _view.WorldToScreen(world);
        bool rayHit = _view.PickUnitAt(screen, out WorldEdit.Core.Formats.W3x.UnitPlacement picked);
        bool proximity = _unitEditor.SelectAt(world);
        GD.Print($"[UNITPLACE] 拾取 screen=({screen.X:0},{screen.Y:0}) 射线命中={rayHit}"
            + $" 命中ID={picked?.Id ?? "none"} 邻近选中={proximity} 选中圈={_view.UnitSelectionVisible}"
            + $" 角度={_unitEditor.Angle * 180f / MathF.PI:0}°");
        OnUnitBrushChanged();
    }

    private void OnUnitBrushChanged()
    {
        if (_unitEditor == null)
        {
            return;
        }
        _view.ViewPlayer = _unitEditor.Player;
        if (_unitEditor.Placing && !_unitEditor.SelectedIsItem && !string.IsNullOrEmpty(_unitEditor.SelectedId))
        {
            _view.SetUnitBrushPreview(_unitEditor.SelectedId, false, _unitEditor.Angle);
        }
        else
        {
            _view.ClearUnitBrushPreview();
        }
    }

    private void OnWorldDragged(Vector3 world)
    {
        if (_unitEditor != null && _unitEditor.IsDraggingUnit)
        {
            _unitEditor.DragUnit(world);
            return;
        }
        if (_paletteId == "regions" && _regionEditor != null)
        {
            _regionEditor.Drag(world);
            return;
        }
        if (_pathingEditor != null && _pathingEditor.Placing)
        {
            _pathingEditor.Drag(world);
            return;
        }
        if (_doodadEditor != null && (_doodadEditor.Placing || _doodadEditor.IsDraggingSelection))
        {
            _doodadEditor.Drag(world, Input.IsKeyPressed(Key.Shift), Input.IsKeyPressed(Key.Alt));
        }
    }

    private void OnWorldReleased()
    {
        if (_unitEditor != null && _unitEditor.IsDraggingUnit)
        {
            _unitEditor.EndUnitDrag();
            return;
        }
        if (_paletteId == "regions" && _regionEditor != null)
        {
            _regionEditor.Release();
            return;
        }
        if (_pathingEditor != null && _pathingEditor.Placing)
        {
            _pathingEditor.Release();
            return;
        }
        if (_doodadEditor != null && (_doodadEditor.Placing || _doodadEditor.IsDraggingSelection))
        {
            _doodadEditor.Release();
            return;
        }
        if (_unitEditor != null && _unitEditor.Placing)
        {
            bool placed = _unitEditor.ReleaseUnit();
            if (!placed && !string.IsNullOrEmpty(_unitEditor.SelectedId) && _unitEditor.PlacementError != null)
            {
                ShowToast(_unitEditor.PlacementError);
            }
        }
    }

    private void OnBrushPressed(Vector2I tile)
    {
        if (!TerrainBrushActive)
        {
            return;
        }

        _terrainEditor.BeginStroke(tile);
    }

    private void OnBrushDragged(Vector2I tile)
    {
        if (!TerrainBrushActive)
        {
            return;
        }

        _terrainEditor?.DragStroke(tile);
    }

    private void OnBrushReleased()
    {
        if (!TerrainBrushActive)
        {
            return;
        }

        _terrainEditor?.EndStroke();
    }

    private bool TerrainBrushActive => _paletteId == "terrain" && _terrainEditor != null;

    private void OnTerrainSettingsChanged()
    {
        if (_terrainEditor == null)
        {
            return;
        }
        TerrainBrushSettings settings = _terrainEditor.Settings;
        _view.SetTerrainBrush(settings.Shape, settings.Size);
        if (_lblBrush != null)
        {
            _lblBrush.Text = $"笔刷：{TerrainShapeName(settings.Shape)} · {settings.Size}";
        }
    }

    private void RunTilesetLiveCheck()
    {
        if (_currentMap?.Terrain == null)
        {
            GD.Print("[TOOLSLIVE] 没有地图");
            return;
        }
        W3eTerrain terrain = _currentMap.Terrain;
        string[] textures = terrain.GroundTextures.ToArray();
        string replacement = null;
        foreach (string tile in GroundTextureCatalog.Tiles('A'))
        {
            if (Array.IndexOf(textures, tile) < 0)
            {
                replacement = tile;
                break;
            }
        }
        if (replacement == null)
        {
            GD.Print("[TOOLSLIVE] 没有可替换的瓦片");
            return;
        }
        var list = new System.Collections.Generic.List<string>(textures);
        list[0] = replacement;
        var mapping = new int[textures.Length];
        for (int index = 0; index < mapping.Length; index++)
        {
            mapping[index] = index;
        }
        ApplyGroundTextures(list.ToArray(), mapping);
        GD.Print($"[TOOLSLIVE] 应用后 列表[0]={terrain.GroundTextures[0]} 角点纹理={terrain.Corners[0].GroundTexture}");
        _currentMap.History.Undo();
        GD.Print($"[TOOLSLIVE] 撤销后 列表[0]={terrain.GroundTextures[0]} 角点纹理={terrain.Corners[0].GroundTexture}");
        GD.Print($"[TOOLSLIVE] 结论={(terrain.GroundTextures.Count == textures.Length ? "通过" : "失败")}");
    }

    private void ApplyGroundTextures(string[] textures, int[] oldToNew)
    {
        if (_currentMap?.Terrain == null)
        {
            return;
        }
        GroundTextureSetEditAction action = GroundTextureSet.Apply(_currentMap.Terrain, textures, oldToNew,
            RefreshTerrainTiles);
        if (action == null)
        {
            return;
        }
        _currentMap.History.Push(action);
        _view.RefreshGroundTextures();
        _minimap.RefreshTerrain();
        _currentMap.InvalidateObjectPathing();
        _view.SetObjectPathing(_currentMap.ObjectPathing());
        ShowToast($"地表纹理已更新：{_currentMap.Terrain.GroundTextures.Count} 种");
    }

    private void BeginHeightmapPick()
    {
        if (_currentMap?.Terrain == null)
        {
            return;
        }
        if (HasFileDialog)
        {
            _fileDialog.GrabFocus();
            return;
        }
        FileDialog dialog = NewFileDialog("导入高度图", FileDialog.FileModeEnum.OpenFile,
            "*.png, *.jpg, *.jpeg, *.bmp, *.tga, *.webp", "图片 (*.png, *.jpg, *.bmp, *.tga)");
        dialog.FileSelected += path =>
        {
            CloseFileDialog();
            ApplyHeightmap(path);
        };
        dialog.Canceled += CloseFileDialog;
        PopupFileDialog(dialog);
    }

    private void ApplyHeightmap(string path)
    {
        if (_currentMap?.Terrain == null)
        {
            return;
        }
        var image = new Image();
        Error error = image.Load(path);
        if (error != Error.Ok)
        {
            ShowToast($"读取图片失败：{error}");
            return;
        }
        if (!TerrainHeightImport.MatchesSize(_currentMap.Terrain, image))
        {
            ShowToast($"图片 {image.GetWidth()}×{image.GetHeight()} 与地图 "
                + $"{_currentMap.Terrain.Width}×{_currentMap.Terrain.Height} 不符");
            return;
        }
        TerrainEditAction action = TerrainHeightImport.Apply(_currentMap.Terrain, image, RefreshTerrainTiles);
        if (action == null)
        {
            return;
        }
        _currentMap.History.Push(action);
        RefreshTerrainTiles(new Rect2I(0, 0,
            Math.Max(_currentMap.Terrain.Width - 1, 1), Math.Max(_currentMap.Terrain.Height - 1, 1)));
        _view.RefreshGroundTextures();
        CloseWindow();
        ShowToast($"已导入高度图：{Path.GetFileName(path)}");
    }

    private void RefreshTerrainTiles(Rect2I area)
    {
        if (_currentMap?.Terrain == null)
        {
            return;
        }
        var full = new Rect2I(0, 0, Math.Max(_currentMap.Terrain.Width - 1, 1),
            Math.Max(_currentMap.Terrain.Height - 1, 1));
        _view.RebuildRegion(area.Size.X <= 0 || area.Size.Y <= 0 ? full : area);
        _minimap.RefreshTerrain();
    }

    private void OnTerrainHistoryChanged()
    {
        if (_currentMap != null && _view != null)
        {
            _view.SetObjectPathing(_currentMap.ObjectPathing());
            _regionEditor?.Refresh();
            _view.RefreshGridOverlay();
        }
        if (_terrainEditor == null)
        {
            return;
        }
        _minimap.RefreshTerrain();
    }

    private void UndoTerrainEdit()
    {
        if (_terrainEditor == null)
        {
            ShowToast("没有可撤销的操作");
            return;
        }
        IMapEditAction action = _terrainEditor.Undo();
        ShowToast(action != null ? $"撤销：{action.Name}" : "没有可撤销的操作");
    }

    private void RedoTerrainEdit()
    {
        if (_terrainEditor == null)
        {
            ShowToast("没有可重做的操作");
            return;
        }
        IMapEditAction action = _terrainEditor.Redo();
        ShowToast(action != null ? $"重做：{action.Name}" : "没有可重做的操作");
    }

    private void DetachTerrainEditor()
    {
        if (_terrainEditor == null)
        {
            return;
        }
        _terrainEditor.SettingsChanged -= OnTerrainSettingsChanged;
        _terrainEditor.HistoryChanged -= OnTerrainHistoryChanged;
        _terrainEditor.Detach();
        _terrainEditor = null;
        DetachUnitEditor();
        DetachDoodadEditor();
        DetachPathingEditor();
        DetachObjectEditor();
        DetachRegionEditor();
    }

    private void DetachRegionEditor()
    {
        if (_regionEditor == null)
        {
            return;
        }
        _regionEditor.Detach();
        _regionEditor = null;
    }

    private void DetachObjectEditor()
    {
        if (_currentWindow != null && _currentWindow.Title == "对象编辑器")
        {
            CloseWindow();
        }
        _objectEditor?.Detach();
        _objectEditor = null;
    }

    private void DetachPathingEditor()
    {
        if (_pathingEditor == null)
        {
            return;
        }
        _pathingEditor.Detach();
        _pathingEditor = null;
    }

    private void DetachDoodadEditor()
    {
        if (_doodadEditor == null)
        {
            return;
        }
        _doodadEditor.Detach();
        _doodadEditor = null;
    }

    private void DetachUnitEditor()
    {
        if (_unitEditor == null)
        {
            return;
        }
        _unitEditor.Detach();
        _unitEditor.Changed -= OnUnitBrushChanged;
        _unitEditor = null;
    }

    private void DeleteSelectedUnit()
    {
        if (_doodadEditor != null && _doodadEditor.Placing && _doodadEditor.Selection.Count > 0)
        {
            if (_doodadEditor.DeleteSelection())
            {
                ShowToast("已删除选中装饰物");
            }
            return;
        }
        if (_unitEditor != null && _unitEditor.DeleteSelected())
        {
            ShowToast("已删除选中单位");
        }
    }

    private static string TerrainShapeName(TerrainBrushShape shape)
    {
        return shape switch
        {
            TerrainBrushShape.Square => "方形",
            _ => "圆形",
        };
    }

    private void ShowToast(string message)
    {
        if (_toast == null)
        {
            return;
        }
        _toastLabel.Text = message;
        _toast.Visible = true;
        _toastLeft = 2.4;
    }

    public override void _Process(double delta)
    {
        TickToolWindowFocus();

        if (_toastLeft > 0)
        {
            _toastLeft -= delta;
            if (_toastLeft <= 0)
            {
                _toast.Visible = false;
            }
        }

        _fpsTimer += delta;
        _fpsFrames++;
        if (_fpsTimer >= 0.5)
        {
            if (_lblFps != null)
            {
                _lblFps.Text = $"{_fpsFrames / _fpsTimer:0} FPS";
            }
            _fpsTimer = 0;
            _fpsFrames = 0;
        }

        if (_shotPath != null && ++_frames >= _shotFrames)
        {

            var img = _shotView ? _view.CaptureView() : GetViewport().GetTexture().GetImage();
            img.SavePng(_shotPath);
            GD.Print($"[SHOT] {_shotPath} {img.GetWidth()}x{img.GetHeight()} title='{GetWindow().Title}'");

            if (_paletteWindow != null)
            {
                var pal = _paletteWindow.GetTexture().GetImage();
                string palPath = _shotPath.Replace(".png", "-palette.png");
                pal.SavePng(palPath);
                GD.Print($"[SHOT] {palPath} {pal.GetWidth()}x{pal.GetHeight()} at {_paletteWindow.Position}");
            }

            int extra = 0;
            foreach (Node child in GetChildren())
            {
                if (child is Window w && w.Visible && w != _paletteWindow && w != _currentWindow)
                {
                    var shot = w.GetTexture().GetImage();
                    string path = _shotPath.Replace(".png", $"-win{extra}.png");
                    shot.SavePng(path);
                    GD.Print($"[SHOT] {path} {shot.GetWidth()}x{shot.GetHeight()} title='{w.Title}'");
                    extra++;
                }
            }

            if (_currentWindow != null)
            {
                var sub = _currentWindow.GetTexture().GetImage();
                string subPath = _shotPath.Replace(".png", "-window.png");
                sub.SavePng(subPath);
                GD.Print($"[SHOT] {subPath} {sub.GetWidth()}x{sub.GetHeight()} at {_currentWindow.Position}");
            }

            GetTree().Quit();
        }
    }

    private bool ProbeRibbonHeight()
    {
        _probeFrame++;
        int count = _ribbon.GetTabCount();

        if (_probeFrame % 4 == 0 && _probeTab < count)
        {
            _ribbon.CurrentTab = _probeTab;
            return false;
        }

        if (_probeFrame % 4 == 2 && _probeTab < count)
        {
            GD.Print($"[TABS] {_probeTab} {_ribbon.GetTabTitle(_probeTab)} ribbonHeight={_ribbon.Size.Y} contentHeight={((Control)_ribbon.GetChild(_probeTab)).Size.Y}");
            _probeTab++;
            if (_probeTab >= count)
            {
                GD.Print("[TABS] done");
                GetTree().Quit();
                return true;
            }
        }
        return false;
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey k || !k.Pressed || k.Echo)
        {
            return;
        }

        if (EditorHotkeys.Matches(EditorAction.Undo, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("edit.undo");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.Redo, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("edit.redo");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.NewMap, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("file.new");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.OpenMap, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("file.open");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.SaveMapAs, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("file.save_as");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.SaveMap, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("file.save");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.TestMap, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("file.test");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.SwitchCamera, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("view.switch_camera");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.ToggleGrid, k))
        {
            GetViewport().SetInputAsHandled();
            ToggleGrid();
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.ReloadTheme, k))
        {
            GetViewport().SetInputAsHandled();
            Stub.Fire("editor.reload_theme");
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.ToggleUnits, k))
        {
            GetViewport().SetInputAsHandled();
            ToggleUnitsVisible();
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.ToggleDoodads, k))
        {
            GetViewport().SetInputAsHandled();
            ToggleDoodadsVisible();
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.TogglePathing, k))
        {
            GetViewport().SetInputAsHandled();
            TogglePathingLayer(PathingLayer.Ground);
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.ToggleWireframe, k))
        {
            GetViewport().SetInputAsHandled();
            ToggleWireframe();
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.Delete, k))
        {
            GetViewport().SetInputAsHandled();
            if (_paletteId == "regions")
            {
                _regionEditor?.DeleteSelected();
            }
            else
            {
                DeleteSelectedUnit();
            }
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.CopySelection, k))
        {
            CopySelection();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.PasteSelection, k))
        {
            PasteSelection();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (EditorHotkeys.Matches(EditorAction.SelectAll, k)
            && _doodadEditor != null)
        {
            _doodadEditor.SelectAll();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_doodadEditor != null && _doodadEditor.Selection.Count > 0)
        {
            if (EditorHotkeys.Matches(EditorAction.DoodadHeightUp, k))
            {
                _doodadEditor.NudgeSelectionHeight(0.1f);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (EditorHotkeys.Matches(EditorAction.DoodadHeightDown, k))
            {
                _doodadEditor.NudgeSelectionHeight(-0.1f);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (EditorHotkeys.Matches(EditorAction.DoodadScaleUp, k))
            {
                _doodadEditor.NudgeSelectionScaleZ(0.1f);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (EditorHotkeys.Matches(EditorAction.DoodadScaleDown, k))
            {
                _doodadEditor.NudgeSelectionScaleZ(-0.1f);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (k.Keycode == Key.Escape)
        {
            if (_currentWindow != null)
            {
                CloseWindow();
            }
            else if (_doodadEditor != null && _doodadEditor.Placing && _doodadEditor.Selection.Count > 0)
            {
                _doodadEditor.ClearSelection();
            }
            else
            {
                ClosePalette();
            }
        }
    }

    private void ParseCommandLine()
    {
        var args = new System.Collections.Generic.List<string>();
        args.AddRange(OS.GetCmdlineUserArgs());
        args.AddRange(OS.GetCmdlineArgs());

        string palette = null;
        string window = null;
        bool smoke = false;

        foreach (var a in args)
        {
            if (a.StartsWith("--shot="))
            {
                _shotPath = CliPath.ResolveOutput(a.Substring("--shot=".Length));
                CliPath.EnsureDirectory(_shotPath);
            }
            else if (a.StartsWith("--select-unit="))
            {
                _selectUnitId = a.Substring("--select-unit=".Length);
            }
            else if (a == "--shot-view")
            {

                _shotView = true;
            }
            else if (a.StartsWith("--minimap-dump="))
            {

                string[] parts = a.Substring("--minimap-dump=".Length).Split('|');
                if (parts.Length == 2)
                {
                    MapDocument doc = MapDocument.Load(CliPath.Resolve(parts[0]));
                    Texture2D tex = MinimapPanel.BuildFromTerrain(doc.Terrain);
                    string output = CliPath.ResolveOutput(parts[1]);
                    CliPath.EnsureDirectory(output);
                    tex.GetImage().SavePng(output);
                    GD.Print($"[MINIMAP] {output} {tex.GetWidth()}x{tex.GetHeight()}");
                    GetTree().Quit();
                    return;
                }
            }
            else if (a.StartsWith("--yaw=") && float.TryParse(a.Substring("--yaw=".Length), out float yaw))
            {
                _startupYaw = yaw;
            }
            else if (a.StartsWith("--pitch=") && float.TryParse(a.Substring("--pitch=".Length), out float pitch))
            {
                _startupPitch = pitch;
            }
            else if (a == "--no-minimap")
            {
                _startupMinimap = false;
            }
            else if (a == "--no-lighting")
            {
                _startupLighting = false;
            }
            else if (a.StartsWith("--cam="))
            {
                string[] xyz = a.Substring("--cam=".Length).Split(',');
                if (xyz.Length == 3
                    && float.TryParse(xyz[0], out float cx)
                    && float.TryParse(xyz[1], out float cy)
                    && float.TryParse(xyz[2], out float cz))
                {
                    _startupCamera = new Vector3(cx, cy, cz);
                }
            }
            else if (a.StartsWith("--fov=") && float.TryParse(a.Substring("--fov=".Length), out float fov))
            {
                _startupFov = fov;
            }
            else if (a.StartsWith("--view-size="))
            {
                string[] wh = a.Substring("--view-size=".Length).Split('x');
                if (wh.Length == 2 && int.TryParse(wh[0], out int vw) && int.TryParse(wh[1], out int vh))
                {
                    _viewSize = new Vector2I(vw, vh);
                }
            }
            else if (a.StartsWith("--frames=") && int.TryParse(a.Substring("--frames=".Length), out int f))
            {
                _shotFrames = f;
            }
            else if (a.StartsWith("--palette="))
            {
                palette = a.Substring("--palette=".Length);
            }
            else if (a.StartsWith("--window="))
            {
                window = a.Substring("--window=".Length);
            }
            else if (a == "--smoke")
            {
                smoke = true;
            }
            else if (a == "--camera-test")
            {
                _cameraTest = true;
            }
            else if (a == "--tooltip-probe")
            {
                _tooltipProbe = true;
            }
            else if (a == "--hotkey-test")
            {
                _hotkeyTest = true;
            }
            else if (a == "--doodad-brush-check")
            {
                _doodadBrushCheck = true;
            }
            else if (a == "--item-brush-check")
            {
                _itemBrushCheck = true;
            }
            else if (a == "--unit-place-check")
            {
                _unitPlaceCheck = true;
            }
            else if (a.StartsWith("--click-check="))
            {
                _clickCheck = a.Substring("--click-check=".Length);
            }
            else if (a == "--marquee-check")
            {
                _marqueeCheck = true;
            }
            else if (a == "--tileset-live-check")
            {
                _tilesetLiveCheck = true;
            }
            else if (a == "--brush-probe")
            {
                _brushProbe = true;
            }
            else if (a == "--flatten-cliff")
            {
                _flattenCliffCheck = true;
            }
            else if (a == "--press-open")
            {
                _pressOpenCheck = true;
            }
            else if (a.StartsWith("--delete-doodad="))
            {
                _deleteDoodadCheck = a.Substring("--delete-doodad=".Length);
            }
            else if (a == "--hotkey-input-test")
            {
                HotkeyProbe.StartInputPath(this);
            }
            else if (a.StartsWith("--focus="))
            {
                string[] xy = a.Substring("--focus=".Length).Split(',');
                if (xy.Length == 2 && float.TryParse(xy[0], out float fx) && float.TryParse(xy[1], out float fz))
                {
                    _startupFocus = new Vector2(fx, fz);
                }
            }
            else if (a.StartsWith("--reopen="))
            {

                _reopenPath = a.Substring("--reopen=".Length);
            }
            else if (a.StartsWith("--dist=") && float.TryParse(a.Substring("--dist=".Length), out float dist))
            {
                _startupDistance = dist;
            }
            else if (a.StartsWith("--settings-tab=") && int.TryParse(a.Substring("--settings-tab=".Length), out int settingsTab))
            {
                Windows.SettingsTab = settingsTab;
            }
            else if (a == "--map-dialog")
            {
                CallDeferred(nameof(ShowOpenMapDialog));
            }
            else if (a.StartsWith("--terrain-edit-test="))
            {
                _terrainEditTest = a.Substring("--terrain-edit-test=".Length);
            }
            else if (a.StartsWith("--map="))
            {
                _startupMap = a.Substring("--map=".Length);
            }
            else if (a.StartsWith("--export-scene="))
            {

                string[] parts = a.Substring("--export-scene=".Length).Split('|');
                if (parts.Length == 2)
                {
                    WorldEdit.Assets.MapSceneExporter.Export(
                        CliPath.Resolve(parts[0]), CliPath.ResolveOutput(parts[1]));
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--scene="))
            {
                _startupScene = a.Substring("--scene=".Length);
            }
            else if (a == "--no-brush")
            {
                _noBrush = true;
            }
            else if (a.StartsWith("--art-lab-terrain="))
            {

                WorldEdit.Assets.TerrainLabExporter.Export(a.Substring("--art-lab-terrain=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--art-lab-units="))
            {

                WorldEdit.Assets.UnitLabExporter.Export(a.Substring("--art-lab-units=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--game-dir="))
            {
            }
            else if (a.StartsWith("--shot-diff="))
            {
                string[] parts = a.Substring("--shot-diff=".Length).Split('|');
                if (parts.Length >= 2)
                {
                    int block = parts.Length > 2 && int.TryParse(parts[2], out int parsed) ? parsed : 64;
                    WorldEdit.Core.Tools.ShotCli.Diff(parts[0], parts[1], block);
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--shot-mirror="))
            {
                string[] parts = a.Substring("--shot-mirror=".Length).Split('|');
                if (parts.Length == 2)
                {
                    WorldEdit.Core.Tools.ShotCli.Mirror(parts[0], parts[1]);
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--shot-water="))
            {
                string[] parts = a.Substring("--shot-water=".Length).Split('|');
                if (parts.Length == 2)
                {
                    WorldEdit.Core.Tools.ShotCli.Water(parts[0], parts[1]);
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--crop="))
            {

                string[] parts = a.Substring("--crop=".Length).Split('|');
                if (parts.Length >= 3)
                {
                    string[] box = parts[2].Split(',');
                    if (box.Length == 4)
                    {
                        int scale = parts.Length > 3 && int.TryParse(parts[3], out int parsed) ? parsed : 3;
                        WorldEdit.Core.Tools.ShotCli.Crop(
                            parts[0], parts[1],
                            int.Parse(box[0]), int.Parse(box[1]),
                            int.Parse(box[2]), int.Parse(box[3]), scale);
                    }
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--w3e-probe="))
            {

                string[] parts = a.Substring("--w3e-probe=".Length).Split('|');
                if (parts.Length >= 2)
                {
                    WorldEdit.Core.Tools.TerraCli.Probe(parts[0], parts[1], parts.Length > 2 ? parts[2] : "");
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--draw-tiles="))
            {

                string[] parts = a.Substring("--draw-tiles=".Length).Split('|');
                if (parts.Length >= 2)
                {
                    WorldEdit.Core.Tools.TerraCli.DrawTiles(
                        parts[0], parts[1],
                        parts.Length > 2 ? parts[2] : "",
                        parts.Length > 3 ? parts[3] : "",
                        parts.Length > 4 ? parts[4] : "");
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--unit-dump="))
            {
                WorldEdit.Core.Tools.TerraCli.DumpUnits(a.Substring("--unit-dump=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--doodad-dump="))
            {
                WorldEdit.Core.Tools.TerraCli.DumpDoodads(a.Substring("--doodad-dump=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--pathing-sync-check="))
            {
                PathingSyncCheck.Run(a.Substring("--pathing-sync-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--unit-palette-check="))
            {
                UnitPaletteCheck.Run(a.Substring("--unit-palette-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--doodad-palette-check="))
            {
                DoodadPaletteCheck.Run(a.Substring("--doodad-palette-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--item-palette-check="))
            {
                ItemPaletteCheck.Run(a.Substring("--item-palette-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--terrain-tools-check="))
            {
                string[] parts = a.Substring("--terrain-tools-check=".Length).Split('|');
                TerrainToolsCheck.Run(parts[0], parts.Length > 1 ? parts[1] : null);
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--terrain-pathingsync-check="))
            {
                TerrainPathingStrokeCheck.Run(a.Substring("--terrain-pathingsync-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--pathing-brush-check="))
            {
                PathingBrushCheck.Run(a.Substring("--pathing-brush-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--object-editor-check="))
            {
                ObjectEditor.ObjectEditorCheck.Run(a.Substring("--object-editor-check=".Length));
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--object-data-roundtrip="))
            {
                foreach (string file in a.Substring("--object-data-roundtrip=".Length).Split('|'))
                {
                    if (file.Length > 0)
                    {
                        ObjectEditor.ObjectEditorCheck.RoundTrip(file);
                    }
                }
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--paint-map="))
            {

                string[] parts = a.Substring("--paint-map=".Length).Split('|');
                WorldEdit.Core.Tools.TerraCli.PaintMap(
                    parts[0],
                    parts.Length > 1 ? parts[1] : "",
                    parts.Length > 2 ? parts[2] : "");
                GetTree().Quit();
                return;
            }
            else if (a.StartsWith("--map-saveas="))
            {
                string[] parts = a.Substring("--map-saveas=".Length).Split('|');
                if (parts.Length == 3)
                {
                    WorldEdit.Core.Tools.MapCli.SaveAs(parts[0], parts[1], parts[2]);
                }
                GetTree().Quit();
                return;            }
            else if (a.StartsWith("--map-report="))
            {
                WorldEdit.Core.Tools.MapCli.Report(a.Substring("--map-report=".Length));
                GetTree().Quit();
                return;
            }
            else if (a == "--check-tabs")
            {
                _checkTabs = true;
            }
            else if (a.StartsWith("--tab=") && int.TryParse(a.Substring("--tab=".Length), out int tab))
            {
                _ribbon.CurrentTab = tab;
            }
        }

        SetMinimapVisible(_startupMinimap);
        _view.SetLighting(_startupLighting);

        if (_startupFov > 0f)
        {
            _view.SetFov(_startupFov);
        }

        if (_viewSize.X > 0 && _viewSize.Y > 0)
        {
            _view.SetViewSize(_viewSize);
        }

        if (palette != null)
        {
            if (palette == "none")
            {
                ClosePalette();
            }
            else
            {
                ClosePalette();
                OpenPalette(palette);
            }
        }

        if (_brushProbe)
        {
            _brushProbe = false;
            GetTree().CreateTimer(0.35).Timeout += RunBrushProbe;
        }

        if (_marqueeCheck)
        {
            _marqueeCheck = false;
            GetTree().CreateTimer(0.35).Timeout += RunMarqueeCheck;
        }

        if (_tilesetLiveCheck)
        {
            _tilesetLiveCheck = false;
            GetTree().CreateTimer(0.5).Timeout += RunTilesetLiveCheck;
        }

        if (_flattenCliffCheck)
        {
            _flattenCliffCheck = false;
            GetTree().CreateTimer(0.35).Timeout += RunFlattenCliffCheck;
        }

        if (_pressOpenCheck)
        {
            _pressOpenCheck = false;
            GetTree().CreateTimer(0.4).Timeout += RunPressOpen;
        }

        if (window != null)
        {
            if (_startupMap != null || _startupScene != null)
            {
                _pendingWindow = window;
            }
            else
            {
                OpenWindow(window);
            }
        }

        if (_startupScene != null)
        {

            if (_noBrush)
            {
                _view.SetBrushVisible(false);
            }
            CallDeferred(nameof(OpenSceneFile), _startupScene);
        }
        else if (_startupMap != null)
        {
            CallDeferred(nameof(OpenMapFile), _startupMap);
            if (_reopenPath != null)
            {
                string second = _reopenPath;
                _reopenPath = null;
                GetTree().CreateTimer(0.8).Timeout += () => OpenMapFile(second);
            }
        }

        if (smoke)
        {

            if (_startupMap != null)
            {
                _smokePending = true;
            }
            else
            {
                RunSmokeTest();
            }
        }
    }

    private void RunSmokeTest()
    {
        string[] ids =
        {
            "file.new", "file.open", "file.save", "file.save_as", "ui.mapinfo", "ui.settings",
            "ui.terrain", "ui.terrain", "ui.doodads", "ui.doodads", "ui.pathing", "ui.pathing",
            "ui.units", "ui.units", "ui.items", "ui.items", "ui.regions", "ui.regions",
            "ui.trigger", "ui.import", "ui.tilesetter", "ui.tilepather",
            "ui.objecteditor", "ui.soundeditor", "ui.players", "ui.hierarchy",
            "edit.undo", "edit.redo", "view.reset_camera", "view.switch_camera",
            "terrain.cliff.压平", "terrain.deform.抬升", "doodad.select", "region.add",
        };

        int ok = 0;
        foreach (var id in ids)
        {
            OnStubFired(id);
            ok++;
        }
        ToggleDoodadsVisible();
        ToggleDoodadsVisible();
        ToggleUnitsVisible();
        ToggleUnitsVisible();
        TogglePathingLayer(PathingLayer.Ground);
        TogglePathingLayer(PathingLayer.Building);
        TogglePathingLayer(PathingLayer.Flying);
        TogglePathingLayer(PathingLayer.Building);
        TogglePathingLayer(PathingLayer.Flying);
        TogglePathingLayer(PathingLayer.Ground);
        ToggleWireframe();
        ToggleWireframe();
        GD.Print($"[SMOKE] {ok}/{ids.Length} actions ok, palette={_paletteId ?? "none"}, window={_currentWindow?.Title ?? "none"}");
        GetTree().Quit();
    }
}
