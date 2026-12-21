using Godot;
using OppressiveCombatUI.Modules.MapUI;
using System;


public partial class Demo : Node2D
{
    private QuillRig rig = null!;
    private QuillMotion motion = new();
    private bool automatic, capture;
    private int frame;
    private string directory = "";
    private float error, elapsed;

    public override void _Ready()
    {
        rig = new QuillRig();
        AddChild(rig.Root);
        var args = OS.GetCmdlineUserArgs();
        if (args.Length > 0) { capture = automatic = true; directory = args[0]; }
        if (!DisplayServer.GetName().Equals("headless")) Input.MouseMode = Input.MouseModeEnum.Hidden;
        if (capture) RenderingServer.FramePostDraw += Save;
    }
    public override void _ExitTree()
    {
        if (capture) RenderingServer.FramePostDraw -= Save;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } e) return;
        if (e.Keycode == Key.Escape) GetTree().Quit();
        if (e.Keycode == Key.Tab) { automatic = !automatic; frame = 0; elapsed = 0; motion = new(); }
    }
    public override void _Draw()
    {
        // Original parchment test board, with a dark cross at the actual hotspot.
        var s = GetViewportRect().Size;
        float k = s.Y / 1080;
        for (int y = 0; y < s.Y; y += 3)
        {
            float t = y / s.Y;
            DrawRect(new Rect2(0, y, s.X, 3), new Color("ddb98d").Lerp(new Color("ae7767"), t * .85f));
        }
        for (int i = 0; i < 2200; i++)
        {
            var p = new Vector2((i * 1013.35f) % s.X, (i * 407.17f) % s.Y);
            DrawLine(p, p + new Vector2(k * (i % 7 + 1), 0), new Color(.25f, .13f, .1f, .055f), 1);
        }
        foreach (int inset in new[] { 26, 33 })
            DrawRect(new Rect2(k * inset, k * inset, s.X - k * 2 * inset, s.Y - k * 2 * inset), new Color("86544e"), false, 1.3f * k);
        Vector2 center = rig.Root.Position;
        var col = new Color("502c37");
        DrawArc(center, 20 * k, 0, Mathf.Tau, 48, col, 2 * k, true);
        for (int i = 0; i < 4; i++)
        {
            Vector2 v = Vector2.Right.Rotated(Mathf.Pi * .5f * i);
            DrawLine(center + v * 13 * k, center + v * 31 * k, col, 1.9f * k, true);
        }
        DrawCircle(center, 2.4f * k, col);
    }
    private void Save()
    {
        if (frame == 0 || frame > 600) return;
        using var img = GetViewport().GetTexture().GetImage();
        var file = System.IO.Path.Combine(directory, $"{frame - 1:D4}.png");
        if (img.SavePng(file) != Error.Ok) throw new Exception("capture failed");
        if (frame >= 600) { GD.Print($"Captured {frame} frames. Max anchor error: {error} px"); GetTree().Quit(); }
    }
    public override void _Process(double delta)
    {
        var bounds = GetViewportRect();
        var size = bounds.Size;
        if (size.X < 1 || size.Y < 1) return;
        float k = size.Y / 1080;
        var pos = GetViewport().GetMousePosition();
        float? lift = Input.IsKeyPressed(Key.Space) ? 1 : null;
        bool down = QuillMotion.Pressing(Input.IsMouseButtonPressed(MouseButton.Left), Input.IsMouseButtonPressed(MouseButton.Right));
        if (automatic)
        {
            float t = capture ? frame / 60f : elapsed;
            elapsed = (elapsed + (float)delta) % 10;
            float S(float a, float b) => Mathf.SmoothStep(a, b, t);
            float zoom = 1 - S(4.0f, 4.95f) + S(9.05f, 10);
            pos = size * new Vector2(.285f - .145f * zoom, .29f + .09f * zoom);
            lift = t < 4.1f ? S(1.1f, 1.6f) - S(2.0f, 2.5f) : null;
            pos += size * (new Vector2(.295f, .12f) * S(4.2f, 5.14f) + new Vector2(-.31f, -.41f) * S(5.35f, 6.25f)
                + new Vector2(.19f, 0) * S(7.28f, 7.81f) + new Vector2(-.175f, .29f) * S(8.12f, 9));
            // Slide along the top, pass the upper-left corner and come back.
            if (t >= 6.25f && t <= 7.8f)
            {
                pos.Y = -.44f * size.Y * (S(6.32f, 6.6f) - S(7.3f, 7.8f));
                pos.X -= size.X * .34f * (S(6.35f, 6.94f) - S(7.02f, 7.67f));
            }
            k *= 1 + 1.12f * zoom;
            down = QuillMotion.Pressing(t >= .42f && t < .8f || t >= 6.61f && t < 6.91f,
                t >= 2.87f && t < 3.44f || t >= 5.08f && t < 5.21f);
            if (capture) delta = 1.0 / 60;
        }
        var (tip, pose) = motion.Track(bounds, pos, k, delta, down, lift);
        rig.Apply(tip, k, pose);
        if (!bounds.HasPoint(tip)) throw new InvalidOperationException("Nib outside viewport");
        error = Math.Max(error, (rig.Tip - tip).Length());
        if (!capture && error > .01f) GD.PushWarning($"Max anchor error: {error} px");
        frame++;
        QueueRedraw();
    }
}
