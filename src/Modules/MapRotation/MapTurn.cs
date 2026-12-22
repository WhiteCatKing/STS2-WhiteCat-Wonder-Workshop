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

    internal static float Minimum(Vector2 size, float length) =>
        Math.Clamp(Math.Min(size.X, size.Y * (16f / 9)) / length, .01f, 1);

    internal static Vector2 Pivot(Vector2 centre, Vector2 position, float angle, float clearance, float zoom = 1)
    {
        if (angle == 0) return centre - position;
        // Solve (I - zoom * R) * correction for the old toolbar clearance,
        // scaled about the same centre as the drawings and paths.
        float u = 2 * MathF.Pow(MathF.Sin(angle * .5f), 2);
        float a = 1 - zoom + zoom * u;
        float b = zoom * MathF.Sin(angle);
        var correction = new Vector2(-b, a) * (zoom * clearance * u / (a * a + b * b));
        return centre - position + correction;
    }

    // Local scroll stays vertical. The native map interpolates this value
    // and runs its own unbounded drag and wheel logic.
    internal float Project(Vector2 relative) =>
        new Vector2(-Mathf.Sin(Angle), Mathf.Cos(Angle)).Dot(relative);

    internal static float FitScroll(Rect2 frame, Rect2 paper, float width, float zoom)
    {
        var c = frame.GetCenter();
        return c.Y - paper.GetCenter().Y + (c.X - width / 2) / zoom;
    }

    internal static float Rebound(float target, Rect2 frame, Rect2 paper, float seconds,
        float zoom = 1, bool horizontal = true)
    {
        // Keep both ends reachable under the fixed legend even after fitting.
        var c = frame.GetCenter();
        float half = frame.Size.X / (2 * zoom);
        float inset = frame.Size.Y * .5f * (1 / zoom - 1);
        float near = horizontal ? c.Y + half - paper.End.Y : -600 + inset;
        float far = horizontal ? c.Y - half - paper.Position.Y : 1800 - inset;
        if (far < near) return target;
        float limit = Math.Clamp(target, near, far);
        if (Math.Abs(target - limit) < .5f) return limit;
        return Mathf.Lerp(target, limit, Math.Clamp(12 * seconds, 0, 1));
    }
}
