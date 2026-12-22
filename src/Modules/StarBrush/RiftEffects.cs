using Godot;
using static System.MathF;

namespace OppressiveCombatUI.Modules.StarBrush;

internal sealed class RiftEffects(Action<Exception> fail) : IDisposable
{
    private const int MaxSparks = 6, MaxTrail = 144;
    private const double TrailLife = .32;
    private readonly record struct Drop(Vector2 Position, double Born);
    private readonly record struct Spark(int From, int To, Vector2 Origin, Vector2 Normal,
        double Born, float Life, float Distance, float Radius, float Phase);

    private readonly Random random = new();
    private readonly List<Spark> sparks = new(MaxSparks);
    private readonly Queue<Drop> trail = new(MaxTrail);
    private readonly Node2D root = new() { Name = "OCU_Rift", ShowBehindParent = true };
    private readonly Node2D halo = new() { Name = "Aura", Scale = Vector2.One * 2 };
    private readonly ImageTexture lightMap = new();
    private readonly Node2D motes = new() { Name = "Stardust" };
    private readonly Node2D tip = new() { Name = "OCU_Trail" };
    private readonly CanvasItemMaterial additive = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    private readonly GradientTexture2D bloom = new()
    {
        Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new(.5f, .5f), FillTo = new(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0, .18f, .45f, .76f, 1],
            Colors = [Colors.White, new(1,1,1,.81f), new(1,1,1,.33f), new(1,1,1,.065f), new(1,1,1,0)]
        }
    };
    private RiftField field = null!;
    private double now, last;
    private float carry;
    private bool mounted, disposed;
    private Vector2? previous;

    public void Mount(TextureRect mask)
    {
        mask.AddChild(root);
        root.AddChild(halo);
        root.AddChild(motes);
        mask.AddChild(tip);
        motes.Material = tip.Material = additive;
        root.TextureFilter = tip.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        mounted = true;
        halo.Draw += DrawHalo;
        motes.Draw += DrawSparks;
        tip.Draw += DrawTrail;
    }

    public void Reset(Vector2I size)
    {
        field = new RiftField(size);
        sparks.Clear();
        trail.Clear();
        previous = null;
        carry = 0;
    }

    public void Stroke(Vector2[] points, int start, float width, bool erase, bool live)
    {
        field.Stroke(points, start, width, erase);
        if (erase)
        {
            trail.Clear();
            previous = null;
            return;
        }
        if (!live) return;
        if (start == 0) previous = null;
        // Sample by distance, so slow strokes cannot stack dozens of lights
        // at the tip. Disconnected strokes never acquire a connecting segment.
        for (int i = Math.Max(start, 1); i < points.Length; i++)
        {
            var a = points[i - 1];
            var diff = points[i] - a;
            float length = diff.Length();
            if (length < .001f) continue;
            var step = diff / length;
            float first = previous.HasValue ? Math.Max(0, 1.2f - a.DistanceTo(previous.Value)) : 0;
            for (float d = Math.Max(first, length - MaxTrail * 1.2f); d <= length; d += 1.2f)
            {
                var p = a + d * step;
                if (trail.Count == MaxTrail) trail.Dequeue();
                trail.Enqueue(new(p, now));
                previous = p;
            }
        }
    }

    public void Begin(double seconds) => now = seconds;

    public void Update(TextureRect mask)
    {
        float dt = (float)Math.Clamp(now - last, 0, .1);
        last = now;
        var offset = new Vector2(mask.FlipH ? mask.Size.X : 0, mask.FlipV ? mask.Size.Y : 0);
        root.Position = tip.Position = offset;
        root.Scale = tip.Scale = (mask.Size - 2 * offset) / (Vector2)field.Size;
        // Submit the halo with the Line2D mesh, never one frame ahead of the ink.
        if (field.Dirty) halo.QueueRedraw();
        halo.Visible = field.Count != 0;
        halo.SelfModulate = new Color(1, 1, 1, .11f + .016f * Sin((float)(now % 4) * Tau / 4));
        while (trail.TryPeek(out var head) && now - head.Born >= TrailLife) trail.Dequeue();
        tip.Visible = trail.Count > 0;
        if (tip.Visible) tip.QueueRedraw();

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            if (now - s.Born >= s.Life || !field.Exposed(s.From, s.To)) sparks.RemoveAt(i);
        }

        // Bound both emission and retries. A filled sheet has no internal edges.
        carry += dt * Math.Clamp(field.Count * .0035f, 1.2f, 4f);
        int requested = (int)carry;
        carry -= requested;
        for (int i = 0; i < requested && field.Count > 0 && sparks.Count < MaxSparks; i++)
        {
            if (!field.Edge(random, out int from, out int to, out var p, out var normal)) continue;
            float q = random.NextSingle();
            sparks.Add(new(from, to, p, normal, now, .64f + .73f * random.NextSingle(),
                3 + 5 * random.NextSingle(), .35f + .34f * q, random.NextSingle() * Tau));
        }
        motes.Visible = sparks.Count > 0;
        if (motes.Visible) motes.QueueRedraw();
    }

    private void Glow(Node2D layer, Vector2 p, float x, float y, Color color)
    {
        var half = new Vector2(x, y);
        layer.DrawTextureRect(bloom, new(p - half, 2 * half), false, color);
    }

    private void DrawHalo()
    {
        try
        {
            if (field.Dirty) field.Upload(lightMap);
            halo.DrawTexture(lightMap, Vector2.Zero);
        }
        catch (Exception error) { fail(error); }
    }

    private void DrawSparks()
    {
        try
        {
            foreach (var s in sparks)
            {
                float t = (float)((now - s.Born) / s.Life);
                float light = Mathf.SmoothStep(0, .16f, t) * (1 - Mathf.SmoothStep(.36f, 1, t));
                float travel = t * (1.5f - .5f * t);
                var p = s.Origin + s.Normal * (travel * s.Distance)
                    + s.Normal.Orthogonal() * (1.5f * t * Sin(s.Phase + t * 4));
                float r = s.Radius * (1.26f - .46f * t);
                Glow(motes, p, r * 2, r * 2, new(.16f, .54f, 1, light * .12f));
                Glow(motes, p, r, r, new(.48f, .83f, 1, light * .42f));
            }
        }
        catch (Exception error) { fail(error); }
    }

    private void DrawTrail()
    {
        try
        {
            int i = 0;
            foreach (var drop in trail)
            {
                float t = (float)((now - drop.Born) / TrailLife);
                float fade = (1 - t) * Mathf.SmoothStep(0, .45f, ++i / (float)trail.Count);
                float r = .9f + 1.95f * fade;
                Glow(tip, drop.Position, r * 3.8f, r * 3.8f, new(.32f - .24f * fade, .09f, 1, .11f * fade));
                Glow(tip, drop.Position, r, r, new(.98f - .78f * fade, .04f + .48f * fade * fade, 1, .73f * fade));
            }
            if (previous is { } p && trail.Count != 0)
            {
                float light = 1 - (float)((now - trail.Last().Born) / TrailLife);
                Glow(tip, p, 12, 12, new(.21f, .61f, 1, .61f * light));
                Glow(tip, p, 8, .95f, new(.9f, .86f, 1, light));
                Glow(tip, p, .95f, 8, new(.9f, .86f, 1, light));
            }
        }
        catch (Exception error) { fail(error); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (mounted && GodotObject.IsInstanceValid(halo)) halo.Draw -= DrawHalo;
        if (mounted && GodotObject.IsInstanceValid(motes)) motes.Draw -= DrawSparks;
        if (mounted && GodotObject.IsInstanceValid(tip)) tip.Draw -= DrawTrail;
        lightMap.Dispose();
        foreach (var node in new Node2D[] { root, tip, halo, motes })
            if (GodotObject.IsInstanceValid(node) && node.GetParent() == null) node.QueueFree();
        bloom.Dispose();
        additive.Dispose();
    }
}
