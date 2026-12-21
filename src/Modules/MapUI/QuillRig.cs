using Godot;

namespace OppressiveCombatUI.Modules.MapUI;

internal sealed class QuillRig
{
    internal readonly Node2D Root = new() { Name = "OCU_Quill", TextureFilter = CanvasItem.TextureFilterEnum.Linear };
    private static readonly Vector2 Nib = new(7.6f, 16.55f);
    private readonly Sprite2D pen;
    private readonly ShaderMaterial hand, thumb, wheels;
    private static readonly StringName Travel = "travel";
    private static readonly StringName Angles = "angles", Fingers = "fingers";

    internal QuillRig(Texture2D skin)
    {
        try
        {
            var quill = HandMesh.Load("quill");
            var shader = new Shader { Code = QuillSkin.Code };
            hand = Layer("Hand", skin, shader, quill, false);
            wheels = new ShaderMaterial { Shader = new Shader { Code = QuillGears.Code } };
            pen = new Sprite2D { Name = "Pen", Material = wheels, Texture = quill, Centered = false, Offset = -Nib };
            Root.AddChild(pen);
            thumb = Layer("Thumb", HandMesh.Load("thumb"), shader, quill, true);
        }
        catch
        {
            Root.Free();
            throw;
        }
    }

    private ShaderMaterial Layer(string name, Texture2D bitmap, Shader shader, Texture2D quill, bool front)
    {
        var material = HandMesh.Layer(Root, name, bitmap, shader, front, mirrored: false);
        material.SetShaderParameter("silhouette", quill);
        return material;
    }

    internal void Apply(Vector2 mouse, float scale, Pose pose, float travel)
    {
        Root.Transform = new Transform2D(Vector2.Right * scale, Vector2.Down * scale, mouse);
        pen.Rotation = pose.Pen;
        wheels.SetShaderParameter(Travel, travel);
        Vector4 angles = new(pose.Pen, pose.Hand, pose.Arm, pose.Pressure);
        hand.SetShaderParameter(Angles, angles);
        hand.SetShaderParameter(Fingers, pose.Fingers);
        thumb.SetShaderParameter(Angles, angles);
        thumb.SetShaderParameter(Fingers, pose.Fingers);
    }

    internal Vector2 Tip => pen.ToGlobal(pen.Offset + Nib);
}
