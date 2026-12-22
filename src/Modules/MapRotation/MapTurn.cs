using Godot;

namespace OppressiveCombatUI.Modules.MapRotation;

internal sealed class MapTurn(bool horizontal)
{
    internal const float Duration = .36f;
    private float phase = horizontal ? 1 : 0;
    internal bool Horizontal { get; private set; } = horizontal;
    internal bool AtRest => phase == (Horizontal ? 1 : 0);
    internal float Angle => (MathF.PI / 2) * (phase * phase * (3 - 2 * phase));

    internal void Toggle() => Horizontal = !Horizontal;
    internal void Finish() => phase = Horizontal ? 1 : 0;
    internal void Step(float seconds) =>
        phase = Mathf.MoveToward(phase, Horizontal ? 1 : 0, seconds / Duration);

    // The illustrated frame is 1200 logical pixels across, centred just left
    // of the viewport centre, below the 80-pixel top bar at 1920 x 1080.
    internal static Rect2 Frame(Vector2 size)
    {
        float width = Math.Min(1200, size.X * .625f);
        float top = Math.Min(80, size.Y * .15f);
        return new Rect2(size.X * .5f - width * .52f, top, width, size.Y - top);
    }

    // Extra cross-axis clearance is a translation only. At a quarter
    // turn the projected top and bottom edges come from the icon X extents.
    internal static float Clearance(Rect2 frame, float left, float right)
    {
        float offset = frame.GetCenter().Y - frame.GetCenter().X;
        float low = frame.Position.Y + 2 - (left + offset);
        float high = frame.End.Y - 2 - (right + offset);
        return low > high ? (low + high) / 2 : Math.Clamp(0, low, high);
    }

    internal static Vector2 Pivot(Vector2 centre, Vector2 position, float angle, float clearance)
    {
        // (I - R) * correction gives exactly (0, clearance * (1 - cos)).
        var correction = new Vector2(-MathF.Sin(angle), 1 - MathF.Cos(angle)) * (clearance * .5f);
        return centre - position + correction;
    }

    // Local scroll stays vertical. The native map interpolates this value
    // and runs its own unbounded drag and wheel logic.
    internal float Project(Vector2 relative) =>
        new Vector2(-Mathf.Sin(Angle), Mathf.Cos(Angle)).Dot(relative);

    internal static float Rebound(float target, Rect2 frame, Rect2 paper, float seconds)
    {
        // At 90 degrees x = centre.x + centre.y - (paper.y + scroll).
        var c = frame.GetCenter();
        float near = c.X + c.Y - paper.End.Y - frame.Position.X;
        float far = c.X + c.Y - paper.Position.Y - frame.End.X;
        if (far < near) return target;
        float limit = Math.Clamp(target, near, far);
        if (Math.Abs(target - limit) < .5f) return limit;
        return Mathf.Lerp(target, limit, Math.Clamp(12 * seconds, 0, 1));
    }
}
