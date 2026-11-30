using Godot;
using System;
using System.Collections.Generic;
using WorldEdit.Assets;
using WorldEdit.Core.Formats.W3x;
using WorldEdit.Core.Map;
using WorldEdit.Edit;
using WorldEdit.World;
using WorldEditor.Game;

namespace WorldEdit;

[Flags]
public enum PathingLayer
{
    None = 0,
    Ground = 1,
    Building = 2,
    Flying = 4,
}

public enum SelectTargetKind
{
    Unit,
    Doodad,
}

public readonly struct SelectTarget
{
    public SelectTargetKind Kind { get; }
    public UnitPlacement Unit { get; }
    public DoodadPlacement Doodad { get; }

    private SelectTarget(SelectTargetKind kind, UnitPlacement unit, DoodadPlacement doodad)
    {
        Kind = kind;
        Unit = unit;
        Doodad = doodad;
    }

    public static SelectTarget FromUnit(UnitPlacement entry) => new(SelectTargetKind.Unit, entry, null);

    public static SelectTarget FromDoodad(DoodadPlacement entry) => new(SelectTargetKind.Doodad, null, entry);
}

public partial class ViewportPanel : SubViewportContainer
{
    public const int Cells = 48;
    public const float CellSize = 128f;
    public const float WaterLevel = 14f;

    public float MaxCameraHeight { get; set; } = 12000f;

    public event Action CameraChanged;

    public float Fov => _fov;
    public float Yaw => _yaw;
    public float Pitch => _pitch;
    public float Distance => _dist;

    public Vector3 CameraPosition => _cam?.Position ?? Vector3.Zero;

    public Vector2 TargetTile => WorldToMap(_target);

    public float TargetHeight => _target.Y;

    public bool UnitsVisible => _unitsVisible;
    public bool DoodadsVisible => _doodadsVisible;
    public bool ParticlesVisible => _particlesVisible;
    public bool WaterVisible => _waterVisible;
    public bool ShadowVisible => _shadowVisible;
    public bool PathingVisible(PathingLayer layer) => (_pathingLayers & layer) != 0;
    public bool BrushVisible => _brushVisible;
    public bool Wireframe => _wireframe;

    public event Action<Vector2, float> CursorMoved;
    public event Action<Vector3> WorldPressed;
    public event Action<Vector3> WorldDragged;
    public event Action WorldReleased;
    public event Action<Rect2> MarqueeReleased;
    public event Action<Vector2I> BrushPressed;
    public event Action<Vector2I> BrushDragged;
    public event Action BrushReleased;

    private Vector2I _hoverTile;
    private SelectionMarquee _marquee;
    private Vector2 _marqueeOrigin;
    private bool _marqueePending;
    private bool _marqueeActive;

    public bool MarqueeActive => _marqueeActive;

    public Func<int, bool> WheelHandler;
    private bool _hasHoverTile;

    private SubViewport _vp;
    private Camera3D _cam;
    private Node3D _ring;
    private MeshInstance3D _ringMesh;
    private StandardMaterial3D _ringMat;
    private TerrainBrushShape _brushShape = TerrainBrushShape.Circle;
    private int _brushCells = 5;
    private (int X, int Y, int Size, TerrainBrushShape Shape)? _brushPreviewKey;

    private Node3D _mapRoot;
    private Node3D _unitsRoot;
    private Node3D _doodadsRoot;
    private Node3D _pathingRoot;
    private W3mPathing _pathing;
    private byte[] _objectPathing;
    private ShaderMaterial _pathingMaterial;
    private bool _unitsVisible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-units") < 0;
    private bool _doodadsVisible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-doodads") < 0;
    private PathingLayer _pathingLayers = ParsePathingLayers();
    private bool _brushVisible = true;
    private bool _wireframe = Array.IndexOf(OS.GetCmdlineUserArgs(), "--wireframe") >= 0;

    private Vector2 _mapSize = new Vector2(Cells, Cells);
    private W3eTerrain _terrain;
    private MapWorldBuilder _world;
    private SceneLighting _sceneLighting;
    private bool _lighting = true;
    private bool _particlesVisible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-particles") < 0;
    private bool _waterVisible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-water") < 0;
    private bool _shadowVisible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-shadow") < 0;
    private readonly Dictionary<(int X, int Y), MeshInstance3D> _pathingChunks = new();
    private readonly Dictionary<DoodadPlacement, Node3D> _doodadNodes = new();
    private readonly Dictionary<DoodadPlacement, int> _doodadVariations = new();
    private readonly Dictionary<DoodadPlacement, UnitSelectionCircle> _doodadSelectionNodes = new();
    private readonly Dictionary<UnitPlacement, Node3D> _unitNodes = new();
    private readonly List<UnitSelectionCircle> _unitSelectionCircles = new();

    private Node3D _doodadPreviewNode;
    private MeshInstance3D _doodadPreviewMesh;
    private Node3D _doodadBrushModelNode;
    private string _doodadBrushModelId = "";
    private uint _doodadBrushModelVariation;
    private float _doodadBrushModelAngle;
    private float _doodadBrushModelScale = 1f;
    private string _doodadBrushModelBuiltId = "";
    private uint _doodadBrushModelBuiltVariation;
    private DoodadDefinition _doodadPreviewDefinition;
    private DoodadPathingMask _doodadPreviewMask;
    private float _doodadPreviewAngle;
    private (int X, int Y, int Rotation)? _doodadPreviewKey;
    private bool _pathingPreviewOn;
    private int _pathingPreviewSize = 5;
    private PathingBrushShape _pathingPreviewShape = PathingBrushShape.Circle;
    private byte _pathingPreviewMask = W3mPathing.Unwalkable;
    private Node3D _pathingPreviewNode;
    private MeshInstance3D _pathingPreviewMesh;
    private (int X, int Y, int Size, PathingBrushShape Shape, byte Mask)? _pathingPreviewKey;
    private Node3D _unitBrushPreview;
    private string _unitBrushPreviewId;
    private bool _unitBrushPreviewItem;
    private bool _brushCursorEnabled = true;
    private W3rRegions _regionData;
    private W3rRegion _regionSelection;
    private Node3D _regionRoot;
    private MeshInstance3D _regionMesh;
    private Node3D _regionPreviewRoot;
    private MeshInstance3D _regionPreviewMesh;
    private bool _gridVisible = true;
    private Node3D _gridRoot;
    private MeshInstance3D _gridMesh;

    public const float HiveWeFov = 50.705f;

    private float _fov = HiveWeFov;
    private float _yaw = 35f;
    private float _pitch = -46f;
    private float _dist = 2900f;
    private Vector3 _target = new Vector3(-Cells * CellSize * 0.5f, 30f, Cells * CellSize * 0.5f);

    public ViewportPanel()
    {
        Stretch = true;
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        MouseFilter = Control.MouseFilterEnum.Stop;
        ClipContents = true;
    }

    public void SetViewSize(Vector2I size)
    {
        Stretch = false;
        _vp.Size = size;
    }

    public void SetFov(float fov)
    {
        _fov = Mathf.Clamp(fov, 10f, 140f);
        if (_cam != null)
        {
            _cam.Fov = _fov;
        }
        CameraChanged?.Invoke();
    }

    public void SetOrbit(float yaw, float pitch)
    {
        _yaw = yaw;
        _pitch = Mathf.Clamp(pitch, -88f, -6f);
        UpdateCamera();
    }

    public void SetTargetHeight(float height)
    {
        _target = new Vector3(_target.X, Mathf.Clamp(height, -200f, MaxCameraHeight), _target.Z);
        ClampTarget();
        UpdateCamera();
    }

    public void SetCameraPosition(Vector3 position)
    {
        float yaw = Mathf.DegToRad(_yaw);
        float pitch = Mathf.DegToRad(_pitch);
        var forward = new Vector3(
            -Mathf.Cos(pitch) * Mathf.Sin(yaw),
            Mathf.Sin(pitch),
            -Mathf.Cos(pitch) * Mathf.Cos(yaw));
        _target = position + forward * _dist;
        UpdateCamera();
    }

    public void MoveTargetToTile(Vector2 tile)
    {
        Vector2 world = MapToWorld(tile);
        float height = _terrain != null
            ? MapWorldBuilder.PickHeightAt(_terrain, world.X, world.Y)
            : _target.Y;
        _target = new Vector3(world.X, height, world.Y);
        ClampTarget();
        UpdateCamera();
    }

    public Image CaptureView()
    {
        return _vp.GetTexture().GetImage();
    }

    public Vector2 WorldToScreen(Vector3 world)
    {
        if (_cam == null)
        {
            return Vector2.Zero;
        }
        Vector2 pixel = _cam.UnprojectPosition(world);
        return pixel * (Size / _vp.Size);
    }

    public override void _Ready()
    {
        _vp = new SubViewport
        {
            Size = new Vector2I(1280, 720),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Disabled,
        };
        AddChild(_vp);

        BuildEnvironment();
        BuildRing();
        MouseExited += () =>
        {
            WorldReleased?.Invoke();
            BrushReleased?.Invoke();
        };
        if (_wireframe)
        {
            SetWireframe(true);
        }
        UpdateCamera();
    }

    public static string BackgroundHtml { get; private set; } = "000000";

    private static string ReadBackgroundFromCommandLine()
    {
        var args = new System.Collections.Generic.List<string>();
        args.AddRange(OS.GetCmdlineUserArgs());
        args.AddRange(OS.GetCmdlineArgs());
        foreach (string argument in args)
        {
            if (argument.StartsWith("--bg=") && argument.Length > "--bg=".Length)
            {
                return argument.Substring("--bg=".Length);
            }
        }
        return null;
    }

