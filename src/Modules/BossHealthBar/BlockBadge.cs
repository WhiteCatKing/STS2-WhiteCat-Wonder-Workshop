using Godot;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Move the game's own shield and counter together, including any custom skin.</summary>
internal sealed class BlockBadge(Control badge)
{
    private readonly Node parent = badge.GetParent();
    private Vector2 original = badge.Position;
    private Vector2? placed;
    private readonly Vector2 scale = badge.Scale;
    private Vector2? appliedScale;

    // Run after animation tweens so AnimateInBlock cannot flash at the old location.
    public void Place(Control view, Rect2 box, bool alive)
    {
        if (!GodotObject.IsInstanceValid(badge) || !badge.IsInsideTree()) return;
        if (badge.GetParent() != parent ||
            (appliedScale is { } last && !badge.Scale.IsEqualApprox(last)))
            throw new InvalidOperationException("BlockContainer was taken over");
        if (!alive || !badge.Visible || !box.HasArea())
        {
            Restore();
            return;
        }
        if (placed is { } previous && !badge.Position.IsEqualApprox(previous) &&
            badge.Modulate.A >= .999f && Math.Abs(badge.Position.X - original.X) > .1f &&
            Math.Abs(badge.Position.Y - previous.Y) > .1f)
            throw new InvalidOperationException("BlockContainer has an external position");
        if (placed == null && badge.Modulate.A >= .999f) original = badge.Position;
        var relative = view.GetGlobalTransformWithCanvas().AffineInverse()
                       * ((CanvasItem)parent).GetGlobalTransformWithCanvas();
        if (Math.Abs(relative.Determinant()) < .0001f || badge.Size.Y <= 0 || scale.Y == 0) return;
        float height = box.Size.Y * .94f;
        var resized = scale * (height / (badge.Size.Y * Math.Abs(scale.Y * relative.Scale.Y)));
        if (!badge.Scale.IsEqualApprox(resized)) badge.Scale = resized;
        appliedScale = resized;
        var center = new Vector2(box.Position.X + box.Size.Y * .52f, box.GetCenter().Y);
        var offset = badge.GetTransform() * (badge.Size * .5f) - badge.Position;
        var pos = relative.AffineInverse() * center - offset;
        if (!badge.Position.IsEqualApprox(pos)) badge.Position = pos;
        placed = pos;
    }

    public void Restore()
    {
        if (!GodotObject.IsInstanceValid(badge) || badge.GetParent() != parent) return;
        if (placed is { } pos && badge.Position.IsEqualApprox(pos)) badge.Position = original;
        if (appliedScale is { } previous && badge.Scale.IsEqualApprox(previous)) badge.Scale = scale;
        placed = appliedScale = null;
    }
}
