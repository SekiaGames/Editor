using Godot;

namespace WorldEdit;

public static class HotkeyProbe
{
    private static int _pass;
    private static int _fail;
    private static string _lastFired;

    public static void StartInputPath(Main main) => main.CallDeferred(nameof(Main.RunHotkeyInputProbe));

    public static void RunInputPath(Main main)
    {
        EditorHotkeys.ResetDefaults();
        Stub.Fire("ui.settings");
        Windows.SettingsTab = 3;
        Callable.From(() => InjectAfterLayout(main)).CallDeferred();
    }

    private static void InjectAfterLayout(Main main)
    {
        var pad = Windows.UndoPad;
        if (pad == null || !GodotObject.IsInstanceValid(pad))
        {
            GD.Print("[HOTKEY-INPUT] FAIL 设置窗口里没取到撤销按键框");
            main.GetTree().Quit();
            return;
        }

        pad.StartCapture();
        GD.Print($"[HOTKEY-INPUT] 录制前文本={pad.Text} 焦点={pad.HasFocus()}");

        var combo = new InputEventKey
        {
            Keycode = Key.U,
            CtrlPressed = true,
            Pressed = true,
            Echo = false,
        };

        pad.GetViewport().PushInput(combo);
        GD.Print($"[HOTKEY-INPUT] 投递 Ctrl+U 后 文本={pad.Text} 绑定={EditorHotkeys.UndoText}");

        if (EditorHotkeys.UndoText == "Ctrl+U" && pad.Text == "Ctrl+U")
        {
            GD.Print("[HOTKEY-INPUT] PASS 捕获控件收到真实按键并落键");
        }
        else
        {
            GD.Print("[HOTKEY-INPUT] FAIL 捕获控件没收到真实按键");
        }

        var global = new InputEventKey
        {
            Keycode = Key.U,
            CtrlPressed = true,
            Pressed = true,
            Echo = false,
        };
        main._UnhandledKeyInput(global);
        GD.Print(EditorHotkeys.IsUndo(global)
            ? "[HOTKEY-INPUT] PASS 改键后 Ctrl+U 可被编辑器识别"
            : "[HOTKEY-INPUT] FAIL 改键后 Ctrl+U 未被编辑器识别");

        EditorHotkeys.ResetDefaults();
        main.GetTree().Quit();
    }

    public static void Run(Main main)
    {
        _pass = 0;
        _fail = 0;
        Stub.Fired += OnFired;

        EditorHotkeys.ResetDefaults();
        Check("默认撤销绑定", EditorHotkeys.UndoText, "Ctrl+Z");
        Check("默认重做绑定", EditorHotkeys.RedoText, "Ctrl+Y");
        Check("Ctrl+Z 命中撤销", EditorHotkeys.IsUndo(Key_(Key.Z, ctrl: true)), true);
        Check("Ctrl+Z 不命中重做", EditorHotkeys.IsRedo(Key_(Key.Z, ctrl: true)), false);
        Check("Ctrl+Y 命中重做", EditorHotkeys.IsRedo(Key_(Key.Y, ctrl: true)), true);
        Check("裸 Z 不命中撤销", EditorHotkeys.IsUndo(Key_(Key.Z)), false);
        Check("Ctrl+Shift+Z 不命中撤销", EditorHotkeys.IsUndo(Key_(Key.Z, ctrl: true, shift: true)), false);

        EditorHotkeys.SetUndo(Key_(Key.U, ctrl: true, shift: true));
        EditorHotkeys.SetRedo(Key_(Key.R, ctrl: true));
        Check("改键后显示撤销", EditorHotkeys.UndoText, "Ctrl+Shift+U");
        Check("改键后显示重做", EditorHotkeys.RedoText, "Ctrl+R");
        Check("改键后旧 Ctrl+Z 失效", EditorHotkeys.IsUndo(Key_(Key.Z, ctrl: true)), false);
        Check("改键后新 Ctrl+Shift+U 生效", EditorHotkeys.IsUndo(Key_(Key.U, ctrl: true, shift: true)), true);

        EditorHotkeys.SetUndo(Key_(Key.None, ctrl: true));
        Check("清除后不响应", EditorHotkeys.IsUndo(Key_(Key.Z, ctrl: true)), false);
        Check("清除后显示未绑定", EditorHotkeys.UndoText, "未绑定");

        EditorHotkeys.ResetDefaults();
        Fire(main, Key_(Key.Z, ctrl: true));
        Check("默认 Ctrl+Z 走撤销", _lastFired, "edit.undo");
        Fire(main, Key_(Key.Y, ctrl: true));
        Check("默认 Ctrl+Y 走重做", _lastFired, "edit.redo");

        EditorHotkeys.SetUndo(Key_(Key.U, ctrl: true));
        _lastFired = null;
        Fire(main, Key_(Key.Z, ctrl: true));
        Check("改键后 Ctrl+Z 不再触发撤销", _lastFired, null);
        Fire(main, Key_(Key.U, ctrl: true));
        Check("改键后 Ctrl+U 触发撤销", _lastFired, "edit.undo");

        RunPadCapture();

        EditorHotkeys.ResetDefaults();
        Stub.Fired -= OnFired;
        GD.Print($"[HOTKEY-TEST] PASS {_pass} FAIL {_fail}");
    }

