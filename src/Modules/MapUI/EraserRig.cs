using Godot;

namespace OppressiveCombatUI.Modules.MapUI;

internal sealed class EraserRig
{
    internal readonly Node2D Root = new() { Name = "OCU_Eraser", TextureFilter = CanvasItem.TextureFilterEnum.Linear };
    // Rest pose from Eraser-v2. The far right bottom corner is the local origin.
    private readonly Node2D block = new() { Name = "Block" };
    private readonly ShaderMaterial hand, thumb, contact;
    private readonly Polygon2D endFace;
    private readonly Vector2 activeCorner;
    private static readonly StringName Angles = "angles", Fingers = "fingers";
    private static readonly Vector2[] ThumbMask =
    [
        new(21f,75f), new(26f,70f), new(32f,66f), new(41f,67f), new(45.5f,69.5f),
        new(50f,73.5f), new(56f,79f), new(61f,86f), new(66.8f,96f), new(69f,108f),
        new(70.2f,122f), new(70.5f,132f), new(71.5f,136f), new(76f,142f), new(96f,157f),
        new(101f,201f), new(-9f,201f), new(-9f,115f), new(16f,115f), new(18f,106f),
        new(19f,99f), new(18.7f,82f), new(20.5f,76f)
    ];

    internal EraserRig(Texture2D skin)
    {
        try
        {
            var shader = new Shader { Code = EraserSkin.Code };
            // All three parallel edge families belong to one rigid object.
            Vector2 u = new(85,44), v = new(-40,40), t = new(0,36);
            Vector2 b = -t, a = b-u, c = b+v, d = a+v;
            Vector2[] hull = [a, b, b+t, c+t, d+t, d];

            hand = Layer("Hand", skin, shader, hull, false);
            Root.AddChild(block);
            block.AddChild(new Polygon2D { Polygon = hull, Color = new Color("492a39") });
            var art = HandMesh.Load("eraser");
            contact = new ShaderMaterial { Shader = new Shader { Code = EraserSkin.Contact } };
            Polygon2D Face(string name, Vector2[] vertices, Vector2[] uv)
            {
                var part = new Polygon2D { Name = name, Polygon = vertices, UV = uv, Texture = art,
                    TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, Material = contact };
                block.AddChild(part);
                return part;
            }
            Face("Top", [a,b,c,d], [new(379,106),new(1444,396),new(1142,716),new(84,437)]);
            Face("Front", [d,c,c+t,d+t], [new(73,463),new(1133,742),new(1133,975),new(73,700)]);
            endFace = Face("End", [c,b,b+t,c+t], [new(1159,738),new(1455,420),new(1455,635),new(1159,961)]);
            activeCorner = endFace.Polygon[2];
            void Ink(Vector2[] points, bool outline = false)
            {
                block.AddChild(new Line2D { Points = points, Closed = outline, Antialiased = true,
                    DefaultColor = new Color(outline ? "472534" : "684757"), Width = outline ? 1.65f : 1.15f });
            }
            Ink(hull,true);
            Ink([d,c,b]);
            Ink([c,c+t]);
            thumb = Layer("Thumb", skin, shader, hull, true);
        }
        catch
        {
            Root.Free();
            throw;
        }
    }

    private ShaderMaterial Layer(string name, Texture2D bitmap, Shader shader, Vector2[] hull, bool front)
    {
        var material = HandMesh.Layer(Root, name, bitmap, shader, front, mirrored: true);
        material.SetShaderParameter("hull", hull);
        material.SetShaderParameter("thumb_mask", ThumbMask);
        return material;
    }

    internal void Apply(Vector2 mouse, float scale, Pose pose)
    {
        Root.Transform = new Transform2D(Vector2.Right * scale, Vector2.Down * scale, mouse);
        block.Rotation = -pose.Pen;
        Vector4 angles = new(pose.Pen, pose.Hand, pose.Arm, pose.Pressure);
        contact.SetShaderParameter(Angles, angles);
        hand.SetShaderParameter(Angles, angles);
        hand.SetShaderParameter(Fingers, pose.Fingers);
        thumb.SetShaderParameter(Angles, angles);
        thumb.SetShaderParameter(Fingers, pose.Fingers);
    }

    internal Vector2 Tip => endFace.ToGlobal(activeCorner);
}
