using Godot;

namespace WorldEdit;

public static class EditorHotkeys
{
    private static InputEventKey _undo = new() { Keycode = Key.Z, CtrlPressed = true };
    private static InputEventKey _redo = new() { Keycode = Key.Y, CtrlPressed = true };

    public static Key UndoKey => _undo.Keycode;
    public static bool UndoCtrl => _undo.CtrlPressed;
    public static bool UndoShift => _undo.ShiftPressed;
    public static bool UndoAlt => _undo.AltPressed;
    public static bool UndoMeta => _undo.MetaPressed;

    public static Key RedoKey => _redo.Keycode;
    public static bool RedoCtrl => _redo.CtrlPressed;
    public static bool RedoShift => _redo.ShiftPressed;
    public static bool RedoAlt => _redo.AltPressed;
    public static bool RedoMeta => _redo.MetaPressed;

    public static void SetUndo(InputEventKey key) => _undo = Normalize(key);

    public static void SetRedo(InputEventKey key) => _redo = Normalize(key);

    public static void ResetDefaults()
    {
        _undo = new InputEventKey { Keycode = Key.Z, CtrlPressed = true };
        _redo = new InputEventKey { Keycode = Key.Y, CtrlPressed = true };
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

    public static bool IsUndo(InputEventKey key) => Matches(key, _undo);

    public static bool IsRedo(InputEventKey key) => Matches(key, _redo);

    private static bool Matches(InputEventKey key, InputEventKey bound) =>
        bound.Keycode != Key.None
        && key.Keycode == bound.Keycode
        && key.CtrlPressed == bound.CtrlPressed
        && key.ShiftPressed == bound.ShiftPressed
        && key.AltPressed == bound.AltPressed
        && key.MetaPressed == bound.MetaPressed;

    public static string Format(InputEventKey key) =>
        Format(key.Keycode, key.CtrlPressed, key.ShiftPressed, key.AltPressed, key.MetaPressed);

    public static string UndoText => Format(_undo);

    public static string RedoText => Format(_redo);

    public static string Format(Key key, bool ctrl, bool shift, bool alt, bool meta)
    {
        if (key == Key.None)
        {
            return "未绑定";
        }
        var parts = new System.Collections.Generic.List<string>();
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
