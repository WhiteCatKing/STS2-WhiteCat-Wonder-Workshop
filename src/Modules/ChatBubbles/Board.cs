using Godot;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Balloon(ulong author, Lettering art, Vector2 target)
{
    internal readonly ulong Author = author;
    internal Lettering Art = art;
    internal Lettering? Next;
    internal Vector2 Target = target, Center, Origin;
    internal float Scale, Age;
    internal Vector2 Velocity;
    internal bool Moving, Reeling;
    internal float Mass => MathF.Sqrt(Art.Radius.X * Art.Radius.Y) / 90;
    internal float Reach(Vector2 viewport) => .415f * Math.Min(viewport.X, viewport.Y) + Mass * 215;
    internal void Stop()
    {
        Velocity = default;
        Moving = Reeling = false;
    }
    internal bool Returning, Positioned;
    private float progress;

    internal void Resume(float age) { progress = Scale = 1; Age = age; }

    internal void Replace(Lettering next)
    {
        Stop();
        Next = next;
        Returning = true;
    }

    internal bool Advance(float dt)
    {
        if (!Returning && progress >= 1)
        {
            Age += dt;
            if (Age >= 5)
            {
                Stop();
                Returning = true;
            }
        }
        progress = Math.Clamp(progress + (Returning ? -dt / .19f : dt / .29f), 0, 1);
        float scale = progress * progress * (3 - 2 * progress);
        Scale = Returning ? Math.Min(Scale, scale) : scale;
        if (progress > 0 || !Returning) return true;
        if (Next == null) return false;
        Positioned = false;
        Art = Next;
        Next = null;
        Age = 0;
        Returning = false;
        return true;
    }
}

// A full-size reservation handles concurrent arrivals, including the interval
// between retracting one message and growing its replacement.
internal sealed partial class Board(Typeset font, Vector2 screen, Action<ulong, Vector2> remember)
{
    internal readonly List<Balloon> Active = [];
    internal Balloon? Held;
    private readonly Dictionary<Balloon, Vector2> starts = [];
    private float settling = 1;
    // Drag, physics and layout run sequentially on the UI thread.
    private Vector2[] points = [];
    private Footprint[] radiiBuffer = [];
    private void EnsureBuffers()
    {
        if (points.Length == Active.Count) return;
        points = new Vector2[Active.Count];
        radiiBuffer = new Footprint[Active.Count];
    }

    internal bool Offer(ulong author, string text, Vector2 target, Func<bool>? publish = null, BubbleStyle style = default)
    {
        var current = Active.Find(b => b.Author == author);
        var pos = Active.Select(b => b.Target).ToList();
        int index = current == null ? Active.Count : Active.IndexOf(current);
        if (current == null) pos.Add(target);
        int held = Held == null ? -1 : Active.IndexOf(Held);
        var radii = Active.Select(b => (b.Next ?? b.Art).Bounds()).ToList();
        if (current == null) radii.Add(default);
        foreach (var option in font.Options(text, screen, style))
        {
            radii[index] = option.Bounds();
            var trial = pos.ToArray();
            if (!Packing.Fit(trial, radii.ToArray(), screen, held)) continue;
            if (publish != null && !publish()) return false;
            if (current != null)
            {
                if (Held == current) Held = null;
                current.Replace(option);
            }
            else Active.Add(new Balloon(author, option, trial[index]));
            starts.Clear();
            for (int i = 0; i < Active.Count; i++)
            {
                var b = Active[i];
                starts[b] = b.Scale == 1 ? b.Center : trial[i];
                Set(b, trial[i]);
            }
            settling = 0;
            return true;
        }
        return false;
    }

    private void Set(Balloon b, Vector2 position)
    {
        b.Target = position;
        remember(b.Author, position);
    }

    internal void Grab(Balloon bubble, ulong now)
    {
        if (bubble.Returning) return;
        Held = bubble;
        bubble.Stop();
        bubble.Positioned = true;
        samples.Clear();
        samples.Enqueue((now, bubble.Center));
        PlaceHeld(bubble.Center);
    }

    private void PlaceHeld(Vector2 center)
    {
        if (Held == null) return;
        int held = Active.IndexOf(Held);
        EnsureBuffers();
        var trial = points;
        var sizes = radiiBuffer;
        for (int i = 0; i < Active.Count; i++)
        {
            var b = Active[i];
            trial[i] = b.Target;
            sizes[i] = (b.Next ?? b.Art).Bounds();
        }
        // Sweep the pointer path in short steps so even low frame rates cannot
        // tunnel through a neighbour. The held bubble never shares the impulse.
        var from = trial[held];
        center = Packing.Limit(center, sizes[held], screen);
        int steps = Math.Max(1, (int)MathF.Ceiling(from.DistanceTo(center) / 16));
        for (int step = 1; step <= steps; step++)
        {
            trial[held] = from.Lerp(center, step / (float)steps);
            if (!Packing.Fit(trial, sizes, screen, held, allowCorners: false)) break;
            settling = 1;
            for (int i = 0; i < trial.Length; i++) Active[i].Target = trial[i];
        }
        foreach (var b in Active) remember(b.Author, b.Target);
    }

    internal void Step(float dt)
    {
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            var b = Active[i];
            if (b.Advance(dt)) continue;
            if (Held == b) Held = null;
            starts.Remove(b);
            Active.RemoveAt(i);
        }
        if (Held is { Returning: true }) Held = null;
        if (Active.Count == 0) return;
        EnsureBuffers();
        Simulate(dt);
        settling = Math.Min(1, settling + dt / .29f);
        var p = points;
        var r = radiiBuffer;
        for (int i = 0; i < Active.Count; i++)
        {
            var b = Active[i];
            var to = settling < 1 && !b.Moving ? starts[b].Lerp(b.Target, settling * settling * (3 - 2 * settling)) : b.Target;
            p[i] = b == Held || (b.Positioned && !b.Returning) ? b.Target : b.Origin.Lerp(to, b.Scale);
            r[i] = b.Art.Bounds(b.Scale);
        }
        int held = Held == null ? -1 : Active.IndexOf(Held);
        if (!Packing.Fit(p, r, screen, held, false))
        {
            // If the flight path is blocked, try the destinations at the
            // current scale. Never emit an intersecting or offscreen frame.
            for (int i = 0; i < p.Length; i++) p[i] = Active[i].Target;
            if (!Packing.Fit(p, r, screen, held, allowCorners: false))
            {
                // A replacement may reserve less space than the old bubble.
                // Keep retracting inside that reservation instead of blinking out.
                foreach (var b in Active)
                {
                    if (b.Next == null) continue;
                    var ratio = b.Next.Radius / b.Art.Radius;
                    if (b.Art.Style.Box && !b.Next.Style.Box) ratio *= .7071f;
                    b.Scale = Math.Min(b.Scale, Math.Min(ratio.X, ratio.Y));
                }
                for (int i = 0; i < p.Length; i++) p[i] = Active[i].Target;
            }
        }
        for (int i = 0; i < p.Length; i++) Active[i].Center = p[i];
    }
}
