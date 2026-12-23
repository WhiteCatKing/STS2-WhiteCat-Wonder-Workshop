using Godot;
using OppressiveCombatUI.Modules.MapUI;
using System;


public partial class Demo : Node2D
{
    private HandPair rig = null!;
    private bool automatic, capture, closeUp;
    private int frame;
    private string directory = "";
    private float error, elapsed;

    public override void _Ready()
    {
        rig = new HandPair();
        AddChild(rig.Root);
        var args = OS.GetCmdlineUserArgs();
        closeUp = Array.IndexOf(args, "gears") >= 0;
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
        if (e.Keycode == Key.G) closeUp = !closeUp;
        if (e.Keycode == Key.Tab) { automatic = !automatic; frame = 0; elapsed = 0; rig.Reset(); }
    }
    public override void _Draw()
    {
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
        var pos = GetViewport().GetMousePosition();
        float? lift = Input.IsKeyPressed(Key.Space) ? 1 : null;
        bool down = QuillMotion.Pressing(Input.IsMouseButtonPressed(MouseButton.Left), Input.IsMouseButtonPressed(MouseButton.Right));
        bool middle = Input.IsMouseButtonPressed(MouseButton.Middle);
        if (closeUp)
        {
            // Inspect the gear train at a fixed scale without changing the game camera.
            pos = size * .5f;
            middle = false;
            if (capture) { down = false; lift = 0; delta = 1d / 60; }
        }
        else if (automatic)
        {
            float t = capture ? frame / 60f : elapsed;
            elapsed = (elapsed + (float)delta) % 10;
            float S(float a, float b) => Mathf.SmoothStep(a, b, t);
            pos = size * new Vector2(.39f + .18f * S(1.6f, 2.4f) - .12f * S(2.6f, 3.2f)
                + .41f * S(5.6f, 6.5f) - .47f * S(7.3f, 8.65f),
                .34f + .2f * S(1.6f, 2.4f) - .2f * S(2.6f, 3.2f)
                - .21f * S(5.6f, 6.5f) + .21f * S(7.3f, 8.65f));
            middle = t >= .8f && t < 2.6f || t >= 3.5f && t < 3.65f ||
                t >= 3.74f && t < 4.85f || t >= 5.7f && t < 7.65f;
            down = t >= .26f && t < .46f || t >= 8.8f && t < 9.14f;
            if (capture) delta = 1.0 / 60;
        }
        float zoom = closeUp ? 6f : 1f;
        var center = size * .5f + new Vector2(312, 43) * (size.Y / 1080f);
        rig.Root.Transform = new Transform2D(Vector2.Right * zoom, Vector2.Down * zoom,
            closeUp ? size * .5f - center * zoom : Vector2.Zero);
        var points = rig.Update(bounds, pos, delta, down || middle, middle, lift);
        if (points.Quill is Vector2 q) error = Math.Max(error, rig.Nib.DistanceTo(rig.Root.ToGlobal(q)));
        if (points.Eraser is Vector2 e) error = Math.Max(error, rig.Corner.DistanceTo(rig.Root.ToGlobal(e)));
        if (!capture && error > .01f) GD.PushWarning($"Max anchor error: {error} px");
        frame++;
        QueueRedraw();
    }
}
