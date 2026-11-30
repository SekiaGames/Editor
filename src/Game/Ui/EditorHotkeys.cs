using Godot;
using System.Collections.Generic;

namespace WorldEdit;

public enum EditorAction
{
    NewMap,
    OpenMap,
    SaveMap,
    SaveMapAs,
    TestMap,
    Undo,
    Redo,
    Delete,
    SelectAll,
    CopySelection,
    PasteSelection,
    ToggleUnits,
    ToggleDoodads,
    TogglePathing,
    ToggleWireframe,
    ToggleGrid,
    SwitchCamera,
    ReloadTheme,
    DoodadScaleUp,
    DoodadScaleDown,
    DoodadHeightUp,
    DoodadHeightDown,
}

public static class EditorHotkeys
{
    private sealed class Binding
    {
        public string Label;
        public InputEventKey Default;
        public InputEventKey Current;
    }

    private static readonly Dictionary<EditorAction, Binding> Map = new();
    private static readonly List<EditorAction> Order = new();

    static EditorHotkeys()
    {
        Add(EditorAction.NewMap, "新建地图", Key.N, ctrl: true);
        Add(EditorAction.OpenMap, "打开地图", Key.O, ctrl: true);
        Add(EditorAction.SaveMap, "保存地图", Key.S, ctrl: true);
        Add(EditorAction.SaveMapAs, "另存为", Key.S, ctrl: true, shift: true);
        Add(EditorAction.TestMap, "测试地图", Key.T, ctrl: true);
        Add(EditorAction.Undo, "撤销", Key.Z, ctrl: true);
        Add(EditorAction.Redo, "重做", Key.Y, ctrl: true);
        Add(EditorAction.Delete, "删除选中", Key.Delete);
        Add(EditorAction.SelectAll, "全选装饰物", Key.A, ctrl: true);
        Add(EditorAction.CopySelection, "复制选中", Key.C, ctrl: true);
        Add(EditorAction.PasteSelection, "粘贴", Key.V, ctrl: true);
        Add(EditorAction.ToggleUnits, "显示/隐藏单位", Key.U);
        Add(EditorAction.ToggleDoodads, "显示/隐藏装饰物", Key.D);
        Add(EditorAction.TogglePathing, "地面寻路", Key.P);
        Add(EditorAction.ToggleWireframe, "线框模式", Key.T);
        Add(EditorAction.ToggleGrid, "显示栅格", Key.F3);
        Add(EditorAction.SwitchCamera, "切换相机", Key.F1);
        Add(EditorAction.ReloadTheme, "重载界面主题", Key.F5);
        Add(EditorAction.DoodadScaleUp, "装饰物放大 Z", Key.Pageup);
        Add(EditorAction.DoodadScaleDown, "装饰物缩小 Z", Key.Pagedown);
        Add(EditorAction.DoodadHeightUp, "装饰物抬高", Key.Pageup, ctrl: true);
        Add(EditorAction.DoodadHeightDown, "装饰物降低", Key.Pagedown, ctrl: true);
    }

    public static IReadOnlyList<EditorAction> Actions => Order;

    public static string Label(EditorAction action) => Map[action].Label;

    public static InputEventKey Get(EditorAction action) => Map[action].Current;

    public static void Set(EditorAction action, InputEventKey key) => Map[action].Current = Normalize(key);

    public static void Clear(EditorAction action) => Map[action].Current = new InputEventKey { Keycode = Key.None };

    public static bool Matches(EditorAction action, InputEventKey key) => Matches(key, Map[action].Current);

    public static string Text(EditorAction action) => Format(Map[action].Current);

    public static void ResetDefaults()
    {
        foreach (EditorAction action in Order)
        {
            Map[action].Current = Normalize(Map[action].Default);
        }
    }

    public static void ResetDefault(EditorAction action)
    {
        Map[action].Current = Normalize(Map[action].Default);
    }

    public static Key UndoKey => Get(EditorAction.Undo).Keycode;
    public static bool UndoCtrl => Get(EditorAction.Undo).CtrlPressed;
    public static bool UndoShift => Get(EditorAction.Undo).ShiftPressed;
    public static bool UndoAlt => Get(EditorAction.Undo).AltPressed;
    public static bool UndoMeta => Get(EditorAction.Undo).MetaPressed;

    public static Key RedoKey => Get(EditorAction.Redo).Keycode;
    public static bool RedoCtrl => Get(EditorAction.Redo).CtrlPressed;
    public static bool RedoShift => Get(EditorAction.Redo).ShiftPressed;
    public static bool RedoAlt => Get(EditorAction.Redo).AltPressed;
    public static bool RedoMeta => Get(EditorAction.Redo).MetaPressed;

    public static void SetUndo(InputEventKey key) => Set(EditorAction.Undo, key);

    public static void SetRedo(InputEventKey key) => Set(EditorAction.Redo, key);

    public static bool IsUndo(InputEventKey key) => Matches(EditorAction.Undo, key);

    public static bool IsRedo(InputEventKey key) => Matches(EditorAction.Redo, key);

    public static string UndoText => Text(EditorAction.Undo);

    public static string RedoText => Text(EditorAction.Redo);

    public static string Format(InputEventKey key) =>
        Format(key.Keycode, key.CtrlPressed, key.ShiftPressed, key.AltPressed, key.MetaPressed);

    public static string Format(Key key, bool ctrl, bool shift, bool alt, bool meta)
    {
        if (key == Key.None)
        {
            return "未绑定";
        }
        var parts = new List<string>();
        if (ctrl)
        {
            parts.Add("Ctrl");
        }
        if (shift)
        {
            parts.Add("Shift");
        }
        if (alt)
        {
            parts.Add("Alt");
        }
        if (meta)
        {
            parts.Add("Meta");
        }
        parts.Add(KeyName(key));
        return string.Join("+", parts);
    }

    public static bool IsModifierOnly(Key key) =>
        key is Key.Shift or Key.Ctrl or Key.Meta or Key.Alt;

    private static void Add(EditorAction action, string label, Key keycode, bool ctrl = false, bool shift = false,
        bool alt = false, bool meta = false)
    {
        var key = new InputEventKey
        {
            Keycode = keycode,
            CtrlPressed = ctrl,
            ShiftPressed = shift,
            AltPressed = alt,
            MetaPressed = meta,
        };
        Order.Add(action);
        Map[action] = new Binding
        {
            Label = label,
            Default = Normalize(key),
            Current = Normalize(key),
        };
    }

    private static InputEventKey Normalize(InputEventKey key) =>
        new()
        {
            Keycode = key.Keycode,
            CtrlPressed = key.CtrlPressed,
            ShiftPressed = key.ShiftPressed,
            AltPressed = key.AltPressed,
            MetaPressed = key.MetaPressed,
        };

    private static bool Matches(InputEventKey key, InputEventKey bound) =>
        bound.Keycode != Key.None
        && key.Keycode == bound.Keycode
        && key.CtrlPressed == bound.CtrlPressed
        && key.ShiftPressed == bound.ShiftPressed
        && key.AltPressed == bound.AltPressed
        && key.MetaPressed == bound.MetaPressed;

    private static string KeyName(Key key)
    {
        if (key == Key.None)
        {
            return "未绑定";
        }
        if (key >= Key.F1 && key <= Key.F35)
        {
            return key.ToString();
        }
        if (key >= Key.Key0 && key <= Key.Key9)
        {
            return ((int)key - (int)Key.Key0).ToString();
        }
        return key.ToString();
    }
}