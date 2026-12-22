using Godot;
using MegaCrit.Sts2.Core.Commands;

namespace OppressiveCombatUI.Modules.MapRotation;

// Local coordinates in the free column above FlipButton. Keep the full
// width of the thumb clickable, even though the rail itself is narrow.
internal sealed class ZoomControl : IDisposable
{
    private enum Part { None, Rail, Plus, Minus }
    private const float Top = 20, Bottom = 164, Step = .01f;
    private static readonly Color Ink = new("233f50"), Rim = new("527789"),
        Gold = new("e4b963"), Light = new("ffeda9");
    private readonly Control root, legend;
    private readonly Action<float, bool> change;
    private readonly Action<Exception> fail;
    private Part hover, held;
    private float minimum, zoom, grab;

    internal ZoomControl(Control legend, float minimum, float zoom, Action<float, bool> change, Action<Exception> fail)
    {
        this.legend = legend;
        this.minimum = minimum;
        this.zoom = zoom;
        this.change = change;
        this.fail = fail;
        root = new Control
        {
            Name = "OCU_MapZoom", Size = new(92, 184), Position = legend.Size - new Vector2(145, 347),
            ZIndex = 2, MouseFilter = Control.MouseFilterEnum.Stop,
            MouseForcePassScrollEvents = false
        };
        var label = new Label
        {
            Text = "调\n节\n视\n距", Position = new(48, 40), Size = new(40, 104),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontOverride("font", legend.GetNode<Control>("Header").GetThemeFont("font"));
        label.AddThemeFontSizeOverride("font_size", 21);
        label.AddThemeConstantOverride("line_spacing", -8);
        label.AddThemeColorOverride("font_color", Ink);
        root.AddChild(label);
        root.Draw += Draw;
        root.GuiInput += InputEvent;
        root.MouseExited += Exit;
        legend.AddChild(root);
    }

    internal bool Contains(Vector2 screen) => root.IsVisibleInTree() &&
        new Rect2(Vector2.Zero, root.Size).HasPoint(root.GetGlobalTransformWithCanvas().AffineInverse() * screen);

    internal void Update(float min, float value)
    {
        if (root.GetParent() != legend) throw new InvalidOperationException("视距控件已被移动");
        var position = legend.Size - new Vector2(145, 347);
        if (root.Position != position) root.Position = position;
        if (held != Part.None && (!root.IsVisibleInTree() || !root.GetWindow().HasFocus())) Cancel();
        if (minimum == min && zoom == value) return;
        minimum = min;
        zoom = value;
        root.QueueRedraw();
    }

    internal void Cancel()
    {
        held = hover = Part.None;
        root.QueueRedraw();
    }

    private float Thumb => minimum == 1 ? Top : Mathf.Lerp(Top, Bottom, (1 - zoom) / (1 - minimum));

    private Part Hit(Vector2 p)
    {
        if (!new Rect2(Vector2.Zero, root.Size).HasPoint(p)) return Part.None;
        if (p.X < 45) return Part.Rail;
        return p.Y < 41 ? Part.Plus : p.Y > 143 ? Part.Minus : Part.None;
    }

    private void Exit()
    {
        hover = Part.None;
        root.QueueRedraw();
    }

    private void Set(float value, bool commit)
    {
        zoom = Math.Clamp(value, minimum, 1);
        change(zoom, commit);
        root.QueueRedraw();
    }

    private void Slide(float y, bool commit)
    {
        float t = Math.Clamp((y - grab - Top) / (Bottom - Top), 0, 1);
        Set(t == 1 ? minimum : Mathf.Lerp(1, minimum, t), commit);
    }

    private void InputEvent(InputEvent e)
    {
        try
        {
            if (e is not InputEventMouse mouse) return;
            var pos = mouse.Position;
            var part = Hit(pos);
            if (part != hover) { hover = part; root.QueueRedraw(); }
            if (mouse is InputEventMouseMotion && held == Part.Rail)
                Slide(pos.Y, false);
            if (mouse is not InputEventMouseButton { ButtonIndex: MouseButton.Left } b) return;
            if (b.Pressed)
            {
                held = part;
                if (held == Part.Rail)
                {
                    grab = Math.Abs(pos.Y - Thumb) < 13 ? pos.Y - Thumb : 0;
                    Slide(pos.Y, false);
                }
            }
            else
            {
                if (held == Part.Rail) Slide(pos.Y, true);
                else if (held == part && part is Part.Plus or Part.Minus)
                {
                    SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
                    Set(zoom + (part == Part.Plus ? Step : -Step), true);
                }
                held = Part.None;
            }
            root.QueueRedraw();
        }
        catch (Exception e1) { fail(e1); }
    }

    private void Draw()
    {
        try
        {
            float y = Thumb;
            for (int i = 0; i <= 12; i++)
            {
                float tick = Top + (Bottom - Top) * i / 12;
                float half = i % 3 == 0 ? 16 : 11;
                root.DrawLine(new(20 - half, tick), new(20 + half, tick), Rim, 1.6f, true);
            }
            root.DrawLine(new(20, Top), new(20, Bottom), Ink, 9, true);
            root.DrawLine(new(20, Top), new(20, Bottom), Rim, 5, true);
            if (y < Bottom) root.DrawLine(new(20, y), new(20, Bottom), Gold, 3, true);
            foreach (float edge in new[] { Top, Bottom })
            {
                root.DrawCircle(new(20, edge), 5, Ink, true, -1, true);
                root.DrawCircle(new(20, edge), 2, Gold, true, -1, true);
            }
            var h = new Vector2(20, y);
            float radius = held == Part.Rail || hover == Part.Rail ? 15 : 13;
            root.DrawCircle(h + Vector2.Down * 2, radius + 1, new Color("20374770"), true, -1, true);
            root.DrawCircle(h, radius + 1, Ink, true, -1, true);
            root.DrawCircle(h, radius - 1, radius > 13 ? Light : Gold, true, -1, true);
            root.DrawCircle(h, radius - 4, Ink, true, -1, true);
            root.DrawColoredPolygon([h + Vector2.Up * 6, h + Vector2.Right * 4,
                h + Vector2.Down * 6, h + Vector2.Left * 4], Light);
            DrawStep(Part.Plus, Top);
            DrawStep(Part.Minus, Bottom);
        }
        catch (Exception e) { fail(e); }
    }

    private void DrawStep(Part part, float y)
    {
        var c = new Vector2(68, y);
        bool hot = hover == part;
        float radius = held == part ? 15 : hot ? 19 : 17;
        root.DrawCircle(c + Vector2.Down * 2, radius, Rim, true, -1, true);
        root.DrawCircle(c, radius, Ink, true, -1, true);
        root.DrawCircle(c, radius - 2, hot ? Light : Gold, true, -1, true);
        root.DrawCircle(c, radius - 4, hot ? Gold : Ink, true, -1, true);
        var color = hot ? Ink : Light;
        root.DrawLine(c - Vector2.Right * 7, c + Vector2.Right * 7, color, 3, true);
        if (part == Part.Plus) root.DrawLine(c - Vector2.Down * 7, c + Vector2.Down * 7, color, 3, true);
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(root)) return;
        root.Draw -= Draw;
        root.GuiInput -= InputEvent;
        root.MouseExited -= Exit;
        root.Visible = false;
        root.QueueFree();
    }
}
