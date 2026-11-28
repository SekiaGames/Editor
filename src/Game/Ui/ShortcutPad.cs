using Godot;

namespace WorldEdit;

public sealed partial class ShortcutPad : Button
{
    private readonly System.Func<InputEventKey> _readBinding;
    private readonly System.Action<InputEventKey> _writeBinding;
    private bool _capturing;

    public ShortcutPad(System.Func<InputEventKey> readBinding, System.Action<InputEventKey> writeBinding)
    {
        _readBinding = readBinding;
        _writeBinding = writeBinding;
        ToggleMode = false;
        FocusMode = FocusModeEnum.All;
        CustomMinimumSize = new Vector2(150, 26);
        TooltipText = "点击后按下新的按键组合";
        AddThemeFontSizeOverride("font_size", 12);
        Pressed += StartCapture;
        Refresh();
    }

    public void StartCapture()
    {
        _capturing = true;
        Text = "请按新组合键";
        GrabFocus();
    }

    public override void _Input(InputEvent @event)
    {
        if (!_capturing || @event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }
        TryCapture(key);
        GetViewport()?.SetInputAsHandled();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            base._GuiInput(@event);
            return;
        }

        TryCapture(key);
        AcceptEvent();
    }

    public bool TryCapture(InputEventKey key)
    {
        if (!_capturing)
        {
            return false;
        }
        if (EditorHotkeys.IsModifierOnly(key.Keycode))
        {
            Text = EditorHotkeys.Format(key);
            return true;
        }
        if (key.Keycode == Key.Escape)
        {
            _capturing = false;
            Refresh();
            return true;
        }
        _writeBinding(key);
        _capturing = false;
        Refresh();
        return true;
    }

    public void ClearBinding()
    {
        _writeBinding(new InputEventKey { Keycode = Key.None });
        _capturing = false;
        Refresh();
    }

    public void Refresh()
    {
        Text = EditorHotkeys.Format(_readBinding());
    }
}