    private static void RunPadCapture()
    {
        EditorHotkeys.ResetDefaults();
        var pad = new ShortcutPad(
            () => new InputEventKey
            {
                Keycode = EditorHotkeys.UndoKey,
                CtrlPressed = EditorHotkeys.UndoCtrl,
                ShiftPressed = EditorHotkeys.UndoShift,
            },
            EditorHotkeys.SetUndo);

        Check("未录制时不吃按键", pad.TryCapture(Key_(Key.Z, ctrl: true)), false);

        pad.StartCapture();
        Check("录制中先按 Ctrl 只提示不落键", pad.TryCapture(Key_(Key.Ctrl, ctrl: true)), true);
        Check("只按修饰键不改绑定", EditorHotkeys.UndoText, "Ctrl+Z");

        Check("录制中按 Ctrl+Shift+U 落键", pad.TryCapture(Key_(Key.U, ctrl: true, shift: true)), true);
        Check("录制后绑定生效", EditorHotkeys.UndoText, "Ctrl+Shift+U");
        Check("录制后界面文本同步", pad.Text, "Ctrl+Shift+U");

        pad.StartCapture();
        Check("录制中按 Esc 取消", pad.TryCapture(Key_(Key.Escape)), true);
        Check("Esc 不改变绑定", EditorHotkeys.UndoText, "Ctrl+Shift+U");
        Check("取消后再按组合键无效", pad.TryCapture(Key_(Key.P, ctrl: true)), false);

        pad.ClearBinding();
        Check("清除按钮置空绑定", EditorHotkeys.UndoText, "未绑定");
        Check("清除按钮同步文本", pad.Text, "未绑定");

        EditorHotkeys.SetRedo(Key_(Key.R, ctrl: true));
        var redoPad = new ShortcutPad(
            () => new InputEventKey { Keycode = EditorHotkeys.RedoKey, CtrlPressed = EditorHotkeys.RedoCtrl },
            EditorHotkeys.SetRedo);
        Check("重做面板读当前绑定", redoPad.Text, "Ctrl+R");
        redoPad.ClearBinding();
        Check("重做面板清除生效", EditorHotkeys.RedoText, "未绑定");

        EditorHotkeys.ResetDefaults();
        var resetPad = new ShortcutPad(
            () => new InputEventKey { Keycode = EditorHotkeys.UndoKey, CtrlPressed = EditorHotkeys.UndoCtrl },
            EditorHotkeys.SetUndo);
        resetPad.ClearBinding();
        Check("恢复默认前为空", resetPad.Text, "未绑定");
        EditorHotkeys.ResetDefaults();
        resetPad.Refresh();
        Check("恢复默认后刷新", resetPad.Text, "Ctrl+Z");
    }

    private static void OnFired(string id) => _lastFired = id;

    private static void Fire(Main main, InputEventKey key)
    {
        _lastFired = null;
        main._UnhandledKeyInput(key);
    }

    private static InputEventKey Key_(Key keycode, bool ctrl = false, bool shift = false, bool alt = false, bool meta = false) =>
        new()
        {
            Keycode = keycode,
            Pressed = true,
            CtrlPressed = ctrl,
            ShiftPressed = shift,
            AltPressed = alt,
            MetaPressed = meta,
        };

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            _pass++;
            GD.Print($"[HOTKEY-TEST] PASS {label} = {actual ?? "null"}");
            return;
        }
        _fail++;
        GD.Print($"[HOTKEY-TEST] FAIL {label} 期望 {expected ?? "null"} 实际 {actual ?? "null"}");
    }
}
