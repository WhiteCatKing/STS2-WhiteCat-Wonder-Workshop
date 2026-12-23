using Godot;

namespace OppressiveCombatUI.Modules.MapUI;

internal sealed class HandPair
{
    internal readonly Node2D Root = new() { Name = "OCU_MapHands" };
    private readonly QuillRig quill;
    private readonly EraserRig eraser;
    private QuillMotion right = new(), left = new(mirrored: true);
    private readonly QuillGears gears = new();
    private HandSwitch? transition;

    internal HandPair()
    {
        try
        {
            var skin = HandMesh.Load("skin");
            quill = new QuillRig(skin);
            Root.AddChild(quill.Root);
            eraser = new EraserRig(skin);
            Root.AddChild(eraser.Root);
        }
        catch
        {
            Root.Free();
            throw;
        }
    }

    internal void Reset()
    {
        right = new();
        left = new(mirrored: true);
        transition = null;
    }

    internal HandPositions Update(Rect2 bounds, Vector2 mouse, double delta, bool pressed, bool erasing,
        float? previewLift = null)
    {
        float scale = bounds.Size.Y / 1080f;
        // Keep both springs warm. Translation during a swap is not pointer velocity.
        var (tip, penPose) = right.Track(bounds, mouse, scale, delta, pressed && !erasing, previewLift);
        var (_, blockPose) = left.Track(bounds, mouse, scale, delta, pressed && erasing, previewLift);
        float travel = gears.Advance(delta);
        transition ??= new HandSwitch(erasing);
        var points = transition.Sample(bounds, tip, erasing, delta);
        quill.Root.Visible = points.Quill.HasValue;
        eraser.Root.Visible = points.Eraser.HasValue;
        if (points.Quill is Vector2 q) quill.Apply(q, scale, penPose, travel);
        if (points.Eraser is Vector2 e) eraser.Apply(e, scale, blockPose);
        return points;
    }

    internal Vector2 Nib => quill.Tip;
    internal Vector2 Corner => eraser.Tip;
}
