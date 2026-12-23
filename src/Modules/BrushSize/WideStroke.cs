using Godot;

namespace OppressiveCombatUI.Modules.BrushSize;

// Use the same drawing coordinates the game takes from the mouse. The native
// stroke already contains the centreline. Sweep back over its two sides and
// finish at the tip so the next mouse event continues from the correct point.
internal sealed class WideStroke
{
    private const int MaxSamples = 32;
    private readonly List<Vector2> samples = new(MaxSamples);
    private readonly List<Vector2> path = new(MaxSamples);
    private readonly float radius, toleranceSquared;
    private readonly int pairs;
    private ulong due;
    private bool first = true;

    public WideStroke(Vector2 start, float diameter, float factor, ulong now)
    {
        samples.Add(start);
        radius = diameter * (factor - 1) / 2;
        // Slight overlap keeps the textured pen and the solid sky mask filled.
        pairs = Math.Clamp((int)MathF.Ceiling((factor - 1) / 1.5f), 1, 4);
        toleranceSquared = MathF.Pow(diameter * .28f, 2);
        due = now + 80;
    }

    public void Add(Vector2 p, ulong now)
    {
        if (samples[^1].DistanceSquaredTo(p) < .01f) return;
        if (samples.Count == 1 && !first) due = now + 80;
        samples.Add(p);
    }

    public bool Ready(ulong now) => samples.Count >= MaxSamples ||
        ((first || samples.Count > 1) && now >= due);

    public void Flush(Action<Vector2> draw)
    {
        if (!first && samples.Count == 1) return;
        first = false;
        path.Clear();
        path.Add(samples[0]);
        Simplify(0, samples.Count - 1);
        for (int i = path.Count - 1; i > 0; --i)
            Sweep(path[i], path[i - 1], draw);
        for (int i = 1; i < path.Count; i++) draw(path[i]);
        samples.Clear();
        samples.Add(path[^1]);
    }

    // Simplify only the short auxiliary path, never the original mouse input.
    private void Simplify(int start, int end)
    {
        Vector2 origin = samples[start], delta = samples[end] - origin;
        float length = delta.LengthSquared(), worst = toleranceSquared;
        int split = -1;
        for (int i = start + 1; i < end; i++)
        {
            Vector2 d = samples[i] - origin;
            float t = length == 0 ? 0 : Math.Clamp(d.Dot(delta) / length, 0, 1);
            float error = (d - delta * t).LengthSquared();
            if (error <= worst) continue;
            worst = error;
            split = i;
        }
        if (split < 0) path.Add(samples[end]);
        else
        {
            Simplify(start, split);
            Simplify(split, end);
        }
    }

    // An odd number of passes ends at the opposite endpoint. Rounded ends
    // cover corners and produce a disc even for a stationary click.
    private void Sweep(Vector2 a, Vector2 b, Action<Vector2> draw)
    {
        Vector2 forward = a == b ? Vector2.Right : (b - a).Normalized();
        Vector2 normal = forward.Orthogonal();
        for (int i = -pairs; i <= pairs; ++i)
        {
            float y = radius * i / pairs;
            float x = MathF.Sqrt(Math.Max(0, radius * radius - y * y));
            Vector2 left = a + normal * y - forward * x;
            Vector2 right = b + normal * y + forward * x;
            bool reverse = ((i + pairs) & 1) != 0;
            draw(reverse ? right : left);
            if (right != left) draw(reverse ? left : right);
        }
        draw(b);
    }
}
