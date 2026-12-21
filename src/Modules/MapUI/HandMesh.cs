using Godot;
using System;
using System.IO;

namespace OppressiveCombatUI.Modules.MapUI;

internal static class HandMesh
{
    internal static ImageTexture Load(string name)
    {
        using var stream = typeof(QuillRig).Assembly.GetManifestResourceStream("assets/images/MapUI/" + name + ".png")
            ?? throw new InvalidDataException(name);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        using var image = new Image();
        if (image.LoadPngFromBuffer(buffer.ToArray()) != Error.Ok) throw new InvalidDataException(name);
        image.FixAlphaEdges();
        if (name == "eraser") image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    internal static ShaderMaterial Layer(Node2D root, string name, Texture2D bitmap, Shader shader,
        bool front, bool mirrored)
    {
        // Align the two grids exactly over the contact patch. The grid stays
        // static, so no per-frame allocations or repeated triangulation.
        int[] xs = [0,8,14,20,26,32,38,44,50,56,62,68,74,80,88,96,104,112,120,128,136,
            144,152,160,168,176,184,192,208,224,248,272,296,320,344,368,392,416,456,504,552,600,656,720,800,880,944];
        int[] ys = [0,10,20,30,40,50,60,66,72,78,84,90,96,102,108,114,120,126,134,142,150,158,166,
            174,182,190,200,214,232,248,271,288,305,321,337,353,369,385,401,417,440,472,510,600,740,790,820,840];
        if (front)
        {
            xs = mirrored ? xs[..17] : xs[1..14];
            ys = mirrored ? ys[6..27] : ys[6..18];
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
                uv[a] = front && !mirrored ? p - new Vector2(8, 60) : p;
            }
            else
            {
                var section = QuillArm.Sections[j - ys.Length];
                uv[a] = new(xs[i], section.SourceY);
                p = section.At(xs[i]);
            }
            vertices[a] = p + (mirrored ? new Vector2(33, -132) : new Vector2(40.4f, -68.55f));
            if (i == 0 || j == 0) continue;
            cells.Add(new int[] {a - n - 1, a - n, a});
            cells.Add(new int[] {a - n - 1, a, a - 1});
        }
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("foreground", front);
        // Mirror both skin layers on the node so canvas culling sees the
        // same side of the hotspot as the final animated vertices.
        root.AddChild(new Polygon2D { Name = name, Texture = bitmap, Polygon = vertices,
            Scale = new Vector2(mirrored ? -1 : 1, 1),
            UV = uv, Polygons = cells, Material = material });
        return material;
    }

}
