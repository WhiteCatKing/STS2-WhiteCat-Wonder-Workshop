using Godot;

namespace OppressiveCombatUI.Modules.MapRotation;

internal sealed class FlipButton : IDisposable
{
    private readonly Control legend;
    private readonly StyleBoxFlat face = new()
    {
        BorderColor = new Color("50211f"), ShadowColor = new Color("1f19265c"),
        ShadowOffset = new Vector2(0, 3), ShadowSize = 3
    };
    private readonly Label text;
    private readonly Action clicked;
    private float glow;
    internal Button Hit { get; }

    internal FlipButton(Control legend, Action clicked)
    {
        this.legend = legend;
        this.clicked = clicked;
        Hit = new Button
        {
            Name = "OCU_FlipMap", FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Stop, ZIndex = 2, ClipText = true,
            ButtonMask = MouseButtonMask.Left
        };
        face.SetCornerRadiusAll(9);
        face.SetBorderWidthAll(2);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            Hit.AddThemeStyleboxOverride(state, face);
        text = new Label
        {
            Text = "翻转\n地图", MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        text.AddThemeFontOverride("font", legend.GetNode<Control>("Header").GetThemeFont("font"));
        text.AddThemeFontSizeOverride("font_size", 29);
        text.AddThemeConstantOverride("line_spacing", -3);
        text.AddThemeColorOverride("font_outline_color", new Color("421413"));
        text.AddThemeConstantOverride("outline_size", 3);
        Hit.AddChild(text);
        text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Hit.Pressed += clicked;
        Update(0);
        legend.AddChild(Hit);
    }

    internal void Update(float dt)
    {
        if (Hit.GetParent() != null && Hit.GetParent() != legend)
            throw new InvalidOperationException("地图翻转按钮已被移动");
        // Red square in the reference, relative to the original legend.
        var size = new Vector2(92, 92);
        var pos = legend.Size - new Vector2(145, 156);
        if (Hit.Size != size) Hit.Size = size;
        if (Hit.Position != pos) Hit.Position = pos;
        if (Hit.PivotOffset != size / 2) Hit.PivotOffset = size / 2;
        float next = Mathf.MoveToward(glow, Hit.IsHovered() ? 1 : 0, dt * 10);
        if (next == glow && dt != 0 && !Hit.ButtonPressed && Mathf.IsEqualApprox(Hit.Scale.X, 1 + glow * .065f)) return;
        glow = next;
        face.BgColor = new Color("a72f24").Lerp(new Color("ffc74d"), glow);
        face.BorderColor = new Color("64241c").Lerp(new Color("945414"), glow);
        text.AddThemeColorOverride("font_color", new Color("fff3da").Lerp(new Color("4a260d"), glow));
        text.AddThemeConstantOverride("outline_size", glow > .55f ? 0 : 3);
        Hit.Scale = Vector2.One * (Hit.ButtonPressed ? .96f : 1 + glow * .065f);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(Hit))
        {
            Hit.Pressed -= clicked;
            Hit.Visible = false;
            Hit.QueueFree();
        }
        face.Dispose();
    }
}
