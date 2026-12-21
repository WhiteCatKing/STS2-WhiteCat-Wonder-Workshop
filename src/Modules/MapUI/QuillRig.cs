using Godot;
using System;
using System.IO;

namespace OppressiveCombatUI.Modules.MapUI;

internal sealed class QuillRig
{
    internal readonly Node2D Root = new() { Name = "OCU_Quill", TextureFilter = CanvasItem.TextureFilterEnum.Linear };
    private static readonly Vector2 Grip = new(80.4f, 14.45f);
    private static readonly Vector2 Wrist = new(248, 259);
    private static readonly Vector2 Nib = new(7.6f, 16.55f);
    private readonly Sprite2D pen, thumb;
    private readonly Polygon2D skin;
    private readonly Vector2[] uv, points;
    private readonly float[] weights;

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
            var bitmap = Load("skin");
            // Bind the original continuous outline to palm and forearm. Denser
            // triangles span the wrist, with no overlapping edges at the joint.
            int[] rows = [0, 180, 223, 248, 271, 288, 305, 321, 337, 353, 369, 385, 401, 417, 440, 472, 510, 600, 1420];
            int[] cols = [0, 120, 160, 184, 208, 232, 256, 280, 304, 328, 352, 376, 400, 430, 470, 944];
            int n = cols.Length;
            uv = new Vector2[rows.Length * n];
            points = new Vector2[uv.Length];
            weights = new float[uv.Length];
            using var cells = new Godot.Collections.Array();
            for (int j = 0; j < rows.Length; j++)
            for (int i = 0; i < n; i++)
            {
                int a = n * j + i;
                uv[a] = new(cols[i], rows[j]);
                var local = uv[a] - new Vector2(288, 342);
                weights[a] = Mathf.SmoothStep(-85, 85, local.Y + .46f * local.X);
                if (i == 0 || j == 0) continue;
                cells.Add(new int[] {a - n - 1, a - n, a });
                cells.Add(new int[] {a - n - 1, a, a - 1 });
            }
            skin = new Polygon2D { Name = "Hand", Texture = bitmap, Polygon = uv, UV = uv, Polygons = cells };
            Root.AddChild(skin);
            pen = new Sprite2D { Name = "Pen", Texture = Load("quill"), Centered = false, Offset = -Nib };
            Root.AddChild(pen);
            thumb = new Sprite2D { Name = "Thumb", Texture = Load("thumb"), Centered = false, Offset = new(-32, -23) };
            Root.AddChild(thumb);
        }
        catch
        {
            Root.Free();
            throw;
        }
    }

    internal void Apply(Vector2 mouse, float scale, Pose pose)
    {
        Root.Transform = new Transform2D(Vector2.Right * scale, Vector2.Down * scale, mouse);
        pen.Rotation = pose.Pen;
        Vector2 grip = Grip.Rotated(pose.Pen);
        thumb.Position = grip;
        thumb.Rotation = pose.Hand;
        Vector2 wrist = grip + Wrist.Rotated(pose.Hand);
        var upper = new Transform2D(pose.Hand, wrist);
        var lower = new Transform2D(pose.Arm, wrist);
        for (int i = 0; i < uv.Length; i++)
        {
            var relative = uv[i] - new Vector2(288, 342);
            points[i] = (upper * relative).Lerp(lower * relative, weights[i]);
        }
        skin.Polygon = points;
    }

    internal Vector2 Tip => pen.ToGlobal(pen.Offset + Nib);
}
