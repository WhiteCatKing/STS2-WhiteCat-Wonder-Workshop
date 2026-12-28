using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Move the game's own shield and counter together, including any custom skin.</summary>
internal sealed class BlockBadge(NHealthBar native, Control badge)
{
    private readonly Node parent = badge.GetParent();
    private readonly Vector2 initial = badge.Position;
    private Vector2 original = badge.Position;
    private bool owned;
    private Vector2? placed;
    private readonly Vector2 scale = badge.Scale;
    private Vector2? appliedScale;

    public bool Valid => GodotObject.IsInstanceValid(badge) && !badge.IsQueuedForDeletion();

    // AnimateInBlock moves toward the saved rest point. The bounds pass can then
    // reset just X to the initial coordinate while keeping the last top-bar Y.
    private bool KnownPosition()
    {
        var position = badge.Position;
        if (placed is { } last && position.IsEqualApprox(last)) return true;
        using var saved = native.Get(NHealthBar.PropertyName._originalBlockPosition);
        var rest = saved.AsVector2();
        bool initialX = Math.Abs(position.X - initial.X) <= .1f;
        if (!initialX && Math.Abs(position.X - rest.X) > .1f) return false;
        if (Math.Abs(position.Y - rest.Y) > .1f &&
            !(placed is { } previous && Math.Abs(position.Y - previous.Y) < .1f))
        {
            using var animation = native.Get(NHealthBar.PropertyName._blockTween);
            if (animation.As<Tween>()?.IsRunning() != true) return false;
        }
        original = new Vector2(position.X, initialX ? initial.Y : rest.Y);
        return true;
    }

    // Run after animation tweens so AnimateInBlock cannot flash at the old location.
    public bool Place(Control view, Rect2 box, bool alive, float textWidth, out ValueLayout layout)
    {
        layout = new(0, 1, 0, 0);
        if (!Valid || !badge.IsInsideTree() || badge.GetParent() != parent) return false;
        if (!alive || !badge.Visible || !box.HasArea())
        {
            Restore();
            return false;
        }
        if ((!badge.Scale.IsEqualApprox(scale) &&
             !(appliedScale is { } expected && badge.Scale.IsEqualApprox(expected))) || !KnownPosition())
        {
            // Retain the last top coordinates in case the other UI restores a snapshot.
            Restore();
            return false;
        }
        var relative = view.GetGlobalTransformWithCanvas().AffineInverse()
                       * ((CanvasItem)parent).GetGlobalTransformWithCanvas();
        if (Math.Abs(relative.Determinant()) < .0001f || badge.Size.Y <= 0 || scale.Y == 0) return false;
        float naturalHeight = badge.Size.Y * Math.Abs(scale.Y * relative.Scale.Y);
        float aspect = badge.Size.X * Math.Abs(scale.X * relative.Scale.X) / naturalHeight;
        layout = ValueLayout.Measure(box.Size.X, box.Size.Y, textWidth, aspect);
        var resized = scale * (layout.ShieldHeight / naturalHeight);
        if (!badge.Scale.IsEqualApprox(resized)) badge.Scale = resized;
        appliedScale = resized;
        var center = box.GetCenter() + new Vector2(layout.ShieldX, 0);
        var offset = badge.GetTransform() * (badge.Size * .5f) - badge.Position;
        var pos = relative.AffineInverse() * center - offset;
        if (!badge.Position.IsEqualApprox(pos)) badge.Position = pos;
        placed = pos;
        owned = true;
        return true;
    }

    public void Restore()
    {
        if (!owned || !Valid || badge.GetParent() != parent) return;
        owned = false;
        if (placed is { } pos && badge.Position.IsEqualApprox(pos)) badge.Position = original;
        if (appliedScale is { } previous && badge.Scale.IsEqualApprox(previous)) badge.Scale = scale;
    }
}
