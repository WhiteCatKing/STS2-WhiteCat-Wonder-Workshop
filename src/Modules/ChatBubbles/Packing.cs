using Godot;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// A conservative box keeps corners of angular shapes apart. Elliptical
// outlines and inscribed clouds/bursts can still slide diagonally.
internal readonly record struct Footprint(Vector2 Radius, bool Box)
{
    internal float X => Radius.X;
    internal float Y => Radius.Y;
    internal float Support(Vector2 axis) => Box ? Radius.Dot(axis.Abs()) : (Radius * axis).Length();
}

internal static class Packing
{
    private const float Gap = 3;
    private static readonly Vector2[] Axes = Enumerable.Range(0, 32)
        .Select(i => Vector2.FromAngle(i * Mathf.Pi / 32)).ToArray();

    internal static Vector2 Limit(Vector2 p, Footprint radius, Vector2 screen) =>
        p.Clamp(radius.Radius, screen - radius.Radius);

    internal static bool Separate(Vector2 delta, Footprint a, Footprint b, out Vector2 push)
    {
        push = default;
        if (Math.Abs(delta.X) >= a.X + b.X + Gap || Math.Abs(delta.Y) >= a.Y + b.Y + Gap) return false;
        float best = float.MaxValue;
        foreach (var axis in Axes)
        {
            float d = axis.Dot(delta);
            float overlap = a.Support(axis) + b.Support(axis) + Gap - Math.Abs(d);
            if (overlap <= 0) return false;
            if (overlap >= best) continue;
            best = overlap;
            push = (d < 0 ? -axis : axis) * (overlap + .05f);
        }
        return true;
    }

    internal static bool Fit(Vector2[] pos, Footprint[] radii, Vector2 screen, int held = -1, bool compact = true, bool allowCorners = true)
    {
        for (int i = 0; i < pos.Length; i++)
        {
            if (2 * radii[i].X > screen.X || 2 * radii[i].Y > screen.Y) return false;
            pos[i] = Limit(pos[i], radii[i], screen);
        }
        if (Relax(pos, radii, screen, held)) return true;
        if (!compact) return false;

        // A pinned neighbour against an edge must slide along it. First look
        // for the nearest reachable point on any separating support plane.
        if (held >= 0)
        {
            for (int i = 0; i < pos.Length; i++)
            {
                if (i == held || !Separate(pos[i] - pos[held], radii[i], radii[held], out _)) continue;
                float best = float.MaxValue;
                var candidate = pos[i];
                foreach (var n in Axes)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var normal = sign * n;
                    float distance = Gap + .1f + radii[i].Support(n) + radii[held].Support(n);
                    float d = distance - (pos[i] - pos[held]).Dot(normal);
                    var point = Limit(pos[i] + normal * d, radii[i], screen);
                    float left = distance - (point - pos[held]).Dot(normal);
                    if (left > .001f)
                    {
                        if (Math.Abs(point.X - pos[i].X - normal.X * d) > .001f && Math.Abs(normal.Y) > .001f)
                            point.Y += left / normal.Y;
                        else if (Math.Abs(normal.X) > .001f) point.X += left / normal.X;
                        point = Limit(point, radii[i], screen);
                    }
                    float cost = point.DistanceSquaredTo(pos[i]);
                    if (cost >= best || (point - pos[held]).Dot(normal) < distance - .05f) continue;
                    candidate = point;
                    best = cost;
                }
                pos[i] = candidate;
            }
            if (Relax(pos, radii, screen, held)) return true;
        }

        if (!allowCorners) return false;
        // A wall can absorb the entire impulse, especially if the moving bubble
        // traps another one. Try alternative corner assignments before reflowing.
        var seed = (Vector2[])pos.Clone();
        int count = pos.Length - (held >= 0 ? 1 : 0);
        if (count > 4) return false;
        var order = Enumerable.Range(0, pos.Length).Where(i => i != held).ToArray();
        Vector2[]? closest = null;
        float least = float.MaxValue;
        void Place(int index, int used)
        {
            if (index == count)
            {
                var trial = (Vector2[])seed.Clone();
                if (!Relax(trial, radii, screen, held)) return;
                float cost = 0;
                for (int j = 0; j < pos.Length; j++) cost += trial[j].DistanceSquaredTo(pos[j]);
                if (cost < least) { closest = trial; least = cost; }
                return;
            }
            int i = order[index];
            for (int corner = 0; corner < 4; corner++)
            {
                if ((used & (1 << corner)) != 0) continue;
                seed[i] = new((corner & 1) == 0 ? radii[i].X : screen.X - radii[i].X,
                    (corner & 2) == 0 ? radii[i].Y : screen.Y - radii[i].Y);
                Place(index + 1, used | (1 << corner));
            }
        }
        Place(0, 0);
        if (closest == null) return false;
        closest.CopyTo(pos, 0);
        return true;
    }

    private static bool Relax(Vector2[] p, Footprint[] r, Vector2 screen, int held)
    {
        for (int pass = 0; pass < 36; pass++)
        {
            bool clear = true, moved = false;
            for (int i = 0; i < p.Length; i++)
            for (int j = i + 1; j < p.Length; j++)
            {
                if (!Separate(p[j] - p[i], r[i], r[j], out var push)) continue;
                clear = false;
                var a = p[i];
                var b = p[j];
                if (i != held) p[i] = Limit(a - push * (j == held ? 1 : .5f), r[i], screen);
                if (j != held) p[j] = Limit(b + push - (a - p[i]), r[j], screen);
                if (i != held) p[i] = Limit(a - push + (p[j] - b), r[i], screen);
                moved |= p[i] != a || p[j] != b;
            }
            if (clear) return true;
            if (!moved) return false;
        }
        return false;
    }
}
