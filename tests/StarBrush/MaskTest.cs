using Godot;
using OppressiveCombatUI.Modules.StarBrush;

public partial class MaskTest : Node
{
    public override void _Ready()
    {
        try
        {
            Verify();
            GD.Print("StarBrush OK: 4 aspect ratios, 3 zooms, 91 angles, visibility, conflict and cleanup.");
            GetTree().Quit();
        }
        catch (Exception e) { GD.PrintErr(e); GetTree().Quit(1); }
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    void Verify()
    {
        var sky = new SubViewport { Disable3D = true };
        var paper = new Control { Position = new(-430, 772), PivotOffset = new(960, 600) };
        var player = new Control();
        var ink = new SubViewport { Name = "DrawViewport" };
        var source = new TextureRect
        {
            Texture = ink.GetTexture(), VisibilityLayer = 7, Modulate = Colors.Magenta,
            Position = new(22, -75), Size = new(1920, 3240), Scale = new(.85f, .85f),
            PivotOffset = new(960, 1620), MouseFilter = Control.MouseFilterEnum.Ignore
        };
        AddChild(sky);
        AddChild(paper);
        paper.AddChild(player);
        player.AddChild(ink);
        ink.AddChild(new Line2D());
        player.AddChild(source);
        using var mask = new InkMask(source, ink);
        mask.Mount(sky.GetTexture());
        var aperture = player.GetNode<TextureRect>("OCU_StarMask");
        var field = aperture.GetChild<Sprite2D>(0);
        Check(source.VisibilityLayer == 0 && mask.StillNeeded(paper), "mount");
        Check(aperture.MouseFilter == Control.MouseFilterEnum.Ignore && aperture.Modulate == Colors.White, "tint/input");
        foreach (var size in new Vector2I[] { new(1024, 768), new(1920, 1080), new(3440, 1440), new(720, 1280) })
        {
            sky.Size = size;
            foreach (var zoom in new[] { .47f, .75f, 1f })
            for (int i = 0; i <= 90; i++)
            {
                paper.Position = new Vector2(305 - 9 * i, -473 + i);
                paper.RotationDegrees = i;
                paper.Scale = Vector2.One * zoom;
                mask.Align(Transform2D.Identity);
                var a = aperture.GetGlobalTransformWithCanvas();
                var s = source.GetGlobalTransformWithCanvas();
                var f = field.GetGlobalTransformWithCanvas();
                Check((a * source.Size).DistanceTo(s * source.Size) < .01f, "paper alignment");
                Check(f.Origin.Length() < .01f && (f * (Vector2)size).DistanceTo(size) < .01f &&
                    Math.Abs(f.Rotation) < .0001f, "screen alignment");
            }
        }
        source.Visible = false;
        Check(!mask.StillNeeded(paper), "hidden ink");
        mask.Dispose();
        Check(!source.Visible && source.VisibilityLayer == 7 && source.Modulate == Colors.Magenta, "restore");
        // Use a fresh player container to avoid waiting for queued frees.
        var other = new Control();
        paper.AddChild(other);
        ink.Reparent(other);
        source.Reparent(other);
        source.Visible = true;
        using var second = new InkMask(source, ink);
        second.Mount(sky.GetTexture());
        source.VisibilityLayer = 3;
        bool conflict = false;
        try { second.StillNeeded(paper); }
        catch (InvalidOperationException) { conflict = true; }
        second.Dispose();
        Check(conflict && source.VisibilityLayer == 3, "foreign layer");
    }
}