    private void BuildEnvironment()
    {
        BackgroundHtml = ReadBackgroundFromCommandLine() ?? BackgroundHtml;
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Color.FromHtml(BackgroundHtml),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = Color.FromHtml("9fb4c8"),
            AmbientLightEnergy = 0.62f,

            TonemapMode = Godot.Environment.ToneMapper.Linear,
            FogEnabled = false,
        };
        var we = new WorldEnvironment { Environment = env };
        _vp.AddChild(we);
    }

    public MapWorldBuilder World => _world;

    public W3eTerrain Terrain => _terrain;

    public void LoadMap(MapDocument document)
    {
        W3eTerrain terrain = document.Terrain;
        if (terrain == null)
        {
            GD.PushWarning("[MAP] 地图里没有 war3map.w3e，无法显示地形");
            return;
        }

        ClearMap();
        _terrain = terrain;
        _mapSize = new Vector2(terrain.Width - 1, terrain.Height - 1);

        FogSettings fog = FogSettings.FromW3i(document.Info);
        FogSettings.SetCurrent(fog);
        Color waterBase = War3WaterConfig.MapBaseColor(document.Info);
        List<DoodadShadow> shadows = CollectDoodadShadows(document.Doodads);
        byte[] bakedShadow = document.BakedShadow;

        _world = new MapWorldBuilder();
        _mapRoot = _world.Build(terrain, waterBase, fog, shadows, bakedShadow);
        _vp.AddChild(_mapRoot);

        BuildMapUnits(_mapRoot, terrain, document.Units);
        BuildMapDoodads(_mapRoot, terrain, document.Doodads);
        ApplyExtraVisibility();

        _sceneLighting = SceneLighting.Load(
            SceneLighting.ResolveTileset(document.Info?.Environment?.LightEnvTileset ?? 'A', terrain.Tileset), 8f);
        ApplySceneLighting();

        _pathing = document.Pathing;
        _objectPathing = document.ObjectPathing();
        if (_pathingLayers != PathingLayer.None)
        {
            EnsurePathingOverlay();
        }
        FrameCamera(terrain);

        int blight = 0, ramp = 0, wet = 0;
        foreach (W3eTerrain.Corner corner in terrain.Corners)
        {
            if (corner.Blight) blight++;
            if (corner.Ramp) ramp++;
            if (corner.HasWater) wet++;
        }
        GD.Print($"[MAP] 地形已生成: {terrain.Width}x{terrain.Height} 角点, {_mapSize.X * _mapSize.Y:0} tile, "
            + $"水面 y={_world.WaterY:0.0}, 疫病角点={blight}, 斜坡角点={ramp}, 水域角点={wet}");
        RefreshGridOverlay();
    }

    public void UnloadMap()
    {
        ClearMap();
    }

    private void ClearMap()
    {
        if (_mapRoot != null)
        {
            _vp.RemoveChild(_mapRoot);
            _mapRoot.QueueFree();
            _mapRoot = null;
        }

        _terrain = null;
        _world = null;
        _sceneLighting = null;
        _unitsRoot = null;
        _doodadsRoot = null;
        _pathingRoot = null;
        _pathing = null;
        _objectPathing = null;
        _pathingMaterial = null;
        _doodadNodes.Clear();
        _doodadVariations.Clear();
        foreach (UnitSelectionCircle ring in _doodadSelectionNodes.Values)
        {
            if (IsInstanceValid(ring))
            {
                ring.GetParent()?.RemoveChild(ring);
                ring.QueueFree();
            }
        }
        _doodadSelectionNodes.Clear();
        if (_doodadPreviewNode != null && IsInstanceValid(_doodadPreviewNode))
        {
            _doodadPreviewNode.GetParent()?.RemoveChild(_doodadPreviewNode);
            _doodadPreviewNode.QueueFree();
        }
        _doodadPreviewNode = null;
        _doodadPreviewMesh = null;
        HideDoodadBrushPreview();
        ClearDoodadBrushModel();
        if (_pathingPreviewNode != null && IsInstanceValid(_pathingPreviewNode))
        {
            _pathingPreviewNode.GetParent()?.RemoveChild(_pathingPreviewNode);
            _pathingPreviewNode.QueueFree();
        }
        _pathingPreviewNode = null;
        _pathingPreviewMesh = null;
        _pathingPreviewKey = null;
        _pathingPreviewOn = false;
        ClearUnitBrushPreview();
        _unitNodes.Clear();
        HideUnitSelection();
        _pathingChunks.Clear();
        _regionData = null;
        _regionSelection = null;
        DetachOverlayNode(ref _regionRoot, ref _regionMesh);
        DetachOverlayNode(ref _regionPreviewRoot, ref _regionPreviewMesh);
        DetachOverlayNode(ref _gridRoot, ref _gridMesh);
        _mapSize = new Vector2(Cells, Cells);
    }

    private void DetachOverlayNode(ref Node3D root, ref MeshInstance3D mesh)
    {
        mesh = null;
        if (root == null)
        {
            return;
        }
        if (IsInstanceValid(root))
        {
            root.GetParent()?.RemoveChild(root);
            root.QueueFree();
        }
        root = null;
    }

    private void ApplySceneLighting()
    {
        if (_mapRoot == null)
        {
            return;
        }
        if (_lighting && _sceneLighting != null)
        {
            SceneLightRig.Apply(_mapRoot, _sceneLighting.Terrain, _sceneLighting.Units);
        }
        else
        {
            SceneLight neutral = new SceneLight(new Vector3(-0.3f, 0.3f, 0.25f).Normalized(),
                Vector3.Zero, 0f, Vector3.One, 1f);
            SceneLightRig.ForEachMaterial(_mapRoot, material => SceneLightRig.Write(material, neutral));
        }
        if (_world != null)
        {
            _world.SetWaterLighting(_lighting);
        }
    }

    public void SetLighting(bool on)
    {
        _lighting = on;
        ApplySceneLighting();
        GD.Print($"[VIEW] 光照={(on ? "开" : "关")}");
    }

    private List<DoodadShadow> CollectDoodadShadows(W3oDoodads doodads)
    {
        var shadows = new List<DoodadShadow>();
        if (doodads == null)
        {
            return shadows;
        }
        foreach (DoodadPlacement entry in doodads.Entries)
        {
            if (TryDoodadShadow(entry, out DoodadShadow shadow))
            {
                shadows.Add(shadow);
            }
        }
        return shadows;
    }

    private bool TryDoodadShadow(DoodadPlacement entry, out DoodadShadow shadow)
    {
        shadow = null;
        if (entry == null || _terrain == null || entry.Hidden || entry.Dead)
        {
            return false;
        }
        DoodadDefinition definition = DoodadMeshLibrary.Describe(entry.Id);
        if (string.IsNullOrEmpty(definition?.Shadow))
        {
            return false;
        }
        shadow = new DoodadShadow(
            definition.Shadow,
            new Vector3(-(entry.X - _terrain.OffsetX), entry.Z, entry.Y - _terrain.OffsetY),
            entry);
        return true;
    }

    private void SyncDoodadShadow(DoodadPlacement entry)
    {
        TerrainShadowMap shadows = _world?.Shadows;
        if (shadows == null || entry == null)
        {
            return;
        }
        if (TryDoodadShadow(entry, out DoodadShadow shadow))
        {
            shadows.Apply(shadow);
        }
        else
        {
            shadows.Remove(entry);
        }
    }

    public void RebuildRegion(Rect2I tiles)
    {
        if (_world == null)
        {
            return;
        }
        _world.RebuildTerrainRegion(tiles);
        _world.Shadows?.ClearBakedRegion(tiles);
        if (_pathing != null && _pathingLayers != PathingLayer.None)
        {
            RebuildPathingChunks(tiles);
        }
    }

    public void SetUnitsVisible(bool visible)
    {
        _unitsVisible = visible;
        if (_unitsRoot != null && IsInstanceValid(_unitsRoot))
        {
            _unitsRoot.Visible = visible;
        }
        GD.Print($"[VIEW] 单位={(visible ? "显示" : "隐藏")}（{_unitsRoot?.GetChildCount() ?? 0} 个）");
    }

    public void SetDoodadsVisible(bool visible)
    {
        _doodadsVisible = visible;
        if (_doodadsRoot != null && IsInstanceValid(_doodadsRoot))
        {
            _doodadsRoot.Visible = visible;
        }
        GD.Print($"[VIEW] 装饰物={(visible ? "显示" : "隐藏")}（{_doodadsRoot?.GetChildCount() ?? 0} 个）");
    }

    public void SetParticlesVisible(bool visible)
    {
        _particlesVisible = visible;
        if (_mapRoot != null)
        {
            SetParticlesEnabled(_mapRoot, visible);
        }
        GD.Print($"[VIEW] 粒子={(visible ? "显示" : "隐藏")}");
    }

    public void SetWaterVisible(bool visible)
    {
        _waterVisible = visible;
        SetChildrenVisibility("MapWater_", visible);
        GD.Print($"[VIEW] 水面={(visible ? "显示" : "隐藏")}");
    }

    public void SetShadowVisible(bool visible)
    {
        _shadowVisible = visible;
        _world?.SetShadowEnabled(visible);
        GD.Print($"[VIEW] 地形阴影={(visible ? "显示" : "隐藏")}");
    }

    private void ApplyExtraVisibility()
    {
        SetParticlesVisible(_particlesVisible);
        SetWaterVisible(_waterVisible);
        SetShadowVisible(_shadowVisible);
    }

    private void SetChildrenVisibility(string namePrefix, bool visible)
    {
        if (_mapRoot == null || !IsInstanceValid(_mapRoot))
        {
            return;
        }
        foreach (Node child in _mapRoot.GetChildren())
        {
            if (child is Node3D node3D && child.Name.ToString().StartsWith(namePrefix, StringComparison.Ordinal))
            {
                node3D.Visible = visible;
            }
        }
    }

    private static void SetParticlesEnabled(Node node, bool enabled)
    {
        if (node is GpuParticles3D gpu)
        {
            gpu.Emitting = enabled;
            gpu.Visible = enabled;
        }
        else if (node is CpuParticles3D cpu)
        {
            cpu.Emitting = enabled;
            cpu.Visible = enabled;
        }
        foreach (Node child in node.GetChildren())
        {
            SetParticlesEnabled(child, enabled);
        }
    }

    public void SetPathingVisible(PathingLayer layer, bool visible)
    {
        _pathingLayers = visible ? _pathingLayers | layer : _pathingLayers & ~layer;
        if (_pathingLayers != PathingLayer.None)
        {
            EnsurePathingOverlay();
            RefreshPathingTexture();
        }
        if (_pathingRoot != null && IsInstanceValid(_pathingRoot))
        {
            _pathingRoot.Visible = _pathingLayers != PathingLayer.None;
        }
        GD.Print($"[VIEW] 寻路 {LayerName(layer)}={(visible ? "开" : "关")}，"
            + $"当前 {_pathingLayers}{(_pathing == null ? "（这张图没有 war3map.wpm）" : "")}");
    }

    public static string LayerName(PathingLayer layer)
    {
        return layer switch
        {
            PathingLayer.Ground => "地面",
            PathingLayer.Building => "建筑",
            PathingLayer.Flying => "飞行",
            _ => layer.ToString(),
        };
    }

    public void SetPathing(W3mPathing pathing)
    {
        _pathing = pathing;
        if (_pathing == null)
        {
            ClearPathingOverlay();
            return;
        }
        if (_pathingLayers != PathingLayer.None)
        {
            EnsurePathingOverlay();
        }
        RefreshPathingTexture();
    }

    private void ClearPathingOverlay()
    {
        if (_pathingRoot != null && IsInstanceValid(_pathingRoot))
        {
            _pathingRoot.GetParent()?.RemoveChild(_pathingRoot);
            _pathingRoot.QueueFree();
        }
        _pathingRoot = null;
        _pathingMaterial = null;
        _pathingChunks.Clear();
    }

    public void SetObjectPathing(byte[] bits)
    {
        _objectPathing = bits;
        RefreshPathingTexture();
    }

    public void RefreshGroundTextures()
    {
        _world?.RefreshGroundTextures();
        if (_pathingRoot != null && IsInstanceValid(_pathingRoot) && _terrain != null)
        {
            RebuildPathingChunks(new Rect2I(0, 0, Math.Max(_terrain.Width - 1, 1),
                Math.Max(_terrain.Height - 1, 1)));
        }
    }

    public void RefreshDoodadHeights()
    {
        int moved = 0;
        foreach (KeyValuePair<DoodadPlacement, Node3D> pair in _doodadNodes)
        {
            Node3D node = pair.Value;
            if (node == null || !IsInstanceValid(node))
            {
                continue;
            }
            Vector3 position = node.Position;
            if (Mathf.Abs(position.Y - pair.Key.Z) < 0.001f)
            {
                continue;
            }
            node.Position = new Vector3(position.X, pair.Key.Z, position.Z);
            moved++;
        }
        if (moved > 0)
        {
            GD.Print($"[DOODAD] 装饰物 Z 已更新 {moved} 个");
        }
    }

    public void RefreshPathingTexture()
    {
        if (_pathingMaterial == null || !IsInstanceValid(_pathingMaterial) || _pathing == null)
        {
            return;
        }
        Image image = BuildPathingImage(_pathing, _objectPathing, _pathingLayers, out _, out _, out _);
        _pathingMaterial.SetShaderParameter("pathing_texture", ImageTexture.CreateFromImage(image));
    }

    private static PathingLayer ParsePathingLayers()
    {
        PathingLayer layers = PathingLayer.None;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--pathing")
            {
                layers |= PathingLayer.Ground;
            }
            else if (arg.StartsWith("--pathing=", StringComparison.Ordinal))
            {
                foreach (string name in arg["--pathing=".Length..].Split(','))
                {
                    if (Enum.TryParse(name.Trim(), true, out PathingLayer layer))
                    {
                        layers |= layer;
                    }
                }
            }
        }
        return layers;
    }

    public void SetBrushVisible(bool visible)
    {
        _brushVisible = visible;
        if (!visible && _ring != null && IsInstanceValid(_ring))
        {
            _ring.Visible = false;
        }
        GD.Print($"[VIEW] 笔刷高亮={(visible ? "显示" : "隐藏")}");
    }

    public void SetWireframe(bool visible)
    {
        _wireframe = visible;
        if (visible)
        {
            RenderingServer.SetDebugGenerateWireframes(true);
        }
        if (_vp != null)
        {
            _vp.DebugDraw = visible ? Viewport.DebugDrawEnum.Wireframe : Viewport.DebugDrawEnum.Disabled;
        }
        GD.Print($"[VIEW] 线框={(visible ? "开" : "关")}");
    }

    private static int ApplyUnitTextureFilter(Node node)
    {
        int changed = 0;
        if (node is MeshInstance3D instance && instance.Mesh != null)
        {
            for (int surface = 0; surface < instance.Mesh.GetSurfaceCount(); surface++)
            {
                Material material = instance.MaterialOverride
                    ?? instance.GetSurfaceOverrideMaterial(surface)
                    ?? instance.Mesh.SurfaceGetMaterial(surface);
                if (material is BaseMaterial3D base3D)
                {

                    base3D.TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear;
                    base3D.TextureRepeat = false;
                    changed++;
                }
            }
        }
        foreach (Node child in node.GetChildren())
        {
            changed += ApplyUnitTextureFilter(child);
        }
        return changed;
    }

    private int BuildMapUnits(Node3D root, W3eTerrain terrain, W3oUnits units)
    {
        if (units == null)
        {
            return 0;
        }

        var holder = new Node3D { Name = "MapUnits" };
        root.AddChild(holder);
        _unitsRoot = holder;
        holder.Visible = _unitsVisible;

        int placed = 0;
        int skipped = 0;
        int materialSlots = 0;

        foreach (UnitPlacement entry in units.Entries)
        {
            if (!entry.IsItem && entry.Id == "sloc")
            {
                skipped++;
                continue;
            }

            Node3D instance = CreateUnitNode(holder, entry, terrain.OffsetX, terrain.OffsetY);
            if (instance == null)
            {
                skipped++;
                continue;
            }

            materialSlots += ApplyUnitTextureFilter(instance);
            placed++;
        }

        GD.Print($"[UNIT] 单位 {placed} 个(模型 {UnitMeshLibrary.Count} 种),跳过 {skipped} 个,材质槽 {materialSlots} 个");
        return placed;
    }

    private Node3D CreateUnitNode(Node3D holder, UnitPlacement entry, float offsetX, float offsetY)
    {
        if (_unitNodes.TryGetValue(entry, out Node3D existing) && IsInstanceValid(existing))
        {
            return existing;
        }

        UnitModel model = UnitMeshLibrary.Get(entry.Id, entry.IsItem);
        if (model?.Scene == null)
        {
            return null;
        }

        var instance = model.Scene.Instantiate<Node3D>();

        instance.Position = new Vector3(
            -(entry.X - offsetX),
            entry.Z,
            entry.Y - offsetY);

        instance.Rotation = new Vector3(0f, Mathf.Pi + entry.Angle, 0f);
        instance.Scale = Vector3.One * model.Scale;
        instance.Name = $"{entry.Id}_{_unitNodes.Count}";
        ModelLibrary.ApplyMissingMaterials(instance, model.ScenePath);
        ApplyUnitTeamColor(instance, entry);
        holder.AddChild(instance);
        ApplyIdleSequence(instance, entry.Id);
        _unitNodes[entry] = instance;
        return instance;
    }

    private static void ApplyIdleSequence(Node3D instance, string unitId)
    {
        string[] tags = UnitAnimationProperties.Tags(unitId);
        if (tags.Length == 0)
        {
            return;
        }
        AnimationPlayer player = null;
        foreach (Node child in instance.FindChildren("*", "AnimationPlayer", true, false))
        {
            if (child is AnimationPlayer found)
            {
                player = found;
                break;
            }
        }
        if (player == null)
        {
            return;
        }

        string best = null;
        int bestTokens = int.MaxValue;
        foreach (string animation in player.GetAnimationList())
        {
            string[] tokens = animation.ToLowerInvariant().Split(new[] { ' ', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
            bool hasStand = false;
            foreach (string token in tokens)
            {
                if (token == "stand")
                {
                    hasStand = true;
                    break;
                }
            }
            if (!hasStand)
            {
                continue;
            }
            bool matches = true;
            foreach (string tag in tags)
            {
                bool found = false;
                foreach (string token in tokens)
                {
                    if (token.Equals(tag, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    matches = false;
                    break;
                }
            }
            if (!matches || tokens.Length >= bestTokens)
            {
                continue;
            }
            best = animation;
            bestTokens = tokens.Length;
        }
        if (best == null)
        {
            return;
        }

        foreach (Node child in instance.FindChildren("*", "AnimationTree", true, false))
        {
            if (child is AnimationTree tree)
            {
                tree.Active = false;
            }
        }
        player.Play(best);
        player.Seek(0.0, true);
    }

    private static void ApplyUnitTeamColor(Node3D unit, UnitPlacement entry)
        => UnitTeamColor.Apply(unit, TeamColorStyle.IndexFor(
            (int)entry.Player,
            entry.CustomTeamColor,
            UnitPlacementStyle.TeamColor(entry.Id, entry.IsItem)));

    public void AddUnit(UnitPlacement entry)
    {
        if (entry == null || _terrain == null || _unitsRoot == null || !IsInstanceValid(_unitsRoot))
        {
            return;
        }

        if (!entry.IsItem && entry.Id == "sloc")
        {
            return;
        }

        CreateUnitNode(_unitsRoot, entry, _terrain.OffsetX, _terrain.OffsetY);
    }

    public void RemoveUnit(UnitPlacement entry)
    {
        if (entry == null || !_unitNodes.TryGetValue(entry, out Node3D node))
        {
            return;
        }

        _unitNodes.Remove(entry);
        if (IsInstanceValid(node))
        {
            node.GetParent()?.RemoveChild(node);
            node.QueueFree();
        }
    }

    public void UpdateUnit(UnitPlacement entry)
    {
        if (entry == null || _terrain == null)
        {
            return;
        }
        if (!_unitNodes.TryGetValue(entry, out Node3D node) || !IsInstanceValid(node))
        {
            AddUnit(entry);
            return;
        }
        node.Position = new Vector3(
            -(entry.X - _terrain.OffsetX),
            entry.Z,
            entry.Y - _terrain.OffsetY);
        node.Rotation = new Vector3(0f, Mathf.Pi + entry.Angle, 0f);
    }

    public void RefreshUnitHeights()
    {
        if (_terrain == null)
        {
            return;
        }
        foreach (UnitPlacement entry in new List<UnitPlacement>(_unitNodes.Keys))
        {
            UpdateUnit(entry);
        }
    }

    public void SetUnitBrushPreview(string id, bool isItem, float angle, Vector3? position = null)
    {
        if (string.IsNullOrEmpty(id))
        {
            ClearUnitBrushPreview();
            return;
        }
        if (id == _unitBrushPreviewId && isItem == _unitBrushPreviewItem && _unitBrushPreview != null
            && IsInstanceValid(_unitBrushPreview))
        {
            _unitBrushPreview.Rotation = new Vector3(0f, Mathf.Pi + angle, 0f);
            if (position.HasValue)
            {
                _unitBrushPreview.Position = position.Value;
                _unitBrushPreview.Visible = true;
            }
            return;
        }

        ClearUnitBrushPreview();
        UnitModel model = UnitMeshLibrary.Get(id, isItem);
        if (model?.Scene == null)
        {
            return;
        }

        var instance = model.Scene.Instantiate<Node3D>();
        instance.Rotation = new Vector3(0f, Mathf.Pi + angle, 0f);
        instance.Scale = Vector3.One * model.Scale;
        instance.Name = "UnitBrushPreview";
        ModelLibrary.ApplyMissingMaterials(instance, model.ScenePath);
        ApplyUnitTextureFilter(instance);
        UnitTeamColor.Apply(instance, TeamColorStyle.IndexFor(
            (int)ViewPlayer, -1, UnitPlacementStyle.TeamColor(id, isItem)));
        instance.Visible = position.HasValue;
        if (position.HasValue)
        {
            instance.Position = position.Value;
        }
        if (_unitsRoot != null && IsInstanceValid(_unitsRoot))
        {
            _unitsRoot.AddChild(instance);
        }
        else if (_mapRoot != null && IsInstanceValid(_mapRoot))
        {
            _mapRoot.AddChild(instance);
        }
        else
        {
            _vp.AddChild(instance);
        }
        ApplyIdleSequence(instance, id);
        _unitBrushPreview = instance;
        _unitBrushPreviewId = id;
        _unitBrushPreviewItem = isItem;
    }


    public void HideUnitBrushPreview()
    {
        if (_unitBrushPreview != null && IsInstanceValid(_unitBrushPreview))
        {
            _unitBrushPreview.Visible = false;
        }
    }

    public void ClearUnitBrushPreview()
    {
        if (_unitBrushPreview != null && IsInstanceValid(_unitBrushPreview))
        {
            _unitBrushPreview.GetParent()?.RemoveChild(_unitBrushPreview);
            _unitBrushPreview.QueueFree();
        }
        _unitBrushPreview = null;
        _unitBrushPreviewId = null;
        _unitBrushPreviewItem = false;
    }

    public uint ViewPlayer { get; set; }

    public bool PickUnitUnderMouse(out UnitPlacement entry) => PickUnitAt(GetLocalMousePosition(), out entry);

    public bool PickUnitAt(Vector2 local, out UnitPlacement entry)
    {
        entry = null;
        if (!PickTarget(local, out SelectTarget target) || target.Kind != SelectTargetKind.Unit)
        {
            return false;
        }
        entry = target.Unit;
        return true;
    }

    public bool PickTarget(Vector2 local, out SelectTarget target) => PickTargetInternal(local, out target, out _);

    private bool PickTargetInternal(Vector2 local, out SelectTarget target, out Vector3 hitPoint)
    {
        target = default;
        hitPoint = Vector3.Zero;
        if (_cam == null || _terrain == null || _vp == null)
        {
            return false;
        }

        Vector2 point = local * (_vp.Size / Size);
        Vector3 origin = _cam.ProjectRayOrigin(point);
        Vector3 direction = _cam.ProjectRayNormal(point);

        var hits = new List<(SelectTarget Target, Vector3 Point, float Distance)>();
        CollectTargetPoints(origin, direction, hits);
        if (hits.Count == 0)
        {
            return false;
        }

        if (TryPickTerrain(origin, direction, out Vector3 groundPoint))
        {
            hits.RemoveAll(hit => hit.Point.Y + 1f < groundPoint.Y);
            if (hits.Count == 0)
            {
                return false;
            }
        }

        hits.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        target = hits[0].Target;
        hitPoint = hits[0].Point;
        return true;
    }


    private void CollectTargetPoints(Vector3 origin, Vector3 direction, List<(SelectTarget Target, Vector3 Point, float Distance)> hits)
    {
        foreach (KeyValuePair<UnitPlacement, Node3D> pair in _unitNodes)
        {
            TryCollectNodePoints(pair.Value, SelectTarget.FromUnit(pair.Key), origin, direction, hits);
        }
        foreach (KeyValuePair<DoodadPlacement, Node3D> pair in _doodadNodes)
        {
            TryCollectNodePoints(pair.Value, SelectTarget.FromDoodad(pair.Key), origin, direction, hits);
        }
    }

    private static void TryCollectNodePoints(Node3D node, SelectTarget target, Vector3 origin, Vector3 direction,
        List<(SelectTarget Target, Vector3 Point, float Distance)> hits)
    {
        if (!IsInstanceValid(node) || !node.Visible || !node.IsVisibleInTree())
        {
            return;
        }
        foreach (Node child in node.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is MeshInstance3D mesh && TryRayMeshHitPoint(mesh, origin, direction, out Vector3 point, out float distance))
            {
                hits.Add((target, point, distance));
            }
        }
    }

    private static bool TryRayMeshHitPoint(MeshInstance3D mesh, Vector3 origin, Vector3 direction, out Vector3 worldHit, out float distance)
    {
        worldHit = Vector3.Zero;
        distance = 0f;
        if (!RayMeshHit(mesh, origin, direction, out distance))
        {
            return false;
        }
        worldHit = origin + direction * distance;
        return true;
    }


    public bool PickTargetUnderMouse(out SelectTarget target) => PickTarget(GetLocalMousePosition(), out target);

    public bool PickTargetNear(Vector3 world, float cells, SelectTargetKind kind, out SelectTarget target)
    {
        target = default;
        float limit = CellSize * cells;
        float best = float.PositiveInfinity;
        if (kind == SelectTargetKind.Unit)
        {
            foreach (KeyValuePair<UnitPlacement, Node3D> pair in _unitNodes)
            {
                if (!IsInstanceValid(pair.Value))
                {
                    continue;
                }
                float score = SquaredDistance(pair.Value.GlobalPosition, world);
                if (score <= limit * limit && score < best)
                {
                    best = score;
                    target = SelectTarget.FromUnit(pair.Key);
                }
            }
            return best < float.PositiveInfinity;
        }
        foreach (KeyValuePair<DoodadPlacement, Node3D> pair in _doodadNodes)
        {
            if (!IsInstanceValid(pair.Value))
            {
                continue;
            }
            float score = SquaredDistance(pair.Value.GlobalPosition, world);
            if (score <= limit * limit && score < best)
            {
                best = score;
                target = SelectTarget.FromDoodad(pair.Key);
            }
        }
        return best < float.PositiveInfinity;
    }

    private static float SquaredDistance(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    private void CollectTargets(Vector3 origin, Vector3 direction, List<(SelectTarget Target, Node3D Node, float Distance)> candidates)
    {
        foreach (KeyValuePair<UnitPlacement, Node3D> pair in _unitNodes)
        {
            if (TryCollectNode(pair.Value, SelectTarget.FromUnit(pair.Key), origin, direction, candidates))
            {
                continue;
            }
        }
        foreach (KeyValuePair<DoodadPlacement, Node3D> pair in _doodadNodes)
        {
            TryCollectNode(pair.Value, SelectTarget.FromDoodad(pair.Key), origin, direction, candidates);
        }
    }

    private static bool TryCollectNode(Node3D node, SelectTarget target, Vector3 origin, Vector3 direction,
        List<(SelectTarget Target, Node3D Node, float Distance)> candidates)
    {
        if (!IsInstanceValid(node) || !node.Visible || !node.IsVisibleInTree())
        {
            return false;
        }
        float best = float.PositiveInfinity;
        foreach (Node child in node.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is MeshInstance3D mesh && RayMeshHit(mesh, origin, direction, out float distance) && distance < best)
            {
                best = distance;
            }
        }
        if (best == float.PositiveInfinity)
        {
            return false;
        }
        candidates.Add((target, node, best));
        return true;
    }

    public void ShowUnitSelection(UnitPlacement entry)
    {
        if (entry == null)
        {
            HideUnitSelection();
            return;
        }
        ShowUnitSelections(new[] { entry });
    }

    public void ShowUnitSelections(IReadOnlyList<UnitPlacement> entries)
    {
        if (_terrain == null || _vp == null || entries == null || entries.Count == 0)
        {
            HideUnitSelection();
            return;
        }

        EnsureUnitSelectionCircles(entries.Count);
        int used = 0;
        foreach (UnitPlacement entry in entries)
        {
            if (entry == null || !_unitNodes.TryGetValue(entry, out Node3D node) || !IsInstanceValid(node))
            {
                continue;
            }
            float radius = UnitPlacementStyle.SelectionDiameter(entry.Id, entry.IsItem) * 0.5f;
            _unitSelectionCircles[used].Show(
                _terrain,
                node.Position,
                radius,
                SelectionCircleMesh.ColorFor(entry.Player != ViewPlayer));
            used++;
        }
        for (int index = used; index < _unitSelectionCircles.Count; index++)
        {
            _unitSelectionCircles[index].Hide();
        }
    }

    private void EnsureUnitSelectionCircles(int count)
    {
        while (_unitSelectionCircles.Count < count)
        {
            var circle = new UnitSelectionCircle { Name = "UnitSelectionCircle" };
            _vp.AddChild(circle);
            _unitSelectionCircles.Add(circle);
        }
    }

    public void HideUnitSelection()
    {
        foreach (UnitSelectionCircle circle in _unitSelectionCircles)
        {
            if (circle != null && IsInstanceValid(circle))
            {
                circle.Hide();
            }
        }
    }

    public bool UnitSelectionVisible
    {
        get
        {
            foreach (UnitSelectionCircle circle in _unitSelectionCircles)
            {
                if (circle != null && IsInstanceValid(circle) && circle.Visible)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public void SetBrushCursorEnabled(bool enabled)
    {
        _brushCursorEnabled = enabled;
        if (!enabled && _ring != null && IsInstanceValid(_ring))
        {
            _ring.Visible = false;
        }
    }

    private int BuildMapDoodads(Node3D root, W3eTerrain terrain, W3oDoodads doodads)
    {
        if (doodads == null)
        {
            return 0;
        }

        var holder = new Node3D { Name = "MapDoodads" };
        root.AddChild(holder);
        _doodadsRoot = holder;
        holder.Visible = _doodadsVisible;

        float offsetX = terrain.OffsetX;
        float offsetY = terrain.OffsetY;
        int placed = 0;
        int hidden = 0;
        int dead = 0;
        int missing = 0;
        int materialSlots = 0;
        int textureSlots = 0;

        foreach (DoodadPlacement entry in doodads.Entries)
        {
            if (entry.Hidden)
            {
                hidden++;
                continue;
            }
            if (entry.Dead)
            {
                dead++;
                continue;
            }

            Node3D instance = CreateDoodadNode(holder, entry, offsetX, offsetY, placed, out int slots);
            if (instance == null)
            {
                missing++;
                continue;
            }

            textureSlots += slots;
            materialSlots += ApplyUnitTextureFilter(instance);
            placed++;
        }

        GD.Print($"[DOODAD] 装饰物 {placed} 个（模型 {DoodadMeshLibrary.Count} 种），"
            + $"跳过 隐藏 {hidden} / 死亡 {dead} / 缺模型 {missing}，"
            + $"补齐材质 {materialSlots} 个 / 替换贴图 {textureSlots} 个");
        return placed;
    }

    private Node3D CreateDoodadNode(Node3D holder, DoodadPlacement entry, float offsetX, float offsetY, int serial, out int textureSlots)
    {
        textureSlots = 0;
        if (entry == null || holder == null)
        {
            return null;
        }
        if (_doodadNodes.TryGetValue(entry, out Node3D existing) && IsInstanceValid(existing))
        {
            return existing;
        }

        DoodadModel model = DoodadMeshLibrary.Get(entry.Id, entry.Variation);
        if (model?.Scene == null)
        {
            return null;
        }

        var instance = model.Scene.Instantiate<Node3D>();
        instance.Position = new Vector3(
            -(entry.X - offsetX),
            entry.Z,
            entry.Y - offsetY);
        instance.Rotation = new Vector3(0f, Mathf.Pi + entry.Angle, 0f);
        instance.Scale = DoodadScale(model.BaseScale, entry);
        instance.Name = $"{entry.Id}_{serial}";
        ModelLibrary.ApplyMissingMaterials(instance, model.ScenePath);
        textureSlots = DoodadMeshLibrary.ApplyReplaceableTexture(instance, model);
        holder.AddChild(instance);
        _doodadNodes[entry] = instance;
        _doodadVariations[entry] = (int)entry.Variation;
        return instance;
    }

    public IReadOnlyCollection<DoodadPlacement> DoodadEntries => _doodadNodes.Keys;

    public int UnitNodeCount => _unitNodes.Count;

    private void EnsureDoodadsRoot()
    {
        if (_doodadsRoot != null && IsInstanceValid(_doodadsRoot))
        {
            return;
        }
        if (_mapRoot == null || !IsInstanceValid(_mapRoot))
        {
            return;
        }
        _doodadsRoot = new Node3D { Name = "MapDoodads" };
        _doodadsRoot.Visible = _doodadsVisible;
        _mapRoot.AddChild(_doodadsRoot);
    }

    public void AddDoodad(DoodadPlacement entry)
    {
        if (entry == null || _terrain == null)
        {
            return;
        }
        EnsureDoodadsRoot();
        if (_doodadsRoot == null || !IsInstanceValid(_doodadsRoot))
        {
            return;
        }
        if (entry.Hidden || entry.Dead)
        {
            RemoveDoodad(entry);
            return;
        }
        CreateDoodadNode(_doodadsRoot, entry, _terrain.OffsetX, _terrain.OffsetY, _doodadNodes.Count, out int slots);
        if (slots > 0 && _doodadNodes.TryGetValue(entry, out Node3D node))
        {
            ApplyUnitTextureFilter(node);
        }
        SyncDoodadShadow(entry);
    }

    public void RemoveDoodad(DoodadPlacement entry)
    {
        if (entry == null)
        {
            return;
        }
        _world?.Shadows?.Remove(entry);
        if (_doodadSelectionNodes.Remove(entry, out UnitSelectionCircle ring) && IsInstanceValid(ring))
        {
            ring.Visible = false;
        }
        if (!_doodadNodes.TryGetValue(entry, out Node3D node))
        {
            return;
        }
        _doodadNodes.Remove(entry);
        _doodadVariations.Remove(entry);
        if (IsInstanceValid(node))
        {
            node.GetParent()?.RemoveChild(node);
            node.QueueFree();
        }
    }

    public void UpdateDoodad(DoodadPlacement entry)
    {
        if (entry == null || _terrain == null)
        {
            return;
        }
        if (entry.Hidden || entry.Dead)
        {
            RemoveDoodad(entry);
            return;
        }
        if (!_doodadNodes.TryGetValue(entry, out Node3D node) || !IsInstanceValid(node))
        {
            AddDoodad(entry);
            node = _doodadNodes.TryGetValue(entry, out Node3D created) ? created : null;
        }
        if (node == null)
        {
            return;
        }

        if (_doodadVariations.TryGetValue(entry, out int variation) && variation != (int)entry.Variation)
        {
            RemoveDoodad(entry);
            AddDoodad(entry);
            return;
        }

        node.Position = new Vector3(
            -(entry.X - _terrain.OffsetX),
            entry.Z,
            entry.Y - _terrain.OffsetY);
        node.Rotation = new Vector3(0f, Mathf.Pi + entry.Angle, 0f);
        DoodadModel model = DoodadMeshLibrary.Get(entry.Id, entry.Variation);
        node.Scale = model == null ? Vector3.One : DoodadScale(model.BaseScale, entry);
        SyncDoodadShadow(entry);
    }

    public bool PickDoodadUnderMouse(out DoodadPlacement entry)
    {
        return PickDoodad(GetLocalMousePosition(), out entry);
    }

    public void BeginMarquee(Vector2? local = null)
    {
        EnsureMarquee();
        _marqueeOrigin = local ?? GetLocalMousePosition();
        _marqueePending = true;
        _marqueeActive = false;
        _marquee.Clear();
    }

    public void CancelMarquee()
    {
        _marqueePending = false;
        _marqueeActive = false;
        _marquee?.Clear();
    }

    public void PickTargetsInRect(Rect2 localRect, List<SelectTarget> targets)
    {
        if (targets == null || _cam == null || _vp == null)
        {
            return;
        }
        Rect2 viewportRect = ToViewportRect(localRect);
        foreach (KeyValuePair<UnitPlacement, Node3D> pair in _unitNodes)
        {
            Node3D node = pair.Value;
            if (!IsInstanceValid(node) || !node.Visible || !node.IsVisibleInTree())
            {
                continue;
            }
            if (viewportRect.HasPoint(_cam.UnprojectPosition(node.GlobalPosition)))
            {
                targets.Add(SelectTarget.FromUnit(pair.Key));
            }
        }
        foreach (KeyValuePair<DoodadPlacement, Node3D> pair in _doodadNodes)
        {
            Node3D node = pair.Value;
            if (!IsInstanceValid(node) || !node.Visible || !node.IsVisibleInTree())
            {
                continue;
            }
            if (viewportRect.HasPoint(_cam.UnprojectPosition(node.GlobalPosition)))
            {
                targets.Add(SelectTarget.FromDoodad(pair.Key));
            }
        }
    }

    public List<UnitPlacement> PickUnitsInRect(Rect2 localRect)
    {
        var all = new List<SelectTarget>();
        PickTargetsInRect(localRect, all);
        var result = new List<UnitPlacement>();
        foreach (SelectTarget target in all)
        {
            if (target.Kind == SelectTargetKind.Unit)
            {
                result.Add(target.Unit);
            }
        }
        return result;
    }

    public List<DoodadPlacement> PickDoodadsInRect(Rect2 localRect)
    {
        var all = new List<SelectTarget>();
        PickTargetsInRect(localRect, all);
        var result = new List<DoodadPlacement>();
        foreach (SelectTarget target in all)
        {
            if (target.Kind == SelectTargetKind.Doodad)
            {
                result.Add(target.Doodad);
            }
        }
        return result;
    }

    private Rect2 ToViewportRect(Rect2 localRect)
    {
        Vector2 scale = Size.X > 4f && _vp.Size.X > 4f ? _vp.Size / Size : Vector2.One;
        return new Rect2(localRect.Position * scale, localRect.Size * scale);
    }

    private void EnsureMarquee()
    {
        if (_marquee != null && IsInstanceValid(_marquee))
        {
            return;
        }
        _marquee = new SelectionMarquee { Name = "SelectionMarquee" };
        AddChild(_marquee);
    }

    public bool UpdateMarquee(Vector2 local)
    {
        if (!_marqueePending)
        {
            return false;
        }
        if (!_marqueeActive && local.DistanceTo(_marqueeOrigin) > 4f)
        {
            _marqueeActive = true;
        }
        if (!_marqueeActive)
        {
            return false;
        }
        EnsureMarquee();
        _marquee.ShowRect(MarqueeRect(local));
        return true;
    }

    private Rect2 MarqueeRect(Vector2 current)
    {
        Vector2 min = new(Mathf.Min(_marqueeOrigin.X, current.X), Mathf.Min(_marqueeOrigin.Y, current.Y));
        return new Rect2(min, (current - _marqueeOrigin).Abs());
    }

    public bool PickDoodad(Vector2 local, out DoodadPlacement entry)
    {
        entry = null;
        if (!PickTarget(local, out SelectTarget target) || target.Kind != SelectTargetKind.Doodad)
        {
            return false;
        }
        entry = target.Doodad;
        return true;
    }

    private static bool NodeBounds(Node3D node, out Vector3 minimum, out Vector3 maximum)
    {
        minimum = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        maximum = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        bool any = false;
        foreach (Node child in node.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mesh || mesh.Mesh == null || !mesh.IsVisibleInTree())
            {
                continue;
            }
            Aabb box = mesh.GetAabb();
            Transform3D transform = mesh.GlobalTransform;
            Vector3 center = box.GetCenter();
            Vector3 half = box.Size * 0.5f;
            Basis basis = transform.Basis;
            Vector3 extent = new(
                Mathf.Abs(basis.X.X) * half.X + Mathf.Abs(basis.Y.X) * half.Y + Mathf.Abs(basis.Z.X) * half.Z,
                Mathf.Abs(basis.X.Y) * half.X + Mathf.Abs(basis.Y.Y) * half.Y + Mathf.Abs(basis.Z.Y) * half.Z,
                Mathf.Abs(basis.X.Z) * half.X + Mathf.Abs(basis.Y.Z) * half.Y + Mathf.Abs(basis.Z.Z) * half.Z);
            Vector3 worldCenter = transform * center;
            minimum = new Vector3(
                Mathf.Min(minimum.X, worldCenter.X - extent.X),
                Mathf.Min(minimum.Y, worldCenter.Y - extent.Y),
                Mathf.Min(minimum.Z, worldCenter.Z - extent.Z));
            maximum = new Vector3(
                Mathf.Max(maximum.X, worldCenter.X + extent.X),
                Mathf.Max(maximum.Y, worldCenter.Y + extent.Y),
                Mathf.Max(maximum.Z, worldCenter.Z + extent.Z));
            any = true;
        }
        return any;
    }

    private static bool RayMeshHit(MeshInstance3D mesh, Vector3 origin, Vector3 direction, out float distance)
    {
        distance = 0f;
        if (mesh.Mesh == null || !mesh.IsVisibleInTree())
        {
            return false;
        }
        Aabb box = mesh.GetAabb();
        Transform3D transform = mesh.GlobalTransform;
        Vector3 localOrigin = transform.AffineInverse() * origin;
        Vector3 localDirection = transform.Basis.Inverse() * direction;
        if (!RayAabb(localOrigin, localDirection, box.Position, box.End, out float _))
        {
            return false;
        }

        float best = float.PositiveInfinity;
        for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
        {
            if (!IsPickableSurface(mesh, surface))
            {
                continue;
            }
            Godot.Collections.Array arrays = mesh.Mesh.SurfaceGetArrays(surface);
            if (arrays == null || arrays.Count == 0)
            {
                continue;
            }
            Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            bool indexed = arrays.Count > (int)Mesh.ArrayType.Index;
            int[] indices = indexed ? arrays[(int)Mesh.ArrayType.Index].AsInt32Array() : System.Array.Empty<int>();
            int count = indexed ? indices.Length : vertices.Length;
            for (int index = 0; index + 2 < count; index += 3)
            {
                Vector3 a = vertices[indexed ? indices[index] : index];
                Vector3 b = vertices[indexed ? indices[index + 1] : index + 1];
                Vector3 c = vertices[indexed ? indices[index + 2] : index + 2];
                if (RayTriangle(localOrigin, localDirection, a, b, c, out float hit) && hit < best)
                {
                    best = hit;
                }
            }
        }
        if (best == float.PositiveInfinity)
        {
            return false;
        }
        Vector3 worldHit = transform * (localOrigin + localDirection * best);
        distance = origin.DistanceTo(worldHit);
        return true;
    }

    private static bool IsPickableSurface(MeshInstance3D mesh, int surface)
    {
        Material material = mesh.GetActiveMaterial(surface);
        if (material is not ShaderMaterial shader || shader.Shader == null)
        {
            return true;
        }
        return shader.Shader.ResourcePath.GetFile() == "war3_model_opaque.gdshader";
    }

    private static bool RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float distance)
    {
        distance = 0f;
        Vector3 edge1 = b - a;
        Vector3 edge2 = c - a;
        Vector3 pvec = direction.Cross(edge2);
        float determinant = edge1.Dot(pvec);
        if (Mathf.Abs(determinant) < 0.0000001f)
        {
            return false;
        }
        float inverse = 1f / determinant;
        Vector3 tvec = origin - a;
        float u = tvec.Dot(pvec) * inverse;
        if (u < 0f || u > 1f)
        {
            return false;
        }
        Vector3 qvec = tvec.Cross(edge1);
        float v = direction.Dot(qvec) * inverse;
        if (v < 0f || u + v > 1f)
        {
            return false;
        }
        distance = edge2.Dot(qvec) * inverse;
        return distance > 0f;
    }

    private static bool RayAabb(Vector3 origin, Vector3 direction, Vector3 minimum, Vector3 maximum, out float distance)
    {
        distance = 0f;
        float near = float.MinValue;
        float far = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis == 0 ? origin.X : axis == 1 ? origin.Y : origin.Z;
            float d = axis == 0 ? direction.X : axis == 1 ? direction.Y : direction.Z;
            float min = axis == 0 ? minimum.X : axis == 1 ? minimum.Y : minimum.Z;
            float max = axis == 0 ? maximum.X : axis == 1 ? maximum.Y : maximum.Z;
            if (Mathf.Abs(d) < 0.000001f)
            {
                if (o < min || o > max)
                {
                    return false;
                }
                continue;
            }
            float t1 = (min - o) / d;
            float t2 = (max - o) / d;
            if (t1 > t2)
            {
                (t1, t2) = (t2, t1);
            }
            near = Mathf.Max(near, t1);
            far = Mathf.Min(far, t2);
            if (near > far)
            {
                return false;
            }
        }
        distance = Mathf.Max(near, 0f);
        return far >= 0f;
    }

    private static Vector3 DoodadScale(float baseScale, DoodadPlacement entry)
    {
        float sx = entry.ScaleX > 0f ? entry.ScaleX : 1f;
        float sy = entry.ScaleY > 0f ? entry.ScaleY : 1f;
        float sz = entry.ScaleZ > 0f ? entry.ScaleZ : 1f;
        return new Vector3(baseScale - 1f + sx, baseScale - 1f + sy, baseScale - 1f + sz);
    }

    public void ShowDoodadSelection(IReadOnlyCollection<DoodadPlacement> entries)
    {
        foreach (UnitSelectionCircle ring in _doodadSelectionNodes.Values)
        {
            if (IsInstanceValid(ring))
            {
                ring.Visible = false;
            }
        }
        if (entries == null || _terrain == null || _vp == null)
        {
            return;
        }

        foreach (DoodadPlacement entry in entries)
        {
            if (!_doodadNodes.TryGetValue(entry, out Node3D node) || !IsInstanceValid(node))
            {
                continue;
            }
            if (!_doodadSelectionNodes.TryGetValue(entry, out UnitSelectionCircle ring) || !IsInstanceValid(ring))
            {
                ring = new UnitSelectionCircle { Name = "DoodadSelectionCircle" };
                _vp.AddChild(ring);
                _doodadSelectionNodes[entry] = ring;
            }
            ring.Show(
                _terrain,
                node.Position,
                DoodadSelectionRadius(entry),
                SelectionCircleMesh.ColorFor(false));
        }
    }

    private static float DoodadSelectionRadius(DoodadPlacement entry)
    {
        DoodadPathingMask mask = DoodadPathingMasks.For(DoodadMeshLibrary.Describe(entry.Id));
        if (mask == null)
        {
            return CellSize * 0.5f;
        }
        int span = Math.Max(mask.Width, mask.Height);
        return Mathf.Clamp(span * PathingFootprint.CellSize * 0.5f, CellSize * 0.25f, CellSize * 3f);
    }

    public void HideDoodadSelection()
    {
        foreach (UnitSelectionCircle ring in _doodadSelectionNodes.Values)
        {
            if (IsInstanceValid(ring))
            {
                ring.Visible = false;
            }
        }
    }

    public void SetDoodadBrushPreview(DoodadDefinition definition, DoodadPathingMask mask, float angle)
    {
        _doodadPreviewDefinition = definition;
        _doodadPreviewMask = mask;
        _doodadPreviewAngle = angle;
        _doodadPreviewKey = null;
        if (definition == null)
        {
            HideDoodadBrushPreview();
        }
    }

    public void HideDoodadBrushPreview()
    {
        if (_doodadPreviewNode != null && IsInstanceValid(_doodadPreviewNode))
        {
            _doodadPreviewNode.Visible = false;
        }
        if (_doodadBrushModelNode != null && IsInstanceValid(_doodadBrushModelNode))
        {
            _doodadBrushModelNode.Visible = false;
        }
        _doodadPreviewDefinition = null;
        _doodadPreviewMask = null;
        _doodadPreviewKey = null;
    }

    public void SetDoodadBrushModel(string id, uint variation, float angle, float scale)
    {
        _doodadBrushModelId = id ?? "";
        _doodadBrushModelVariation = variation;
        _doodadBrushModelAngle = angle;
        _doodadBrushModelScale = Mathf.Max(0.01f, scale);
        if (string.IsNullOrEmpty(_doodadBrushModelId) || _terrain == null)
        {
            ClearDoodadBrushModel();
            return;
        }
        if (_doodadBrushModelNode == null || !IsInstanceValid(_doodadBrushModelNode)
            || !string.Equals(_doodadBrushModelBuiltId, _doodadBrushModelId, StringComparison.OrdinalIgnoreCase)
            || _doodadBrushModelBuiltVariation != _doodadBrushModelVariation)
        {
            BuildDoodadBrushModelNode();
        }
        ApplyDoodadBrushModelTransform();
    }

    private void BuildDoodadBrushModelNode()
    {
        FreeDoodadBrushModelNode();
        DoodadModel model = DoodadMeshLibrary.Get(_doodadBrushModelId, _doodadBrushModelVariation);
        if (model?.Scene == null || _vp == null)
        {
            return;
        }
        var instance = model.Scene.Instantiate<Node3D>();
        instance.Name = "DoodadBrushModel";
        ModelLibrary.ApplyMissingMaterials(instance, model.ScenePath);
        DoodadMeshLibrary.ApplyReplaceableTexture(instance, model);
        instance.Visible = false;
        _vp.AddChild(instance);
        _doodadBrushModelNode = instance;
        _doodadBrushModelBuiltId = _doodadBrushModelId;
        _doodadBrushModelBuiltVariation = _doodadBrushModelVariation;
        ApplyDoodadBrushModelTransform();
    }

    private void ApplyDoodadBrushModelTransform()
    {
        DoodadModel model = DoodadMeshLibrary.Get(_doodadBrushModelId, _doodadBrushModelVariation);
        if (model == null || _doodadBrushModelNode == null || !IsInstanceValid(_doodadBrushModelNode))
        {
            return;
        }
        _doodadBrushModelNode.Rotation = new Vector3(0f, Mathf.Pi + _doodadBrushModelAngle, 0f);
        _doodadBrushModelNode.Scale = Vector3.One * (model.BaseScale - 1f + _doodadBrushModelScale);
    }

    private void ClearDoodadBrushModel()
    {
        FreeDoodadBrushModelNode();
        _doodadBrushModelId = "";
        _doodadBrushModelBuiltId = "";
    }

    private void FreeDoodadBrushModelNode()
    {
        if (_doodadBrushModelNode != null && IsInstanceValid(_doodadBrushModelNode))
        {
            _doodadBrushModelNode.GetParent()?.RemoveChild(_doodadBrushModelNode);
            _doodadBrushModelNode.QueueFree();
        }
        _doodadBrushModelNode = null;
    }

    public void SetPathingBrushPreview(bool on, int size, PathingBrushShape shape, byte mask)
    {
        _pathingPreviewOn = on;
        _pathingPreviewSize = Mathf.Clamp(size, 1, 64);
        _pathingPreviewShape = shape;
        _pathingPreviewMask = mask;
        _pathingPreviewKey = null;
        if (!on)
        {
            HidePathingBrushPreview();
        }
    }

    public void HidePathingBrushPreview()
    {
        _pathingPreviewOn = false;
        _pathingPreviewKey = null;
        if (_pathingPreviewNode != null && IsInstanceValid(_pathingPreviewNode))
        {
            _pathingPreviewNode.Visible = false;
        }
    }

    private void UpdatePathingBrushPreview(Vector3 hit)
    {
        if (!_pathingPreviewOn || _terrain == null)
        {
            HidePathingBrushPreview();
            return;
        }

        float cellSize = CellSize * 0.25f;
        float cellX = -hit.X / cellSize;
        float cellY = hit.Z / cellSize;
        int centerX = (int)MathF.Floor(cellX + 0.5f);
        int centerY = (int)MathF.Floor(cellY + 0.5f);
        int size = Mathf.Clamp(_pathingPreviewSize, 1, 64);
        int half = size / 2;
        byte mask = _pathingPreviewMask;
        (int, int, int, PathingBrushShape, byte) key = (centerX, centerY, size, _pathingPreviewShape, mask);
        if (_pathingPreviewNode != null && _pathingPreviewKey.HasValue && _pathingPreviewKey.Value == key)
        {
            _pathingPreviewNode.Visible = true;
            return;
        }
        _pathingPreviewKey = key;

        Color color = PathingPreviewColor(mask);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int localY = 0; localY < size; localY++)
        {
            int dy = localY - half;
            for (int localX = 0; localX < size; localX++)
            {
                int dx = localX - half;
                bool inside = _pathingPreviewShape switch
                {
                    PathingBrushShape.Square => true,
                    PathingBrushShape.Diamond => Math.Abs(dx) + Math.Abs(dy) <= half,
                    _ => dx * dx + dy * dy <= half * half,
                };
                if (!inside)
                {
                    continue;
                }
                AddPreviewQuad(st, centerX + dx, centerY + dy, cellSize);
            }
        }

        Mesh mesh = st.Commit();
        if (_pathingPreviewNode == null || !IsInstanceValid(_pathingPreviewNode))
        {
            _pathingPreviewNode = new Node3D { Name = "PathingBrushPreview" };
            _pathingPreviewMesh = new MeshInstance3D
            {
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = color,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            };
            _pathingPreviewNode.AddChild(_pathingPreviewMesh);
            _vp.AddChild(_pathingPreviewNode);
        }
        else if (_pathingPreviewMesh.MaterialOverride is StandardMaterial3D material)
        {
            material.AlbedoColor = color;
        }
        _pathingPreviewMesh.Mesh = mesh;
        _pathingPreviewNode.Visible = true;
    }

    private static Color PathingPreviewColor(byte mask)
    {
        float red = 0f;
        float green = 0f;
        float blue = 0f;
        if ((mask & W3mPathing.Unwalkable) != 0)
        {
            red = 1f;
            green = 0.15f;
            blue = 0.1f;
        }
        if ((mask & W3mPathing.Unflyable) != 0)
        {
            red = Mathf.Min(1f, red + 0.6f);
            green = Mathf.Min(1f, green + 0.8f);
            blue = Mathf.Min(1f, blue + 0.1f);
        }
        if ((mask & W3mPathing.Unbuildable) != 0)
        {
            red = Mathf.Min(1f, red + 0.2f);
            green = Mathf.Min(1f, green + 0.45f);
            blue = Mathf.Min(1f, blue + 1f);
        }
        if (mask == 0)
        {
            return new Color(1f, 1f, 1f, 0.25f);
        }
        return new Color(red, green, blue, 0.35f);
    }

    private void UpdateDoodadBrushPreview(Vector3 hit)
    {
        if (_doodadPreviewDefinition == null || _terrain == null)
        {
            HideDoodadBrushPreview();
            return;
        }

        Vector2 map = new Vector2(
            -hit.X / CellSize,
            hit.Z / CellSize);
        Vector2 snapped = DoodadFootprintRules.AcceptablePosition(map, _doodadPreviewMask, _doodadPreviewAngle);
        float angle = DoodadFootprintRules.AcceptableAngle(_doodadPreviewDefinition, _doodadPreviewMask, _doodadPreviewAngle);
        snapped = DoodadFootprintRules.AcceptablePosition(snapped, _doodadPreviewMask, angle);
        int rotation = DoodadFootprintRules.QuantizeDegrees(DoodadFootprintRules.Degrees(angle));

        if (_doodadBrushModelNode != null && IsInstanceValid(_doodadBrushModelNode))
        {
            float worldX = -snapped.X * CellSize;
            float worldZ = snapped.Y * CellSize;
            _doodadBrushModelNode.Position = new Vector3(worldX,
                MapWorldBuilder.HeightAt(_terrain, worldX, worldZ), worldZ);
            _doodadBrushModelNode.Rotation = new Vector3(0f, Mathf.Pi + angle, 0f);
            _doodadBrushModelNode.Visible = true;
        }

        (int, int, int) key = (
            (int)Mathf.Round(snapped.X * 4f),
            (int)Mathf.Round(snapped.Y * 4f),
            rotation);
        if (_doodadPreviewNode != null && _doodadPreviewKey.HasValue && _doodadPreviewKey.Value == key)
        {
            _doodadPreviewNode.Visible = true;
            return;
        }
        _doodadPreviewKey = key;

        var view = new DoodadFootprintView(_doodadPreviewMask, rotation);
        int cells = _doodadPreviewMask == null ? 1 : CountBlockedCells(view);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int halfWidth = view.Width;
        int halfHeight = view.Height;
        for (int y = 0; y < view.Height; y++)
        {
            for (int x = 0; x < view.Width; x++)
            {
                bool blocked = _doodadPreviewMask == null
                    || (view[x, y] & DoodadPathingBits.Unbuildable) != 0
                    || (view[x, y] & DoodadPathingBits.Unwalkable) != 0;
                if (!blocked)
                {
                    continue;
                }

                int pathX = (int)MathF.Round(snapped.X * 4f) + x - halfWidth / 2;
                int pathY = (int)MathF.Round(snapped.Y * 4f) + y - halfHeight / 2;
                AddPreviewQuad(st, pathX, pathY, CellSize * 0.25f);
            }
        }

        Mesh mesh = st.Commit();
        if (_doodadPreviewNode == null || !IsInstanceValid(_doodadPreviewNode))
        {
            _doodadPreviewNode = new Node3D { Name = "DoodadBrushPreview" };
            _doodadPreviewMesh = new MeshInstance3D
            {
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = new Color(0.1f, 1f, 0.35f, 0.45f),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            };
            _doodadPreviewNode.AddChild(_doodadPreviewMesh);
            _vp.AddChild(_doodadPreviewNode);
        }
        _doodadPreviewMesh.Mesh = mesh;
        _doodadPreviewNode.Visible = cells > 0;
    }

    public void SetRegions(W3rRegions regions, W3rRegion selected)
    {
        _regionData = regions;
        _regionSelection = selected;
        RebuildRegionOverlay();
    }

    public void SetRegionPreview(W3rRegion region)
    {
        if (_terrain == null || _vp == null)
        {
            return;
        }
        if (_regionPreviewMesh == null || !IsInstanceValid(_regionPreviewMesh))
        {
            _regionPreviewRoot = new Node3D { Name = "RegionPreview" };
            _regionPreviewMesh = new MeshInstance3D { MaterialOverride = RegionMaterial() };
            _regionPreviewRoot.AddChild(_regionPreviewMesh);
            _vp.AddChild(_regionPreviewRoot);
        }
        _regionPreviewMesh.Mesh = region == null ? null : BuildRegionMesh(null, region, false);
        _regionPreviewMesh.Visible = region != null;
    }

    private void RebuildRegionOverlay()
    {
        if (_terrain == null || _vp == null)
        {
            return;
        }
        if (_regionMesh == null || !IsInstanceValid(_regionMesh))
        {
            _regionRoot = new Node3D { Name = "Regions" };
            _regionMesh = new MeshInstance3D { MaterialOverride = RegionMaterial() };
            _regionRoot.AddChild(_regionMesh);
            _vp.AddChild(_regionRoot);
        }
        _regionMesh.Mesh = BuildRegionMesh(_regionData, null, true);
    }

    private static StandardMaterial3D RegionMaterial()
    {
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private Mesh BuildRegionMesh(W3rRegions regions, W3rRegion single, bool useSelection)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int quads = 0;
        if (single != null)
        {
            quads += AppendRegionQuads(st, single, false, true);
        }
        else if (regions != null)
        {
            foreach (W3rRegion region in regions.Regions)
            {
                bool selected = useSelection && region == _regionSelection;
                quads += AppendRegionQuads(st, region, selected, false);
            }
        }
        return quads == 0 ? null : st.Commit();
    }

    private int AppendRegionQuads(SurfaceTool st, W3rRegion region, bool selected, bool preview)
    {
        if (region == null)
        {
            return 0;
        }
        float left = Mathf.Min(region.Left, region.Right);
        float right = Mathf.Max(region.Left, region.Right);
        float bottom = Mathf.Min(region.Bottom, region.Top);
        float top = Mathf.Max(region.Bottom, region.Top);
        if (right - left < 0.01f || top - bottom < 0.01f)
        {
            return 0;
        }

        Color baseColor = RegionColor(region);
        float fillAlpha = preview ? 0.35f : selected ? 0.4f : 0.22f;
        float borderAlpha = preview ? 0.8f : selected ? 0.95f : 0.6f;
        var fill = new Color(baseColor.R, baseColor.G, baseColor.B, fillAlpha);
        var border = new Color(baseColor.R * 0.85f, baseColor.G * 0.85f, baseColor.B * 0.85f, borderAlpha);

        int quads = 0;
        quads += AddRegionFill(st, left, bottom, right, top, fill);
        float width = Mathf.Min(12.8f, (right - left) * 0.5f);
        float height = Mathf.Min(12.8f, (top - bottom) * 0.5f);
        quads += AddRegionFill(st, left, bottom, right, bottom + height, border);
        quads += AddRegionFill(st, left, top - height, right, top, border);
        quads += AddRegionFill(st, left, bottom + height, left + width, top - height, border);
        quads += AddRegionFill(st, right - width, bottom + height, right, top - height, border);
        return quads;
    }

    private int AddRegionFill(SurfaceTool st, float left, float bottom, float right, float top, Color color)
    {
        int cols = Mathf.Clamp(Mathf.CeilToInt((right - left) / 32f), 1, 512);
        int rows = Mathf.Clamp(Mathf.CeilToInt((top - bottom) / 32f), 1, 512);
        int quads = 0;
        for (int row = 0; row < rows; row++)
        {
            float y0 = Mathf.Lerp(bottom, top, row / (float)rows);
            float y1 = Mathf.Lerp(bottom, top, (row + 1) / (float)rows);
            for (int col = 0; col < cols; col++)
            {
                float x0 = Mathf.Lerp(left, right, col / (float)cols);
                float x1 = Mathf.Lerp(left, right, (col + 1) / (float)cols);
                AddRegionQuad(st, x0, y0, x1, y1, color);
                quads++;
            }
        }
        return quads;
    }

    private void AddRegionQuad(SurfaceTool st, float x0, float y0, float x1, float y1, Color color)
    {
        float wx0 = -(x0 - _terrain.OffsetX);
        float wx1 = -(x1 - _terrain.OffsetX);
        float wz0 = y0 - _terrain.OffsetY;
        float wz1 = y1 - _terrain.OffsetY;
        const float lift = 2f;
        Vector3 p00 = new(wx0, MapWorldBuilder.SurfaceHeightAt(_terrain, wx0, wz0) + lift, wz0);
        Vector3 p10 = new(wx1, MapWorldBuilder.SurfaceHeightAt(_terrain, wx1, wz0) + lift, wz0);
        Vector3 p01 = new(wx0, MapWorldBuilder.SurfaceHeightAt(_terrain, wx0, wz1) + lift, wz1);
        Vector3 p11 = new(wx1, MapWorldBuilder.SurfaceHeightAt(_terrain, wx1, wz1) + lift, wz1);
        st.SetColor(color);
        st.AddVertex(p00);
        st.AddVertex(p11);
        st.AddVertex(p10);
        st.SetColor(color);
        st.AddVertex(p00);
        st.AddVertex(p01);
        st.AddVertex(p11);
    }

    private static Color RegionColor(W3rRegion region)
    {
        byte[] bgra = region?.ColorBgra;
        if (bgra == null || bgra.Length < 4)
        {
            return new Color(1f, 0.2f, 0.2f, 1f);
        }
        return new Color(bgra[2] / 255f, bgra[1] / 255f, bgra[0] / 255f, 1f);
    }

    public void SetGridVisible(bool visible)
    {
        _gridVisible = visible;
        RefreshGridOverlay();
    }

    public bool GridVisible => _gridVisible;

    public void RefreshGridOverlay()
    {
        if (_gridMesh != null && IsInstanceValid(_gridMesh))
        {
            _gridMesh.Mesh = null;
            _gridMesh.Visible = false;
        }
        if (!_gridVisible || _terrain == null || _vp == null)
        {
            return;
        }
        if (_gridMesh == null || !IsInstanceValid(_gridMesh))
        {
            _gridRoot = new Node3D { Name = "TerrainGrid" };
            _gridMesh = new MeshInstance3D
            {
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    VertexColorUseAsAlbedo = true,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            };
            _gridRoot.AddChild(_gridMesh);
            _vp.AddChild(_gridRoot);
        }
        _gridMesh.Mesh = BuildGridMesh();
        _gridMesh.Visible = true;
    }

    private Mesh BuildGridMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Lines);
        int tilesX = Math.Max(1, _terrain.Width - 1);
        int tilesY = Math.Max(1, _terrain.Height - 1);
        float spanX = tilesX * CellSize;
        float spanZ = tilesY * CellSize;
        var minor = new Color(1f, 1f, 1f, 0.14f);
        var major = new Color(1f, 1f, 1f, 0.34f);
        for (int row = 0; row <= tilesY; row++)
        {
            float z = row * CellSize;
            AddGridLine(st, 0f, z, -spanX, z, row % 4 == 0 ? major : minor);
        }
        for (int column = 0; column <= tilesX; column++)
        {
            float x = -column * CellSize;
            AddGridLine(st, x, 0f, x, spanZ, column % 4 == 0 ? major : minor);
        }
        GD.Print($"[GRID] 地形栅格 {tilesX}x{tilesY}");
        return st.Commit();
    }

    private void AddGridLine(SurfaceTool st, float worldX0, float worldZ0, float worldX1, float worldZ1, Color color)
    {
        const float lift = 3f;
        float length = Mathf.Max(Mathf.Abs(worldX1 - worldX0), Mathf.Abs(worldZ1 - worldZ0));
        int segments = Mathf.Max(1, Mathf.CeilToInt(length / 64f));
        Vector3 previous = new(worldX0,
            MapWorldBuilder.SurfaceHeightAt(_terrain, worldX0, worldZ0) + lift, worldZ0);
        for (int index = 1; index <= segments; index++)
        {
            float t = index / (float)segments;
            float x = Mathf.Lerp(worldX0, worldX1, t);
            float z = Mathf.Lerp(worldZ0, worldZ1, t);
            Vector3 current = new(x, MapWorldBuilder.SurfaceHeightAt(_terrain, x, z) + lift, z);
            st.SetColor(color);
            st.AddVertex(previous);
            st.SetColor(color);
            st.AddVertex(current);
            previous = current;
        }
    }

    private static int CountBlockedCells(DoodadFootprintView view)
    {
        int count = 0;
        for (int y = 0; y < view.Height; y++)
        {
            for (int x = 0; x < view.Width; x++)
            {
                if ((view[x, y] & DoodadPathingBits.Unbuildable) != 0
                    || (view[x, y] & DoodadPathingBits.Unwalkable) != 0)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private void AddPreviewQuad(SurfaceTool st, int pathX, int pathY, float cellSize)
    {
        float mapX0 = pathX * cellSize;
        float mapX1 = (pathX + 1) * cellSize;
        float mapY0 = pathY * cellSize;
        float mapY1 = (pathY + 1) * cellSize;
        float worldX0 = -mapX0;
        float worldX1 = -mapX1;
        float worldZ0 = mapY0;
        float worldZ1 = mapY1;
        const float lift = 2f;
        Vector3 p00 = new(worldX0, MapWorldBuilder.SurfaceHeightAt(_terrain, worldX0, worldZ0) + lift, worldZ0);
        Vector3 p10 = new(worldX1, MapWorldBuilder.SurfaceHeightAt(_terrain, worldX1, worldZ0) + lift, worldZ0);
        Vector3 p01 = new(worldX0, MapWorldBuilder.SurfaceHeightAt(_terrain, worldX0, worldZ1) + lift, worldZ1);
        Vector3 p11 = new(worldX1, MapWorldBuilder.SurfaceHeightAt(_terrain, worldX1, worldZ1) + lift, worldZ1);
        st.AddVertex(p00);
        st.AddVertex(p10);
        st.AddVertex(p11);
        st.AddVertex(p00);
        st.AddVertex(p11);
        st.AddVertex(p01);
    }

    private void EnsurePathingOverlay()
    {
        if (_pathingRoot != null && IsInstanceValid(_pathingRoot))
        {
            return;
        }
        if (_pathing == null || _terrain == null || _mapRoot == null)
        {
            return;
        }

        _pathingRoot = BuildPathingOverlay(_mapRoot, _terrain, _pathing, _pathingLayers);
        _pathingRoot.Visible = _pathingLayers != PathingLayer.None;
    }

    private static Image BuildPathingImage(W3mPathing pathing, byte[] objectBits, PathingLayer layers,
        out int ground, out int building, out int flying)
    {
        var groundColor = new Color(1f, 0.1f, 0.06f, 0.5f);
        var buildingColor = new Color(0.2f, 0.45f, 1f, 0.45f);
        var flyingColor = new Color(1f, 0.85f, 0.1f, 0.4f);

        var image = Image.CreateEmpty(pathing.Width, pathing.Height, false, Image.Format.Rgba8);
        ground = 0;
        building = 0;
        flying = 0;
        for (int y = 0; y < pathing.Height; y++)
        {
            for (int x = 0; x < pathing.Width; x++)
            {
                byte cell = pathing.At(x, y);
                int overlayIndex = y * pathing.Width + x;
                if (objectBits != null && overlayIndex < objectBits.Length)
                {
                    cell |= objectBits[overlayIndex];
                }
                bool blockedGround = (cell & W3mPathing.Unwalkable) != 0;
                bool blockedBuilding = (cell & W3mPathing.Unbuildable) != 0;
                bool blockedFlying = (cell & W3mPathing.Unflyable) != 0;
                if (blockedGround)
                {
                    ground++;
                }
                if (blockedBuilding)
                {
                    building++;
                }
                if (blockedFlying)
                {
                    flying++;
                }

                Color color = Colors.Transparent;
                if (blockedFlying && (layers & PathingLayer.Flying) != 0)
                {
                    color = flyingColor;
                }
                if (blockedBuilding && (layers & PathingLayer.Building) != 0)
                {
                    color = buildingColor;
                }
                if (blockedGround && (layers & PathingLayer.Ground) != 0)
                {
                    color = groundColor;
                }
                image.SetPixel(x, pathing.Height - 1 - y, color);
            }
        }
        return image;
    }

    private Node3D BuildPathingOverlay(Node3D root, W3eTerrain terrain, W3mPathing pathing, PathingLayer layers)
    {
        var holder = new Node3D { Name = "MapPathing" };
        root.AddChild(holder);
        _pathingRoot = holder;

        Image image = BuildPathingImage(pathing, _objectPathing, layers, out int ground, out int building, out int flying);
        _pathingMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shaders/pathing_overlay.gdshader"),
        };
        _pathingMaterial.SetShaderParameter("pathing_texture", ImageTexture.CreateFromImage(image));

        _pathingChunks.Clear();
        int columns = Mathf.CeilToInt((terrain.Width - 1) / (float)MapWorldBuilder.ChunkTiles);
        int rows = Mathf.CeilToInt((terrain.Height - 1) / (float)MapWorldBuilder.ChunkTiles);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                BuildPathingChunk(column, row);
            }
        }

        GD.Print($"[PATH] 寻路图 {pathing.Width}x{pathing.Height} 单元，图层 {layers}："
            + $"不可走 {ground}，不可建造 {building}，不可飞 {flying}，分块 {_pathingChunks.Count}");
        return holder;
    }

    private void BuildPathingChunk(int chunkColumn, int chunkRow)
    {
        W3eTerrain terrain = _terrain;
        if (terrain == null || _pathingRoot == null || _pathingMaterial == null)
        {
            return;
        }

        int startX = chunkColumn * MapWorldBuilder.ChunkTiles;
        int startY = chunkRow * MapWorldBuilder.ChunkTiles;
        int endX = Math.Min(startX + MapWorldBuilder.ChunkTiles, terrain.Width - 1);
        int endY = Math.Min(startY + MapWorldBuilder.ChunkTiles, terrain.Height - 1);
        const float lift = 6f;
        float spanX = Mathf.Max(1, terrain.Width - 1);
        float spanY = Mathf.Max(1, terrain.Height - 1);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int tiles = 0;
        for (int y = startY; y < endY; y++)
        {
            for (int x = startX; x < endX; x++)
            {
                float x0 = x * CellSize;
                float x1 = (x + 1) * CellSize;
                float z0 = y * CellSize;
                float z1 = (y + 1) * CellSize;

                var p00 = new Vector3(-x0, MapWorldBuilder.SurfaceHeightAt(terrain, -x0, z0) + lift, z0);
                var p10 = new Vector3(-x1, MapWorldBuilder.SurfaceHeightAt(terrain, -x1, z0) + lift, z0);
                var p01 = new Vector3(-x0, MapWorldBuilder.SurfaceHeightAt(terrain, -x0, z1) + lift, z1);
                var p11 = new Vector3(-x1, MapWorldBuilder.SurfaceHeightAt(terrain, -x1, z1) + lift, z1);

                var uv00 = new Vector2(x / spanX, 1f - y / spanY);
                var uv10 = new Vector2((x + 1) / spanX, 1f - y / spanY);
                var uv01 = new Vector2(x / spanX, 1f - (y + 1) / spanY);
                var uv11 = new Vector2((x + 1) / spanX, 1f - (y + 1) / spanY);

                AddOverlayVertex(st, p11, uv11);
                AddOverlayVertex(st, p10, uv10);
                AddOverlayVertex(st, p01, uv01);
                AddOverlayVertex(st, p01, uv01);
                AddOverlayVertex(st, p10, uv10);
                AddOverlayVertex(st, p00, uv00);
                tiles++;
            }
        }

        if (_pathingChunks.TryGetValue((chunkColumn, chunkRow), out MeshInstance3D existing))
        {
            if (tiles == 0)
            {
                _pathingRoot.RemoveChild(existing);
                existing.QueueFree();
                _pathingChunks.Remove((chunkColumn, chunkRow));
                return;
            }
            existing.Mesh = st.Commit();
            return;
        }
        if (tiles == 0)
        {
            return;
        }

        var instance = new MeshInstance3D
        {
            Mesh = st.Commit(),
            MaterialOverride = _pathingMaterial,
            Name = $"Pathing_{chunkColumn}_{chunkRow}",
        };
        _pathingRoot.AddChild(instance);
        _pathingChunks[(chunkColumn, chunkRow)] = instance;
    }

    public void RebuildPathingChunks(Rect2I region)
    {
        if (_terrain == null || _pathingRoot == null)
        {
            return;
        }
        int firstColumn = Math.Max(0, region.Position.X / MapWorldBuilder.ChunkTiles);
        int lastColumn = Math.Min(
            Mathf.CeilToInt((_terrain.Width - 1) / (float)MapWorldBuilder.ChunkTiles) - 1,
            (region.Position.X + region.Size.X) / MapWorldBuilder.ChunkTiles);
        int firstRow = Math.Max(0, region.Position.Y / MapWorldBuilder.ChunkTiles);
        int lastRow = Math.Min(
            Mathf.CeilToInt((_terrain.Height - 1) / (float)MapWorldBuilder.ChunkTiles) - 1,
            (region.Position.Y + region.Size.Y) / MapWorldBuilder.ChunkTiles);
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                BuildPathingChunk(column, row);
            }
        }
    }

    private static void AddOverlayVertex(SurfaceTool st, Vector3 position, Vector2 uv)
    {
        st.SetUV(uv);
        st.AddVertex(position);
    }

    public Node3D BuildMapTree(W3eTerrain terrain, W3oUnits units = null, bool withWater = true,
        W3oDoodads doodads = null, W3mPathing pathing = null, PathingLayer pathingLayer = PathingLayer.Ground)
    {
        _terrain = terrain;
        _mapSize = new Vector2(terrain.Width - 1, terrain.Height - 1);
        FogSettings.SetCurrent(FogSettings.None);

        var builder = new MapWorldBuilder();
        Node3D root = builder.Build(terrain, Colors.White, FogSettings.None);
        MergeChunks(root, "MapTerrain_", "MapTerrain");
        MergeChunks(root, "MapCliffs_", "MapCliffs");
        MergeChunks(root, "MapWater_", "MapWater");
        BuildMapUnits(root, terrain, units);
        BuildMapDoodads(root, terrain, doodads);
        if (!withWater)
        {
            foreach (Node child in root.GetChildren())
            {
                if (child.Name.ToString().StartsWith("MapWater", StringComparison.Ordinal))
                {
                    child.ProcessMode = ProcessModeEnum.Disabled;
                    if (child is Node3D node3D)
                    {
                        node3D.Visible = false;
                    }
                }
            }
        }
        if (pathing != null)
        {
            BuildPathingOverlay(root, terrain, pathing, pathingLayer);
        }
        return root;
    }

    private static void MergeChunks(Node3D root, string prefix, string finalName)
    {
        var chunks = new List<MeshInstance3D>();
        foreach (Node child in root.GetChildren())
        {
            if (child is MeshInstance3D mesh && child.Name.ToString().StartsWith(prefix, StringComparison.Ordinal))
            {
                chunks.Add(mesh);
            }
        }
        if (chunks.Count == 0)
        {
            return;
        }
        if (chunks.Count == 1)
        {
            chunks[0].Name = finalName;
            return;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (MeshInstance3D chunk in chunks)
        {
            if (chunk.Mesh != null)
            {
                st.AppendFrom(chunk.Mesh, 0, Transform3D.Identity);
            }
        }
        var merged = new MeshInstance3D
        {
            Name = finalName,
            Mesh = st.Commit(),
            MaterialOverride = chunks[0].MaterialOverride,
        };
        foreach (MeshInstance3D chunk in chunks)
        {
            root.RemoveChild(chunk);
            chunk.QueueFree();
        }
        root.AddChild(merged);
    }

    public void LoadScene(string scenePath)
    {
        ClearMap();
        var packed = GD.Load<PackedScene>(scenePath);
        if (packed == null)
        {
            GD.PushError($"[SCENE] 加载失败: {scenePath}");
            return;
        }
        var instance = packed.Instantiate<Node3D>();
        _vp.AddChild(instance);
        _mapRoot = instance;
        float width = instance.HasMeta("map_width") ? instance.GetMeta("map_width").AsSingle() : _mapSize.X;
        float height = instance.HasMeta("map_height") ? instance.GetMeta("map_height").AsSingle() : _mapSize.Y;

        float scale = instance.Scale.X <= 0f ? 1f : instance.Scale.X;
        _mapSize = new Vector2(width * scale, height * scale);
        _dist = 20f * CellSize * scale;
        _yaw = 180f;
        _pitch = Mathf.RadToDeg(-0.977f);
        _target = new Vector3(-_mapSize.X * 0.5f * CellSize, 0f, _mapSize.Y * 0.5f * CellSize);

        if (instance.HasMeta("view_dist"))
        {
            _dist = instance.GetMeta("view_dist").AsSingle();
        }
        if (instance.HasMeta("view_target"))
        {
            _target = instance.GetMeta("view_target").AsVector3();
        }
        UpdateCamera();
        SetRingVisible(false);
        GD.Print($"[SCENE] 已加载 {scenePath}，节点 {CountNodes(instance)} 个，地图 {width:0}x{height:0} 格");
    }

    private static int CountNodes(Node node)
    {
        int count = 1;
        foreach (Node child in node.GetChildren())
        {
            count += CountNodes(child);
        }
        return count;
    }

    private void FrameCamera(W3eTerrain terrain)
    {
        _terrain = terrain;

        int centerX = terrain.Width / 2;
        int centerZ = terrain.Height / 2;
        _target = new Vector3(
            -centerX * CellSize,
            MapWorldBuilder.HeightAt(terrain, -centerX * CellSize, centerZ * CellSize),
            centerZ * CellSize);
        _dist = 20f * CellSize;
        _yaw = 180f;
        _pitch = Mathf.RadToDeg(-0.977f);
        SetRingVisible(false);
        UpdateCamera();
        GD.Print($"[CAM] reset target=({_target.X:0},{_target.Y:0},{_target.Z:0}) dist={_dist:0} yaw={_yaw:0} pitch={_pitch:0.0} cam=({_cam.Position.X:0},{_cam.Position.Y:0},{_cam.Position.Z:0}) fov={_cam.Fov:0}");
    }

    private void BuildRing()
    {
        _ringMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.25f, 1f, 0.4f, 0.45f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _ringMesh = new MeshInstance3D
        {
            MaterialOverride = _ringMat,
            Name = "BrushCells",
        };
        _ring = new Node3D { Name = "BrushCursor" };
        _ring.AddChild(_ringMesh);
        _ring.Visible = false;
        _vp.AddChild(_ring);
    }

    public void SetTerrainBrush(TerrainBrushShape shape, int size)
    {
        _brushShape = shape;
        _brushCells = Mathf.Max(1, size);
        _brushPreviewKey = null;
    }

    public void SetRingVisible(bool visible)
    {
        if (_ring != null)
        {
            _ring.Visible = visible;
        }
    }

    private void UpdateTerrainBrushPreview(Vector2I tile)
    {
        if (_terrain == null || _ringMesh == null)
        {
            return;
        }
        (int, int, int, TerrainBrushShape) key = (tile.X, tile.Y, _brushCells, _brushShape);
        if (_brushPreviewKey.HasValue && _brushPreviewKey.Value == key && _ringMesh.Mesh != null)
        {
            return;
        }
        _brushPreviewKey = key;
        int extent = Mathf.Max(1, _brushCells);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int dy = -extent; dy <= extent; dy++)
        {
            for (int dx = -extent; dx <= extent; dx++)
            {
                if (!TerrainBrushSettings.Contains(_brushShape, _brushCells, dx, dy))
                {
                    continue;
                }
                AddPreviewQuad(st, tile.X + dx, tile.Y + dy, CellSize);
            }
        }
        _ringMesh.Mesh = st.Commit();
    }

    private void UpdateCamera()
    {
        float yaw = Mathf.DegToRad(_yaw);
        float pitch = Mathf.DegToRad(_pitch);
        var offset = new Vector3(
            Mathf.Cos(pitch) * Mathf.Sin(yaw),
            -Mathf.Sin(pitch),
            Mathf.Cos(pitch) * Mathf.Cos(yaw)) * _dist;

        if (offset.Y > 0.01f && _target.Y + offset.Y > MaxCameraHeight)
        {
            float allowed = Mathf.Max(1f, MaxCameraHeight - _target.Y);
            float scale = Mathf.Clamp(allowed / offset.Y, 0.001f, 1f);
            _dist = Mathf.Max(1f, _dist * scale);
            offset *= scale;
        }

        _cam ??= new Camera3D { Current = true, Fov = _fov, Near = 0.05f * CellSize, Far = 2000f * CellSize };
        if (_cam.GetParent() == null)
        {
            _vp.AddChild(_cam);
        }
        _cam.Position = _target + offset;
        _cam.LookAt(_target, Vector3.Up);
        CameraChanged?.Invoke();
    }

    public void RunCameraSelfTest()
    {
        float wpp = WorldPerPixel();
        var before = _target;
        float yaw0 = _yaw;

        PanBy(new Vector2(120f, 0f));
        var pan = _target - before;
        float yawRad = Mathf.DegToRad(yaw0);
        var right = new Vector3(Mathf.Cos(yawRad), 0, -Mathf.Sin(yawRad));
        float dot = pan.X * right.X + pan.Z * right.Z;

        GD.Print($"[CAM] worldPerPixel={wpp:0.00} panLen={pan.Length():0.00} expect={120f * wpp:0.00} dotRight={dot:0.00} (应为负)");

        var afterPan = _target;
        OrbitBy(new Vector2(90f, 0f));
        GD.Print($"[CAM] yaw {yaw0:0.0} -> {_yaw:0.0}, targetMovedByOrbit={(_target - afterPan).Length():0.000} (应为 0)");

        var beforeV = _target;
        PanBy(new Vector2(0f, 120f));
        var panV = _target - beforeV;
        var forward = new Vector3(Mathf.Sin(yawRad), 0, Mathf.Cos(yawRad));
        float dotF = panV.X * forward.X + panV.Z * forward.Z;
        GD.Print($"[CAM] panDown120 len={panV.Length():0.00} dotForward={dotF:0.00} (应为负)");

        float startX = _target.X;
        float prevX = startX;
        bool monotonic = true;
        for (int i = 0; i < 30; i++)
        {
            PanBy(new Vector2(40f, 0f));
            if (_target.X < prevX - 0.01f)
            {
                monotonic = false;
            }
            prevX = _target.X;
        }
        GD.Print($"[CAM] panRight30 x {startX:0} -> {_target.X:0} (上界 0, 单调={monotonic})");

        _target = new Vector3(0f, _target.Y, _target.Z);
        for (int i = 0; i < 60; i++)
        {
            PanBy(new Vector2(-40f, 0f));
        }
        GD.Print($"[CAM] panLeft60 x -> {_target.X:0} (下界 {- _mapSize.X * CellSize:0})");

        var y0 = _target.Y;
        var cam0 = _cam.Position.Y;
        HeightBy(new Vector2(0f, -100f));
        UpdateCamera();
        GD.Print($"[CAM] heightUp100 targetY {y0:0.0} -> {_target.Y:0.0}, camY {cam0:0.0} -> {_cam.Position.Y:0.0} (应升高)");
    }

    public void FocusOn(Vector2 tile)
    {
        Vector2 world = MapToWorld(tile);
        float height = _terrain != null
            ? MapWorldBuilder.PickHeightAt(_terrain, world.X, world.Y)
            : _target.Y;
        _target = new Vector3(world.X, height, world.Y);
        ClampTarget();
        UpdateCamera();
    }

    public void SetDistance(float distance)
    {
        _dist = Mathf.Max(1f, distance);
        UpdateCamera();
        GD.Print($"[CAM] dist={_dist:0} camY={_cam.Position.Y:0} limit={MaxCameraHeight:0}");
    }

    public void ResetCamera()
    {
        if (_terrain != null)
        {
            FrameCamera(_terrain);
            return;
        }

        _yaw = 180f;
        _pitch = Mathf.RadToDeg(-0.977f);
        _dist = 20f * CellSize;
        _target = new Vector3(-Cells * CellSize * 0.5f, 30f, Cells * CellSize * 0.5f);
        UpdateCamera();
    }

    public override void _Process(double delta)
    {
        _world?.TickWater(delta);
        if (OS.GetEnvironment("EDITOR_CAM_RISE") == "1" && _terrain != null)
        {
            SetTargetHeight(TargetHeight + 40f);
        }

        var local = GetLocalMousePosition();
        var rect = new Rect2(Vector2.Zero, Size);
        if (!rect.HasPoint(local))
        {
            _hasHoverTile = false;
            if (_ring != null)
            {
                _ring.Visible = false;
            }
            if (_doodadPreviewNode != null && IsInstanceValid(_doodadPreviewNode))
            {
                _doodadPreviewNode.Visible = false;
            }
            if (_pathingPreviewNode != null && IsInstanceValid(_pathingPreviewNode))
            {
                _pathingPreviewNode.Visible = false;
            }
            HideUnitBrushPreview();
            return;
        }

        if (!PickHover(local, out Vector3 hit, out Vector2I tile))
        {
            _hasHoverTile = false;
            _ring.Visible = false;
            if (_doodadPreviewNode != null && IsInstanceValid(_doodadPreviewNode))
            {
                _doodadPreviewNode.Visible = false;
            }
            if (_pathingPreviewNode != null && IsInstanceValid(_pathingPreviewNode))
            {
                _pathingPreviewNode.Visible = false;
            }
            HideUnitBrushPreview();
            return;
        }

        _hoverTile = tile;
        _hasHoverTile = true;
        _ring.Visible = _brushVisible && _brushCursorEnabled;
        _ring.Position = Vector3.Zero;
        UpdateTerrainBrushPreview(tile);
        if (_doodadPreviewDefinition != null)
        {
            UpdateDoodadBrushPreview(hit);
        }
        if (_pathingPreviewOn)
        {
            UpdatePathingBrushPreview(hit);
        }
        if (_unitBrushPreview != null && IsInstanceValid(_unitBrushPreview))
        {
            _unitBrushPreview.Position = hit;
            _unitBrushPreview.Visible = true;
        }
        CursorMoved?.Invoke(WorldToMap(hit), hit.Y);
    }

    private bool PickHover(Vector2 local, out Vector3 hit, out Vector2I tile)
    {
        hit = Vector3.Zero;
        tile = default;
        if (_cam == null || _terrain == null)
        {
            return false;
        }

        Vector2 p = local * (_vp.Size / Size);
        Vector3 o = _cam.ProjectRayOrigin(p);
        Vector3 d = _cam.ProjectRayNormal(p);
        if (!TryPickTerrain(o, d, out hit))
        {
            return false;
        }

        Vector2 cell = WorldToMap(hit);
        tile = new Vector2I(
            Mathf.Clamp(Mathf.FloorToInt(cell.X), 0, Mathf.Max(0, _terrain.Width - 1)),
            Mathf.Clamp(Mathf.FloorToInt(cell.Y), 0, Mathf.Max(0, _terrain.Height - 1)));
        return true;
    }


    private bool TryPickTerrain(Vector3 origin, Vector3 dir, out Vector3 hit)
    {
        hit = Vector3.Zero;
        if (_terrain == null)
        {
            return false;
        }

        int columns = Mathf.Max(1, _terrain.Width - 1);
        int rows = Mathf.Max(1, _terrain.Height - 1);
        float minX = -columns * CellSize;
        float maxX = 0f;
        float minZ = 0f;
        float maxZ = rows * CellSize;
        float t0 = 0f;
        float t1 = float.PositiveInfinity;

        if (Mathf.Abs(dir.X) < 0.000001f)
        {
            if (origin.X < minX || origin.X > maxX)
            {
                return false;
            }
        }
        else
        {
            float a = (minX - origin.X) / dir.X;
            float b = (maxX - origin.X) / dir.X;
            t0 = Mathf.Max(t0, Mathf.Min(a, b));
            t1 = Mathf.Min(t1, Mathf.Max(a, b));
        }

        if (Mathf.Abs(dir.Z) < 0.000001f)
        {
            if (origin.Z < minZ || origin.Z > maxZ)
            {
                return false;
            }
        }
        else
        {
            float a = (minZ - origin.Z) / dir.Z;
            float b = (maxZ - origin.Z) / dir.Z;
            t0 = Mathf.Max(t0, Mathf.Min(a, b));
            t1 = Mathf.Min(t1, Mathf.Max(a, b));
        }

        if (t1 <= t0)
        {
            return false;
        }

        Vector3 start = origin + dir * t0;
        float gridX = -start.X / CellSize;
        float gridZ = start.Z / CellSize;
        float stepX = -dir.X / CellSize;
        float stepZ = dir.Z / CellSize;
        int cellX = Mathf.FloorToInt(gridX);
        int cellZ = Mathf.FloorToInt(gridZ);
        int cellStepX = stepX > 0f ? 1 : (stepX < 0f ? -1 : 0);
        int cellStepZ = stepZ > 0f ? 1 : (stepZ < 0f ? -1 : 0);
        float nextX = cellX + (cellStepX > 0 ? 1 : 0);
        float nextZ = cellZ + (cellStepZ > 0 ? 1 : 0);
        float tMaxX = cellStepX == 0 ? float.PositiveInfinity : (nextX - gridX) / stepX;
        float tMaxZ = cellStepZ == 0 ? float.PositiveInfinity : (nextZ - gridZ) / stepZ;
        float tDeltaX = cellStepX == 0 ? float.PositiveInfinity : Mathf.Abs(1f / stepX);
        float tDeltaZ = cellStepZ == 0 ? float.PositiveInfinity : Mathf.Abs(1f / stepZ);
        float best = float.PositiveInfinity;
        float tBase = t0;
        float tEnter = 0f;

        for (int i = 0; i < columns + rows + 4; i++)
        {
            if (cellX >= 0 && cellX < columns && cellZ >= 0 && cellZ < rows)
            {
                if (TryPickCell(cellX, cellZ, origin, dir, tBase, out float cellT) && cellT < best)
                {
                    best = cellT;
                }
            }

            if (best < float.PositiveInfinity)
            {
                break;
            }
            if (tMaxX < tMaxZ)
            {
                cellX += cellStepX;
                tEnter = tMaxX;
                tMaxX += tDeltaX;
            }
            else
            {
                cellZ += cellStepZ;
                tEnter = tMaxZ;
                tMaxZ += tDeltaZ;
            }
            if (tBase + tEnter > t1)
            {
                break;
            }
        }

        if (float.IsPositiveInfinity(best))
        {
            return false;
        }

        hit = origin + dir * best;
        int waterX = Mathf.Clamp(Mathf.FloorToInt(-hit.X / CellSize), 0, _terrain.Width - 1);
        int waterZ = Mathf.Clamp(Mathf.FloorToInt(hit.Z / CellSize), 0, _terrain.Height - 1);
        if (_terrain.Corners[waterZ * _terrain.Width + waterX].HasWater)
        {
            float water = MapWorldBuilder.WaterPlaneHeightAt(_terrain, hit.X, hit.Z);
            if (water > hit.Y)
            {
                hit.Y = water;
            }
        }
        return true;
    }

    private bool TryPickCell(int cellX, int cellZ, Vector3 origin, Vector3 dir, float minT, out float distance)
    {
        distance = 0f;
        Vector3 p00 = CellCorner(cellX, cellZ);
        Vector3 p10 = CellCorner(cellX + 1, cellZ);
        Vector3 p01 = CellCorner(cellX, cellZ + 1);
        Vector3 p11 = CellCorner(cellX + 1, cellZ + 1);
        if (IntersectTriangle(origin, dir, p00, p10, p11, minT, out float t))
        {
            distance = t;
            return true;
        }
        if (IntersectTriangle(origin, dir, p00, p11, p01, minT, out t))
        {
            distance = t;
            return true;
        }
        return false;
    }

    private Vector3 CellCorner(int x, int z)
        => new(-x * CellSize, MapWorldBuilder.CornerSurfaceHeightAt(_terrain, x, z), z * CellSize);

    private static bool IntersectTriangle(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c,
        float minT, out float distance)
    {
        distance = 0f;
        Vector3 normal = (b - a).Cross(c - a);
        float denom = normal.Dot(dir);
        if (Mathf.Abs(denom) < 0.0000001f)
        {
            return false;
        }
        float t = normal.Dot(a - origin) / denom;
        if (t < minT)
        {
            return false;
        }
        Vector3 point = origin + dir * t;
        float v0x = b.X - a.X;
        float v0z = b.Z - a.Z;
        float v1x = c.X - a.X;
        float v1z = c.Z - a.Z;
        float v2x = point.X - a.X;
        float v2z = point.Z - a.Z;
        float d00 = v0x * v0x + v0z * v0z;
        float d01 = v0x * v1x + v0z * v1z;
        float d11 = v1x * v1x + v1z * v1z;
        float d20 = v2x * v0x + v2z * v0z;
        float d21 = v2x * v1x + v2z * v1z;
        float bary = d00 * d11 - d01 * d01;
        if (Mathf.Abs(bary) < 0.0000001f)
        {
            return false;
        }
        float v = (d11 * d20 - d01 * d21) / bary;
        float w = (d00 * d21 - d01 * d20) / bary;
        float u = 1f - v - w;
        if (u < -0.0001f || v < -0.0001f || w < -0.0001f)
        {
            return false;
        }
        distance = t;
        return true;
    }

    private float WorldPerPixel()
    {

        float h = _vp != null && _vp.Size.Y > 8 ? _vp.Size.Y : (Size.Y > 8 ? Size.Y : 720f);
        return 2f * _dist * Mathf.Tan(Mathf.DegToRad(_cam.Fov * 0.5f)) / h;
    }

    public void PanBy(Vector2 screenDelta)
    {
        float yaw = Mathf.DegToRad(_yaw);
        var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        var forward = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
        float k = WorldPerPixel();

        _target += (-right * screenDelta.X - forward * screenDelta.Y) * k;
        ClampTarget();
    }

    public void HeightBy(Vector2 screenDelta)
    {
        var look = (_target - _cam.Position).Normalized();
        float k = WorldPerPixel() * 0.35f;
        _target += -look * (-screenDelta.Y * k);

        float headroom = MaxCameraHeight - -Mathf.Sin(Mathf.DegToRad(_pitch)) * _dist;
        _target = new Vector3(_target.X, Mathf.Clamp(_target.Y, -200f, Mathf.Max(-200f, headroom)), _target.Z);
        ClampTarget();
    }

    public void OrbitBy(Vector2 screenDelta)
    {
        _yaw -= screenDelta.X * 0.25f;
        _pitch = Mathf.Clamp(_pitch - screenDelta.Y * 0.25f, -88f, -6f);
    }

    public static Vector2 MapToWorld(Vector2 tile)
    {
        return new Vector2(-tile.X * CellSize, tile.Y * CellSize);
    }

    private static Vector3 ToWorld(Vector3 mapPoint)
    {
        return new Vector3(-mapPoint.X, mapPoint.Y, mapPoint.Z);
    }

    public static Vector2 WorldToMap(Vector3 world)
    {
        return new Vector2(-world.X / CellSize, world.Z / CellSize);
    }

    private void ClampTarget()
    {

        _target = new Vector3(
            Mathf.Clamp(_target.X, -_mapSize.X * CellSize, 0f),
            _target.Y,
            Mathf.Clamp(_target.Z, 0f, _mapSize.Y * CellSize));
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.Left && mb.Pressed:
                CancelMarquee();
                if (PickHover(GetLocalMousePosition(), out Vector3 pressedHit, out Vector2I pressedTile))
                {
                    WorldPressed?.Invoke(pressedHit);
                    BrushPressed?.Invoke(pressedTile);
                    AcceptEvent();
                }
                break;
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.Left && !mb.Pressed:
                if (_marqueeActive)
                {
                    Rect2 rect = MarqueeRect(GetLocalMousePosition());
                    _marqueeActive = false;
                    _marqueePending = false;
                    _marquee?.Clear();
                    MarqueeReleased?.Invoke(rect);
                    AcceptEvent();
                    break;
                }
                _marqueePending = false;
                _marquee?.Clear();
                WorldReleased?.Invoke();
                BrushReleased?.Invoke();
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when (mm.ButtonMask & MouseButtonMask.Left) != 0:
                if (UpdateMarquee(GetLocalMousePosition()))
                {
                    AcceptEvent();
                    break;
                }
                if (PickHover(GetLocalMousePosition(), out Vector3 draggedHit, out Vector2I draggedTile))
                {
                    WorldDragged?.Invoke(draggedHit);
                    BrushDragged?.Invoke(draggedTile);
                    AcceptEvent();
                }
                break;
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed:
                if (WheelHandler != null && WheelHandler(1))
                {
                    AcceptEvent();
                    break;
                }
                _dist = Mathf.Clamp(_dist * 0.887f, 0.001f * CellSize, 1000f * CellSize);
                UpdateCamera();
                AcceptEvent();
                break;
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed:
                if (WheelHandler != null && WheelHandler(-1))
                {
                    AcceptEvent();
                    break;
                }
                _dist = Mathf.Clamp(_dist * 1.127f, 0.001f * CellSize, 1000f * CellSize);
                UpdateCamera();
                AcceptEvent();
                break;

            case InputEventMouseMotion mm when (mm.ButtonMask & MouseButtonMask.Right) != 0:
                if (mm.ShiftPressed)
                {
                    HeightBy(mm.Relative);
                }
                else if (mm.CtrlPressed)
                {
                    OrbitBy(mm.Relative);
                }
                else
                {
                    PanBy(mm.Relative);
                }
                UpdateCamera();
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when (mm.ButtonMask & MouseButtonMask.Middle) != 0:
                PanBy(mm.Relative);
                UpdateCamera();
                AcceptEvent();
                break;
        }
    }
}
