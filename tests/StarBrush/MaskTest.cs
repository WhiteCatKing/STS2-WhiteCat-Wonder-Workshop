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

    static PackedScene Template(string path, float width)
    {
        var scene = new PackedScene();
        var line = new Line2D { Width = width };
        Check(scene.Pack(line) == Error.Ok, "pack");
        line.Free();
        scene.TakeOverPath(path);
        return scene;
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
        using var pen = Template("res://pen.tscn", 4);
        using var rubber = Template("res://eraser.tscn", 18);
        var styled = pen.Instantiate<Line2D>();
        styled.DefaultColor = Colors.Orange;
        styled.Width = 10;
        styled.Material = new CanvasItemMaterial();
        styled.Points = [new(16, 38), new(21, 45)];
        ink.AddChild(styled);
        var glitter = new Node2D { Name = "SkinEffects" };
        source.AddChild(glitter);
        glitter.AddChild(new Sprite2D());
        player.AddChild(source);
        using var mask = new InkMask(source, ink, pen, rubber);
        using var material = ScreenInk.Create(sky.GetTexture());
        mask.Mount(material);
        const VisualShader.Type fragment = VisualShader.Type.Fragment;
        var graph = (VisualShader)material.Shader;
        Check(graph.GetNode(fragment, 2) is VisualShaderNodeInput { InputName: "screen_uv" }
            && graph.GetNode(fragment, 3) is VisualShaderNodeTexture stars && stars.Texture == sky.GetTexture()
            && graph.IsNodeConnection(fragment, 2, 0, 3, 0)
            && graph.IsNodeConnection(fragment, 3, 0, 0, 0), "screen-space colour");
        Check(graph.GetNode(fragment, 4) is VisualShaderNodeTexture
                { Source: VisualShaderNodeTexture.SourceEnum.Source2DTexture }
            && graph.IsNodeConnection(fragment, 4, 0, 5, 0)
            && graph.IsNodeConnection(fragment, 5, 3, 6, 0)
            && graph.GetNode(fragment, 6) is VisualShaderNodeFloatOp
                { Operator: VisualShaderNodeFloatOp.OperatorEnum.Mul } opacity
            && Mathf.IsEqualApprox(opacity.GetInputPortDefaultValue(1).AsSingle(), 255f / 254f)
            && graph.IsNodeConnection(fragment, 6, 0, 7, 0)
            && graph.GetNode(fragment, 7) is VisualShaderNodeClamp
            && graph.IsNodeConnection(fragment, 7, 0, 0, 1), "paper-space alpha");
        var aperture = player.GetNode<TextureRect>("OCU_StarMask");
        Check(aperture.Material == material, "material");
        var surface = aperture.GetNode<SubViewport>("OCU_StrokeCoverage");
        mask.Align();
        var clean = surface.GetChild<Line2D>(0);
        Check(clean.Width == 4 && clean.Material == null && clean.DefaultColor == Colors.White, "skin removed");
        Check(clean.Points.SequenceEqual(styled.Points), "points");
        styled.AddPoint(new(34, 91));
        mask.Align();
        Check(clean.Points.SequenceEqual(styled.Points), "live stroke");
        var erase = rubber.Instantiate<Line2D>();
        ink.AddChild(erase);
        ink.AddChild(pen.Instantiate<Line2D>());
        mask.Align();
        Check(surface.GetChildCount() == 3 && surface.GetChild<Line2D>(1).Width == 18 &&
            surface.GetChild<Line2D>(2).Width == 4, "erase then redraw");
        Check(styled.Width == 10 && styled.DefaultColor == Colors.Orange && styled.Material != null &&
            glitter.GetParent() == source, "original skin intact");
        source.Texture = null;
        source.AddChild(new Node2D());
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
                mask.Align();
                var a = aperture.GetGlobalTransformWithCanvas();
                var s = source.GetGlobalTransformWithCanvas();
                Check((a * source.Size).DistanceTo(s * source.Size) < .01f, "paper alignment");
                Check(aperture.Material == material, "shared field");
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
        using var second = new InkMask(source, ink, pen, rubber);
        second.Mount(material);
        source.VisibilityLayer = 3;
        bool conflict = false;
        try { second.StillNeeded(paper); }
        catch (InvalidOperationException) { conflict = true; }
        second.Dispose();
        Check(conflict && source.VisibilityLayer == 3, "foreign layer");
    }
}
