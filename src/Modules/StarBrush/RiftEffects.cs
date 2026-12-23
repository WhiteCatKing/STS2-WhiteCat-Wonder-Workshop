using Godot;

namespace OppressiveCombatUI.Modules.StarBrush;

internal sealed class RiftEffects(Action<Exception> fail, bool remote = false) : IDisposable
{
    private const int MaxTrail = 144;
    private const double TrailLife = .32;
    private readonly record struct Drop(Vector2 Position, double Born);
    private readonly Queue<Drop> trail = new(MaxTrail);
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
    private double now;
    private double? waitingSince;
    private bool mounted, disposed;
    private Vector2? previous;

    public void Mount(TextureRect mask)
    {
        mask.AddChild(tip);
        tip.Material = additive;
        tip.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        mounted = true;
        tip.Draw += DrawTrail;
    }

    public void Reset()
    {
        waitingSince = null;
        trail.Clear();
        previous = null;
    }

    // A fill is a closed excursion: it steps sideways, runs parallel to a
    // recent segment and returns to the pen. A remote frame can end midway
    // through that excursion. Keep the light at the last centre in this case.
    internal static int RemoteTip(Vector2[] points, int start)
    {
        int last = points.Length - 1;
        for (int i = start; i < last; i++)
        {
            var a = points[i];
            var offset = points[i + 1] - a;
            float radius = offset.Length();
            // Native width 4, visible fraction .55, five extra widths at 6x.
            if (radius < .1f || radius > 5.5f + .1f) continue;
            bool tap = i == 0 && i + 2 <= last && Math.Abs(offset.X) < .05f &&
                Math.Abs(a.DistanceTo(points[i + 2]) - radius) < .1f;
            if (!tap && !StartsPass(points, i, offset, radius)) continue;
            int end = Array.IndexOf(points, a, i + 1);
            if (end < 0) return i;
            i = end - 1;
        }
        return last;
    }

    private static bool StartsPass(Vector2[] points, int i, Vector2 offset, float radius)
    {
        // In the ink viewport a network coordinate is rounded by up to .044 px.
        for (int j = i - 1; j >= Math.Max(0, i - 31); j--)
        {
            Vector2 segment = points[j] - points[i];
            float length = segment.Length();
            if (length < .1f || Math.Abs(offset.Dot(segment)) > .1f * (length + radius)) continue;
            if (i + 2 < points.Length &&
                (points[i + 2] - points[j]).DistanceSquaredTo(offset) > .04f) continue;
            if (i + 4 < points.Length)
            {
                var back = points[i + 4] - points[i + 3];
                if (back.Dot(segment) >= 0 || Math.Abs(back.Cross(segment)) > .1f * (length + back.Length()))
                    continue;
            }
            return true;
        }
        return false;
    }

    public int Stroke(Vector2[] points, int previousTip)
    {
        if (points.Length == 0) return -1;
        if (previousTip < 0)
        {
            waitingSince = null;
            previous = null;
        }
        int start = Math.Max(0, previousTip);
        // Locally the whole fill is synchronous, so the last point is always
        // the cursor. Only remote ink can be received in partial batches.
        int end = remote ? RemoteTip(points, start) : points.Length - 1;
        if (end == points.Length - 1) waitingSince = null;
        else if (waitingSince == null || end != start) waitingSince = now;
        else if (now - waitingSince.Value > .15)
        {
            // A lost return point must not stall the rest of this stroke.
            waitingSince = null;
            previous = null;
            return points.Length - 1;
        }
        var a = points[start];
        var diff = points[end] - a;
        float length = diff.Length();
        if (length < .001f) return end;
        var step = diff / length;
        float first = previous.HasValue ? Math.Max(0, 1.2f - a.DistanceTo(previous.Value)) : 0;
        for (float d = Math.Max(first, length - MaxTrail * 1.2f); d <= length; d += 1.2f)
        {
            var p = a + d * step;
            if (trail.Count == MaxTrail) trail.Dequeue();
            trail.Enqueue(new(p, now));
            previous = p;
        }
        return end;
    }

    public void Begin(double seconds) => now = seconds;

    public void Update(TextureRect mask, Vector2 size)
    {
        var offset = new Vector2(mask.FlipH ? mask.Size.X : 0, mask.FlipV ? mask.Size.Y : 0);
        tip.Position = offset;
        tip.Scale = (mask.Size - 2 * offset) / size;
        while (trail.TryPeek(out var head) && now - head.Born >= TrailLife) trail.Dequeue();
        tip.Visible = trail.Count > 0;
        if (tip.Visible) tip.QueueRedraw();
    }

    private void Glow(Node2D layer, Vector2 p, float x, float y, Color color)
    {
        var half = new Vector2(x, y);
        layer.DrawTextureRect(bloom, new(p - half, 2 * half), false, color);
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
        if (mounted && GodotObject.IsInstanceValid(tip)) tip.Draw -= DrawTrail;
        if (GodotObject.IsInstanceValid(tip) && tip.GetParent() == null) tip.QueueFree();
        bloom.Dispose();
        additive.Dispose();
    }
}
