using Godot;
using OppressiveCombatUI.Modules.BrushSize;
using OppressiveCombatUI.Core;
using OppressiveCombatUI.Modules.StarBrush;

public partial class MaskTest : Node
{
    public override void _Ready()
    {
        try
        {
            Check(WidthScale.At(-1) == 1 && WidthScale.At(0) == 1 &&
                WidthScale.At(.5f) == 2.71875f && WidthScale.At(1) == 6 &&
                WidthScale.At(2) == 6, "shared slider endpoints and midpoint");
            float prev = 0;
            for (int i = 0; i <= 1000; i++)
            {
                float next = WidthScale.At(i / 1000f);
                Check(next >= prev, "width is monotone");
                prev = next;
            }
            VerifyWideStroke();
            VerifyTrailTips();
            VerifyPeers();
            if (OperatingSystem.IsWindows()) VerifyLocalPeers();
            Verify();
            GD.Print("StarBrush + BrushSize OK: per-author switching, dots, solid caps, trail, erasing, 4 aspect ratios, 3 zooms, 91 angles, visibility, conflict and cleanup.");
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

    private static void VerifyTrailTips()
    {
        foreach (float factor in new[] { 1.5f, 2.71875f, 4f, 6f })
        foreach (int angle in new[] { 0, 21, 45, 90, 143, 222 })
        {
            Vector2 origin = new(300, 400);
            Vector2 dir = Vector2.Right.Rotated(Mathf.DegToRad(angle));
            var stroke = new WideStroke(origin, 4.4f, factor, 0);
            var points = new List<Vector2> { origin };
            for (int i = 1; i <= 6; i++)
            {
                var p = origin + dir * 8 * i;
                points.Add(p);
                stroke.Add(p, 10);
            }
            int tip = points.Count - 1;
            stroke.Flush(points.Add);
            // Simulate a remote render frame between any two fill points.
            var sampled = points.Select(v => new Vector2(
                MathF.Round(v.X * .5f / .088f) * .088f, MathF.Round(v.Y * .5f / .0004f) * .0004f)).ToArray();
            for (int k = tip + 1; k < sampled.Length; k++)
                Check(RiftEffects.RemoteTip(sampled[..k], tip) == tip, $"partial fill {angle}/{factor}/{k}");
            Check(RiftEffects.RemoteTip(sampled, tip) == sampled.Length - 1, "completed fill");
            using var light = new RiftEffects(e => throw e, true);
            light.Begin(1);
            Check(light.Stroke(sampled[..(tip + 5)], tip) == tip, "hold partial pass");
            light.Begin(1.2);
            Check(light.Stroke(sampled[..(tip + 6)], tip) == tip + 5, "lost pass recovery");
        }
    }

    private static void VerifyWideStroke()
    {
        foreach (float factor in new[] { 1.1f, 1.75f, 2.71875f, 4f, 6f })
        {
            float radius = 2.2f * (factor - 1);
            var p = new Vector2(300, 400);
            var line = new WideStroke(p, 4.4f, factor, 0);
            var output = new List<Vector2>();
            Check(!line.Ready(79) && line.Ready(80), "stationary click timeout");
            line.Flush(output.Add);
            Check(output.Max(x => x.DistanceTo(p)) <= radius + .001f &&
                output[^1] == p && output.Count <= 20, "dot bounds");
            output.Clear();
            line.Flush(output.Add);
            Check(output.Count == 0 && !line.Ready(400), "idle never repaints");
            for (int i = 1; i <= 28; ++i) line.Add(p + Vector2.Right * (5 * i), 500);
            line.Flush(output.Add);
            Check(output.Count <= 20 && output[^1] == p + new Vector2(140, 0), "straight simplification and tip");
            var lanes = output.Select(x => x.Y - p.Y).Distinct().Order().ToArray();
            Check(Math.Abs(lanes[0] + radius) < .001f && Math.Abs(lanes[^1] - radius) < .001f,
                "both sides of the requested width");
            for (int i = 1; i < lanes.Length; i++)
                Check(lanes[i] - lanes[i - 1] < 4.4f, "no space between parallel passes");
            var corner = output[^1];
            output.Clear();
            line.Add(corner + new Vector2(0, 90), 590);
            line.Add(corner + new Vector2(90, 90), 591);
            line.Flush(output.Add);
            var previous = corner + new Vector2(90, 90);
            foreach (var point in output)
            {
                var mid = (previous + point) / 2 - corner;
                Check(Math.Abs(mid.X) <= radius + .001f || Math.Abs(mid.Y - 90) <= radius + .001f,
                    "no diagonal across right angle");
                previous = point;
            }
            Check(previous == corner + new Vector2(90, 90), "turn ends at cursor");
        }
    }

    private static void VerifyPeers()
    {
        var data = new Dictionary<(ulong room, ulong author), string>();
        int writes = 0;
        BrushPresence Peer(ulong id) => new((room, flag) =>
        {
            data[(room, id)] = flag;
            writes++;
        }, (room, other) => data.GetValueOrDefault((room, other), ""));
        var a = Peer(1);
        var b = Peer(2);
        a.Update(0, true, 0);
        Check(writes == 0 && !a.RemoteEnabled(2), "offline");
        a.Update(10, true, 0);
        b.Update(10, false, 0);
        Check(!a.RemoteEnabled(2) && b.RemoteEnabled(1) && !b.RemoteEnabled(3), "independent authors");
        b.Update(10, false, 100);
        Check(writes == 2, "no repeated writes");
        a.Update(10, false, 101);
        b.Update(10, true, 201);
        a.Update(10, false, 202);
        Check(a.RemoteEnabled(2) && !b.RemoteEnabled(1), "reverse choices");
        b.Update(11, true, 220);
        Check(!b.RemoteEnabled(1) && writes == 5, "new lobby");
        a.Update(11, true, 300);
        b.Update(11, true, 500);
        Check(b.RemoteEnabled(1), "rejoin");
    }

    private static void VerifyLocalPeers()
    {
        string room = Guid.NewGuid().ToString();
        using var host = new LocalBrushFlags(room, [1, 1000, 2000], 1);
        using var other = new LocalBrushFlags(room + "-other", [1, 1000, 2000], 2000);
        host.Update(true, 0);
        other.Update(true, 0);
        using (var guest = new LocalBrushFlags(room, [2000, 1000, 1], 1000))
        {
            guest.Update(true, 0);
            Check(host.RemoteEnabled(1000) && guest.RemoteEnabled(1), "both using stars");
            Check(!host.RemoteEnabled(2000) && !other.RemoteEnabled(1), "unmodded and different rooms");
            guest.Update(false, 200);
            host.Update(true, 200);
            Check(!host.RemoteEnabled(1000) && guest.RemoteEnabled(1), "guest native");
            host.Update(false, 400);
            guest.Update(true, 400);
            Check(host.RemoteEnabled(1000) && !guest.RemoteEnabled(1), "host native");
        }
        host.Update(true, 600);
        Check(!host.RemoteEnabled(1000), "guest exited");
    }

    void Verify()
    {
        var sky = new SubViewport { Disable3D = true };
        var paper = new Control { Position = new(-430, 772), PivotOffset = new(960, 600) };
        var player = new Control();
        var ink = new SubViewport { Name = "DrawViewport", Size = new(960, 1620) };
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
        var brush = new BrushPresentation();
        using var mask = new InkMask(source, ink, pen, rubber, e => throw e, brush);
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
        mask.Align(1);
        var tip = aperture.GetNode<Node2D>("OCU_Trail");
        Check(!aperture.HasNode("OCU_Rift") && !tip.Visible, "no edge effects or replay trail");
        Check(surface.Size == ink.Size * 2 && surface.CanvasTransform.Scale == Vector2.One * 2, "mask density");
        var clean = surface.GetChild<Line2D>(0);
        Check(clean.Width == 4 * BrushPresentation.SolidWidth && clean.Texture == null &&
            clean.BeginCapMode == Line2D.LineCapMode.Round && clean.EndCapMode == Line2D.LineCapMode.Round &&
            clean.Material == null && clean.DefaultColor == Colors.White, "skin removed");
        Check(clean.Points.SequenceEqual(styled.Points), "points");
        styled.AddPoint(new(34, 91));
        mask.Align(1);
        Check(clean.Points.SequenceEqual(styled.Points), "live stroke");
        Check(tip.Visible, "live trail");
        for (int frame = 1; frame <= 60; frame++) mask.Align(1 + frame / 60d);
        Check(!tip.Visible, "trail expires");
        source.FlipH = source.FlipV = true;
        mask.Align(7);
        Check(tip.Scale == -Vector2.One * 2 && tip.Position == source.Size, "flipped canvas");
        source.FlipH = source.FlipV = false;
        styled.AddPoint(new(40, 95));
        mask.Align(7.1);
        Check(tip.Visible, "start new trail");
        var erase = rubber.Instantiate<Line2D>();
        erase.Points = styled.Points;
        ink.AddChild(erase);
        var dot = pen.Instantiate<Line2D>();
        dot.Points = [new(41, 62), new(41, 62.5f)];
        ink.AddChild(dot);
        mask.Align(7.2);
        Check(!tip.Visible, "tap does not create movement");
        Check(surface.GetChildCount() == 3 && surface.GetChild<Line2D>(1).Width == 18 &&
            surface.GetChild<Line2D>(2).Width == 4 * BrushPresentation.SolidWidth, "erase then redraw");
        var dotCopy = surface.GetChild<Line2D>(2);
        Check(dotCopy.GetPointCount() == 1 && dot.GetPointCount() == 2, "round tap keeps native data");
        dot.AddPoint(new(73, 62));
        mask.Align(7.3);
        Check(dotCopy.GetPointCount() == 2 && dotCopy.GetPointPosition(1) == new Vector2(73,62), "no seed hook");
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
                mask.Align(8);
                var a = aperture.GetGlobalTransformWithCanvas();
                var s = source.GetGlobalTransformWithCanvas();
                Check((a * source.Size).DistanceTo(s * source.Size) < .01f, "paper alignment");
                Check(aperture.Material == material, "shared field");
            }
        }
        brush.WidthFactor = line => line == styled ? 3 : 1;
        mask.Align(9);
        var copies = surface.GetChildren().OfType<Line2D>().Where(l => !l.IsQueuedForDeletion()).ToArray();
        Check(copies.Select(l => l.Width).SequenceEqual(new float[] {12 * BrushPresentation.SolidWidth,18,4 * BrushPresentation.SolidWidth}) && !tip.Visible,
            "requested size independent of skin and eraser");
        brush.WidthFactor = null;
        mask.Align(10);
        Check(surface.GetChildren().OfType<Line2D>().First(l => !l.IsQueuedForDeletion()).Width == 4 * BrushPresentation.SolidWidth,
            "width module disabled");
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
        using var second = new InkMask(source, ink, pen, rubber, e => throw e, brush);
        second.Mount(material);
        source.VisibilityLayer = 3;
        bool conflict = false;
        try { second.StillNeeded(paper); }
        catch (InvalidOperationException) { conflict = true; }
        second.Dispose();
        Check(conflict && source.VisibilityLayer == 3, "foreign layer");
    }
}
