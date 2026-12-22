using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using OppressiveCombatUI.Core;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.BrushSize;

internal sealed class BrushTools(NMapScreen map, BrushPresentation brush, Action<Exception> fail) : IDisposable
{
    private const float Inset = 22, Track = 200;
    private readonly NinePatchRect bar = map.GetNode<NinePatchRect>("%DrawingTools");
    private readonly Control clear = map.GetNode<Control>("%ClearButton");
    private readonly PackedScene pen = map.Drawings.Get("_lineDrawScene").As<PackedScene>();
    private readonly Control hit = new()
    {
        Name = "OCU_BrushSize", MouseFilter = Control.MouseFilterEnum.Stop,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly Control slider = new()
    {
        Name = "OCU_WidthSlider", MouseFilter = Control.MouseFilterEnum.Stop,
        Size = new(Track + 2 * Inset, 54), Visible = false, ZIndex = 201
    };
    private readonly BrushPreview preview = new();
    private HBoxContainer? row;
    private float value = .25f;
    private bool hover, dragging, mounted, tipShown;
    private float originalWidth, expandedWidth;
    public NMapScreen Map => map;
    public string PenPath => pen.ResourcePath;
    public float Factor => WidthScale.At(value);

    public void Mount()
    {
        row = clear.GetParent() as HBoxContainer ?? throw new InvalidOperationException("地图工具栏布局已变更");
        if (row.GetChildCount() != 3 || row.GetChild(2) != clear || bar.ClipContents ||
            row.GetParent() != bar || !IsInstanceValid(pen))
            throw new InvalidOperationException("绘图工具栏已被接管");
        originalWidth = bar.Size.X;
        float side = clear.Size.Y;
        hit.CustomMinimumSize = Vector2.One * side;
        expandedWidth = originalWidth + side + row.GetThemeConstant("separation");
        bar.Size = new(expandedWidth, bar.Size.Y);
        row.AddChild(hit);
        bar.AddChild(slider);
        preview.Mount(bar);
        hit.Draw += DrawIcon;
        hit.MouseEntered += Enter;
        hit.MouseExited += Leave;
        hit.GuiInput += OnButton;
        slider.GuiInput += OnSlider;
        slider.Draw += DrawSlider;
        mounted = true;
    }

    public bool Hit(Vector2 point)
    {
        static bool Inside(Control control, Vector2 p) => control.IsVisibleInTree() &&
            new Rect2(Vector2.Zero, control.Size).HasPoint(control.GetGlobalTransformWithCanvas().AffineInverse() * p);
        return Inside(hit, point) || Inside(slider, point);
    }

    public void Update()
    {
        if (!IsInstanceValid(hit) || !IsInstanceValid(slider) || !IsInstanceValid(row) ||
            hit.GetParent() != row || row!.GetParent() != bar || slider.GetParent() != bar ||
            row.GetChildCount() != 4 || !Mathf.IsEqualApprox(bar.Size.X, expandedWidth))
            throw new InvalidOperationException("笔刷粗细控件布局发生冲突");
        if (!slider.Visible) return;
        if (!bar.IsVisibleInTree() || !ActiveScreenContext.Instance.IsCurrent(map))
        {
            Close();
            return;
        }
        var center = row.Position + hit.Position + hit.Size * .5f;
        slider.Position = new(center.X - slider.Size.X * .5f, -slider.Size.Y - 9);
        if (!dragging && Input.IsMouseButtonPressed(MouseButton.Left) && !Hit(map.GetViewport().GetMousePosition()))
        {
            Close();
            return;
        }
        preview.Show(map.Drawings, pen, brush.ScreenMaterial,
            center + new Vector2(hit.Size.X / 2, 0), slider.GetRect(), Factor);
    }

    private void Enter()
    {
        try
        {
            hover = true;
            hit.QueueRedraw();
            if (slider.Visible || !map.IsOpen) return;
            // Reuse the native hover panel. Local text requires no replacement
            // of entries in the game's localization tables.
            object tip = default(HoverTip);
            typeof(HoverTip).GetProperty(nameof(HoverTip.Title))!.SetValue(tip, "笔刷粗细");
            typeof(HoverTip).GetProperty(nameof(HoverTip.Description))!.SetValue(tip,
                "点击展开，向左拖细，向右拖粗。再次点击收起。");
            NHoverTipSet.CreateAndShow(hit, (IHoverTip)tip)?.SetGlobalPosition(bar.GlobalPosition + new Vector2(10, -132));
            tipShown = true;
        }
        catch (Exception error) { fail(error); }
    }

    private void RemoveTip()
    {
        if (tipShown && IsInstanceValid(hit)) NHoverTipSet.Remove(hit);
        tipShown = false;
    }

    private void Leave()
    {
        try { hover = false; hit.QueueRedraw(); RemoveTip(); }
        catch (Exception error) { fail(error); }
    }

    private void OnButton(InputEvent input)
    {
        try
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } ||
                !map.IsOpen || map.IsTraveling || !ActiveScreenContext.Instance.IsCurrent(map)) return;
            hit.AcceptEvent();
            SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
            if (slider.Visible) { Close(); return; }
            RemoveTip();
            brush.PreviewVisible = true;
            slider.Show();
            hit.QueueRedraw();
            Update();
        }
        catch (Exception error) { fail(error); }
    }

    private void OnSlider(InputEvent input)
    {
        try
        {
            if (!slider.Visible) return;
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
            {
                dragging = b.Pressed;
                SetWidth(b.Position.X);
            }
            else if (dragging && input is InputEventMouseMotion motion)
                SetWidth(motion.Position.X);
            else return;
            slider.AcceptEvent();
        }
        catch (Exception error) { fail(error); }
    }

    private void SetWidth(float x)
    {
        value = WidthScale.Position((x - Inset) / Track);
        slider.QueueRedraw();
    }

    private void DrawIcon()
    {
        try
        {
            bool active = hover || slider.Visible;
            var ink = active ? new Color("ffe57d") : new Color("ffffff80");
            var scale = hit.Size.Y / 60 * (hover ? 1.12f : 1);
            hit.DrawSetTransform(hit.Size * .5f, 0, Vector2.One * scale);
            // Three tapering nib marks, with a progressively wider cut.
            for (int i = 0; i < 3; i++)
            {
                float y = -12 + 11 * i, w = 1.1f + i * 1.35f;
                Vector2[] shape = [new(-18,y+2), new(-13,y-w), new(16,y-w-1),
                    new(18,y-w), new(14,y+w-1), new(-15,y+w+1)];
                hit.DrawColoredPolygon(shape, ink);
                hit.DrawPolyline([..shape, shape[0]], ink, .75f, true);
            }
        }
        catch (Exception error) { fail(error); }
    }

    private void DrawSlider()
    {
        try
        {
            float w = slider.Size.X, h = slider.Size.Y;
            Vector2[] plate = [new(0,8), new(8,0), new(w-8,0), new(w,8), new(w,h-8),
                new(w-8,h), new(w/2+7,h), new(w/2,h+7), new(w/2-7,h), new(8,h), new(0,h-8)];
            slider.DrawColoredPolygon(plate, new Color("10141cf5"));
            slider.DrawPolyline([..plate, plate[0]], new Color("96866a"), 1.6f, true);
            var gold = new Color("ffda83");
            var ivory = new Color("efe2c3");
            var tip = new Vector2(Inset + value * Track, 25);
            slider.DrawColoredPolygon([new(Inset,24), new(w-Inset,19), new(w-Inset,31), new(Inset,26)], ivory);
            slider.DrawCircle(new(w-Inset,25), 6, ivory, true, -1, true);
            slider.DrawCircle(new(Inset,25), 1.6f, ivory, true, -1, true);
            for (int i = 0; i <= 4; i++)
            {
                float x = Inset + Track * i / 4;
                slider.DrawLine(new(x,36), new(x,i == 1 ? 45 : 41), i == 1 ? gold : new Color("ab9c83"), 2, true);
            }
            slider.DrawCircle(tip, 11, new Color("090e19"), true, -1, true);
            slider.DrawArc(tip, 9, 0, Mathf.Tau, 36, gold, 2, true);
            slider.DrawCircle(tip, dragging ? 6 : 4, gold, true, -1, true);
        }
        catch (Exception error) { fail(error); }
    }

    public void Close()
    {
        RemoveTip();
        if (!brush.PreviewVisible && !dragging) return;
        dragging = brush.PreviewVisible = false;
        if (IsInstanceValid(slider)) slider.Hide();
        if (IsInstanceValid(hit)) hit.QueueRedraw();
        preview.Hide();
    }

    public void Dispose()
    {
        Close();
        if (mounted && IsInstanceValid(hit))
        {
            hit.Draw -= DrawIcon;
            hit.MouseEntered -= Enter;
            hit.MouseExited -= Leave;
            hit.GuiInput -= OnButton;
        }
        if (mounted && IsInstanceValid(slider))
        {
            slider.GuiInput -= OnSlider;
            slider.Draw -= DrawSlider;
        }
        preview.Dispose();
        if (IsInstanceValid(hit)) { hit.Hide(); hit.QueueFree(); }
        if (IsInstanceValid(slider)) slider.QueueFree();
        if (IsInstanceValid(bar) && originalWidth > 0 && Mathf.IsEqualApprox(bar.Size.X, expandedWidth))
            bar.Size = new(originalWidth, bar.Size.Y);
    }
}
