using Godot;

namespace WorldEdit;

public partial class SelectionMarquee : Control
{
    private Rect2 _rect;
    private bool _active;

    public SelectionMarquee()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Visible = false;
    }

    public void ShowRect(Rect2 rect)
    {
        _rect = rect;
        _active = true;
        Visible = true;
        QueueRedraw();
    }

    public void Clear()
    {
        _active = false;
        Visible = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_active || _rect.Size.X < 1f || _rect.Size.Y < 1f)
        {
            return;
        }
        DrawRect(_rect, new Color(0.36f, 0.66f, 1f, 0.16f), true);
        DrawRect(_rect, new Color(0.36f, 0.66f, 1f, 0.95f), false, 1f);
    }
}
