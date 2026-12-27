using Godot;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed partial class Board
{
    private const float MaxSpeed = 4800;
    private readonly Queue<(ulong Time, Vector2 Point)> samples = [];

    internal void Drag(Vector2 point, ulong now)
    {
        if (Held is not { } b) return;
        // Keep the grab rigid against other players, with progressively less
        // travel per pixel of mouse motion past the slack length.
        Vector2 d = point - b.Origin;
        float stretch = d.Length() - b.Reach(screen);
        if (stretch > 0)
        {
            float travel = stretch / (1 + stretch / (.32f * screen.Y));
            point -= d.Normalized() * (stretch - travel);
        }
        PlaceHeld(point);
        while (samples.Count > 1 && now - samples.Peek().Time > 90000) samples.Dequeue();
        samples.Enqueue((now, b.Target));
    }

    internal void Release(ulong now)
    {
        if (Held is not { } b) return;
        Held = null;
        if (b.Returning) return;
        if (samples.Count > 1)
        {
            var first = samples.Peek();
            var last = samples.Last();
            // A pause before release means "put it here", even after a fast drag.
            float freshness = Mathf.Clamp(1 - (now - last.Time) / 100000f, 0, 1);
            float elapsed = Math.Max(.012f, (last.Time - first.Time) / 1000000f);
            var v = (last.Point - first.Point) * (freshness / elapsed);
            if (v.Length() > 180) b.Velocity = v.LimitLength(MaxSpeed);
        }
        b.Reeling = b.Velocity == default && b.Target.DistanceTo(b.Origin) > b.Reach(screen);
        b.Moving = b.Velocity != default || b.Reeling;
        samples.Clear();
    }

    private static void Accelerate(Balloon b, Vector2 screen, float dt)
    {
        Vector2 delta = b.Target - b.Origin;
        float extension = delta.Length() - b.Reach(screen);
        if (extension > 0)
        {
            var outward = delta.Normalized();
            float radial = b.Velocity.Dot(outward);
            // Only tension, never compression. Dampen the radial component,
            // leaving tangential movement free to swing around the anchor.
            float stiffness = 38 / MathF.Sqrt(b.Mass);
            // A deliberate placement gets a damped return. A thrown bubble
            // keeps its momentum as soon as the tether goes slack.
            float pull = b.Reeling
                ? stiffness * extension + 1.08f * MathF.Sqrt(stiffness) * radial
                : Math.Max(0, stiffness * extension + 3.2f * radial);
            b.Velocity -= outward * (pull * dt);
        }
        else b.Reeling = false;
        float speed = b.Velocity.Length();
        float next = Math.Max(0, speed - (.84f * speed + 108) * dt);
        b.Velocity = b.Velocity.LimitLength(Math.Min(next, MaxSpeed));
        if (next < 12 && extension < 9) b.Stop();
    }

    private static void Bounce(Balloon a, Balloon b, Vector2 normal, Balloon? held)
    {
        float closing = (a.Velocity - b.Velocity).Dot(normal);
        if (closing <= 0) return;
        float invA = a == held || a.Returning ? 0 : 1 / a.Mass;
        float invB = b == held || b.Returning ? 0 : 1 / b.Mass;
        if (invA + invB == 0) return;
        Vector2 impulse = normal * (1.86f * closing / (invA + invB));
        if (invA > 0)
        {
            a.Velocity = (a.Velocity - impulse * invA).LimitLength(MaxSpeed);
            a.Reeling = false;
            a.Moving = true;
        }
        if (invB > 0)
        {
            b.Velocity = (b.Velocity + impulse * invB).LimitLength(MaxSpeed);
            b.Reeling = false;
            b.Moving = true;
        }
    }

    private void Simulate(float elapsed)
    {
        if (!Active.Exists(b => b.Moving)) return;
        // Limit travel per substep even during a hitch. Resolve impulses against
        // the same separating normals and full-size reservations as drag/packing.
        float duration = Math.Min(.15f, elapsed);
        int steps = Math.Max(1, (int)MathF.Ceiling(duration * 240));
        float dt = duration / steps;
        var pos = points;
        var radii = radiiBuffer;
        for (int i = 0; i < Active.Count; i++) radii[i] = (Active[i].Next ?? Active[i].Art).Bounds();
        int held = Held == null ? -1 : Active.IndexOf(Held);
        for (int k = 0; k < steps; k++)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                var b = Active[i];
                pos[i] = b.Target;
                if (!b.Moving || b == Held) continue;
                Accelerate(b, screen, dt);
                var proposed = b.Target + b.Velocity * dt;
                pos[i] = Packing.Limit(proposed, radii[i], screen);
                var overshoot = proposed - pos[i];
                if (overshoot.X != 0) b.Velocity.X *= -.88f;
                if (overshoot.Y != 0) b.Velocity.Y *= -.88f;
                pos[i] = Packing.Limit(pos[i] - overshoot * .88f, radii[i], screen);
            }
            for (int i = 0; i < Active.Count; i++)
            for (int j = i + 1; j < Active.Count; j++)
                if (Packing.Separate(pos[j] - pos[i], radii[i], radii[j], out var push))
                    Bounce(Active[i], Active[j], push.Normalized(), Held);

            if (!Packing.Fit(pos, radii, screen, held, false))
            {
                // A jam must not teleport anyone to a distant free corner.
                foreach (var b in Active) b.Stop();
                break;
            }
            for (int i = 0; i < pos.Length; i++) Active[i].Target = pos[i];
        }
        foreach (var b in Active) remember(b.Author, b.Target);
    }
}
