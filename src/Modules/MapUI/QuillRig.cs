using Godot;
using System;
using System.IO;

namespace OppressiveCombatUI.Modules.MapUI;

internal sealed class QuillRig
{
    internal readonly Node2D Root = new() { Name = "OCU_Quill", TextureFilter = CanvasItem.TextureFilterEnum.Linear };
    private static readonly Vector2 Nib = new(7.6f, 16.55f);
    private readonly Sprite2D pen;
    private readonly ShaderMaterial hand, thumb;
    private static readonly StringName Angles = "angles", Fingers = "fingers";

    private static ImageTexture Load(string name)
    {
        using var stream = typeof(QuillRig).Assembly.GetManifestResourceStream("assets/images/MapUI/" + name + ".png")
            ?? throw new InvalidDataException(name);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        using var image = new Image();
        if (image.LoadPngFromBuffer(buffer.ToArray()) != Error.Ok) throw new InvalidDataException(name);
        image.FixAlphaEdges();
        return ImageTexture.CreateFromImage(image);
    }

    internal QuillRig()
    {
        try
        {
            var quill = Load("quill");
            var shader = new Shader { Code = QuillSkin.Code };
            hand = Layer("Hand", Load("skin"), shader, quill, false);
            pen = new Sprite2D { Name = "Pen", Texture = quill, Centered = false, Offset = -Nib };
            Root.AddChild(pen);
            thumb = Layer("Thumb", Load("thumb"), shader, quill, true);
        }
        catch
        {
            Root.Free();
            throw;
        }
    }

    private ShaderMaterial Layer(string name, Texture2D bitmap, Shader shader, Texture2D quill, bool front)
    {
        // Align the two grids exactly over the contact patch. The grid stays
        // static, so no per-frame allocations or repeated triangulation.
        int[] xs = [0,8,14,20,26,32,38,44,50,56,62,68,74,80,88,96,104,112,120,128,136,
            144,152,160,168,176,184,192,208,224,248,272,296,320,344,368,392,416,456,504,552,600,656,720,800,880,944];
        int[] ys = [0,10,20,30,40,50,60,66,72,78,84,90,96,102,108,114,120,126,134,142,150,158,166,
            174,182,190,200,214,232,248,271,288,305,321,337,353,369,385,401,417,440,472,510,600,740,790,820,840];
        if (front)
        {
            xs = xs[1..14];
            ys = ys[6..18];
        }
        int n = xs.Length;
        int count = (ys.Length + (front ? 0 : QuillArm.Sections.Length)) * n;
        Vector2[] uv = new Vector2[count], vertices = new Vector2[count];
        using var cells = new Godot.Collections.Array();
        for (int a = 0; a < count; a++)
        {
            int i = a % n, j = a / n;
            Vector2 p;
            if (j < ys.Length)
            {
                p = new(xs[i], ys[j]);
                uv[a] = front ? p - new Vector2(8, 60) : p;
            }
            else
            {
                var section = QuillArm.Sections[j - ys.Length];
                uv[a] = new(xs[i], section.SourceY);
                p = section.At(xs[i]);
            }
            vertices[a] = p + new Vector2(40.4f, -68.55f);
            if (i == 0 || j == 0) continue;
            cells.Add(new int[] {a - n - 1, a - n, a});
            cells.Add(new int[] {a - n - 1, a, a - 1});
        }
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("foreground", front);
        material.SetShaderParameter("silhouette", quill);
        Root.AddChild(new Polygon2D { Name = name, Texture = bitmap, Polygon = vertices,
            UV = uv, Polygons = cells, Material = material });
        return material;
    }

    internal void Apply(Vector2 mouse, float scale, Pose pose)
    {
        Root.Transform = new Transform2D(Vector2.Right * scale, Vector2.Down * scale, mouse);
        pen.Rotation = pose.Pen;
        Vector4 angles = new(pose.Pen, pose.Hand, pose.Arm, pose.Pressure);
        hand.SetShaderParameter(Angles, angles);
        hand.SetShaderParameter(Fingers, pose.Fingers);
        thumb.SetShaderParameter(Angles, angles);
        thumb.SetShaderParameter(Fingers, pose.Fingers);
    }

    internal Vector2 Tip => pen.ToGlobal(pen.Offset + Nib);
}
