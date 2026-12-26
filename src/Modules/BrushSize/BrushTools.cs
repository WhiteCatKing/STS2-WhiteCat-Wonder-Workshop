using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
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
        Size = new(Track + 2 * Inset, 54), Visible = false, ZIndex = 5
    };
    private readonly Button stars = new()
    {
        Name = "OCU_StarSwitch", Size = new(Track + 2 * Inset, 40), ZIndex = 5, Visible = false,
        Text = "星空笔刷是否开启", Alignment = HorizontalAlignment.Left, ToggleMode = true,
        FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Stop
    };
    private readonly BrushPreview preview = new();
    private HBoxContainer? row;
    public bool Shared { get; } = RunManager.Instance.NetService is NetHostGameService or NetClientGameService;
    private static readonly LocalOption<float> PositionPreference = new("BrushSize", "slider", 0);
    private float value = PositionPreference.Value is >= 0 and <= 1 ? PositionPreference.Value : 0;
    private bool hover, dragging, mounted, tipShown;
    private float originalWidth, expandedWidth;
    public NMapScreen Map => map;
    public string PenPath => pen.ResourcePath;
    public float Factor => WidthScale.At(value);
    public float InkDiameter { get; private set; }

    public void Mount()
    {
        row = clear.GetParent() as HBoxContainer ?? throw new InvalidOperationException("地图工具栏布局已变更");
        if (row.GetChildCount() != 3 || row.GetChild(2) != clear || bar.ClipContents ||
            row.GetParent() != bar || !IsInstanceValid(pen))
            throw new InvalidOperationException("绘图工具栏已被接管");
        if (Shared)
        {
            var template = pen.Instantiate<Line2D>();
            try { InkDiameter = template.Width * 2 * BrushPresentation.SolidWidth; }
            finally { template.Free(); }
        }
        originalWidth = bar.Size.X;
        float side = clear.Size.Y;
        hit.CustomMinimumSize = Vector2.One * side;
        expandedWidth = originalWidth + side + row.GetThemeConstant("separation");
        bar.Size = new(expandedWidth, bar.Size.Y);
        row.AddChild(hit);
        bar.AddChild(slider);
        bar.AddChild(stars);
        stars.AddThemeFontOverride("font", map.GetNode<Control>("MapLegend/Header").GetThemeFont("font"));
        stars.AddThemeFontSizeOverride("font_size", 21);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed" })
        {
            bool hot = state is "hover" or "hover_pressed";
            stars.AddThemeColorOverride(state == "normal" ? "font_color" : $"font_{state}_color",
                new Color(hot ? "ffe5a8" : "efe2c3"));
            var style = new StyleBoxFlat
            {
                ContentMarginLeft = 17, ContentMarginRight = 50,
                BgColor = new Color(hot ? "283649" : "10141cf5"),
                BorderColor = new Color(hot ? "ffda83" : "96866a")
            };
            style.SetBorderWidthAll(2);
            style.SetCornerRadiusAll(7);
            stars.AddThemeStyleboxOverride(state, style);
        }
        stars.Draw += DrawCheckbox;
        stars.Pressed += SwitchStars;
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
        return Inside(hit, point) || Inside(slider, point) || Inside(stars, point);
    }

    public void Update()
    {
        if (!IsInstanceValid(stars) || stars.GetParent() != bar || !IsInstanceValid(hit) || !IsInstanceValid(slider) || !IsInstanceValid(row) ||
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
        stars.Position = new(center.X - stars.Size.X / 2, slider.Position.Y - stars.Size.Y - 6);
        stars.Visible = brush.ScreenMaterial != null;
        if (!dragging && Input.IsMouseButtonPressed(MouseButton.Left) && !Hit(map.GetViewport().GetMousePosition()))
        {
            Close();
            return;
        }
        preview.Show(map.Drawings, pen, brush.ActiveMaterial,
            center + new Vector2(hit.Size.X / 2, 0), Factor, Shared);
    }

    private void SwitchStars()
    {
        try
        {
            if (!map.IsOpen || map.IsTraveling || !ActiveScreenContext.Instance.IsCurrent(map) ||
                brush.ScreenMaterial == null || !slider.Visible) return;
            brush.StarsEnabled = stars.ButtonPressed;
            SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
        }
        catch (Exception error) { fail(error); }
    }

    private void DrawCheckbox()
    {
        try
        {
            var center = new Vector2(stars.Size.X - 28, stars.Size.Y * .5f);
            var box = new Rect2(center - Vector2.One * 11, Vector2.One * 22);
            var gold = new Color("ffda83");
            stars.DrawRect(box, new Color("090e19"));
            stars.DrawRect(box, stars.ButtonPressed || stars.IsHovered() ? gold : new Color("c4b48f"), false, 2);
            if (stars.ButtonPressed)
                stars.DrawPolyline([center + new Vector2(-7, 0), center + new Vector2(-2, 5),
                    center + new Vector2(7, -6)], gold, 3, true);
        }
        catch (Exception error) { fail(error); }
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
                "左键展开或收起。从原版笔宽向右加粗，最大 6 倍。右键复位。");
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
            if (input is not InputEventMouseButton { Pressed: true } press ||
                press.ButtonIndex is not (MouseButton.Left or MouseButton.Right) ||
                !map.IsOpen || map.IsTraveling || !ActiveScreenContext.Instance.IsCurrent(map)) return;
            hit.AcceptEvent();
            SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
            if (press.ButtonIndex == MouseButton.Right)
            {
                dragging = false;
                SetWidth(Inset);
                return;
            }
            if (slider.Visible) { Close(); return; }
            stars.SetPressedNoSignal(brush.StarsEnabled);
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
        float t = (x - Inset) / Track;
        value = Math.Clamp(t, 0f, 1f);
        if (!dragging) PositionPreference.Value = value;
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
                bool reset = i == 0;
                slider.DrawLine(new(x,36), new(x,reset ? 45 : 41), reset ? gold : new Color("ab9c83"), 2, true);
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
        if (dragging) PositionPreference.Value = value;
        dragging = brush.PreviewVisible = false;
        if (IsInstanceValid(slider)) slider.Hide();
        if (IsInstanceValid(stars)) stars.Hide();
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
        if (IsInstanceValid(stars))
        {
            stars.Draw -= DrawCheckbox;
            stars.Pressed -= SwitchStars;
            stars.QueueFree();
        }
        preview.Dispose();
        if (IsInstanceValid(hit)) { hit.Hide(); hit.QueueFree(); }
        if (IsInstanceValid(slider)) slider.QueueFree();
        if (IsInstanceValid(bar) && originalWidth > 0 && Mathf.IsEqualApprox(bar.Size.X, expandedWidth))
            bar.Size = new(originalWidth, bar.Size.Y);
    }
}
