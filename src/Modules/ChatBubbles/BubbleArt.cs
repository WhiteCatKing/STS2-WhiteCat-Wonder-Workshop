using Godot;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// The same contours drive the selector, preview, click mask and in-game balloons.
// All points are relative to the center of the text, in unscaled UI units.
internal static class BubbleArt
{
    internal static Vector2[] Body(Silhouette shape, Vector2 r)
    {
        var points = new List<Vector2>(80);
        void Arc(Vector2 c, Vector2 radius, float start, float length, int steps)
        {
            for (int i = 0; i < steps; i++)
                points.Add(c + Vector2.FromAngle(start + length * i / steps) * radius);
        }
        switch (shape)
        {
            case Silhouette.Oval:
            case Silhouette.Swoop:
                Arc(default, r, 0, Mathf.Tau, 80);
                break;
            case Silhouette.Cloud:
                // Alternating lobes with soft crests and distinct valleys.
                for (int i = 0; i < 8; i++)
                {
                    float a = (i - .46f) * Mathf.Tau / 8;
                    var first = Vector2.FromAngle(a) * .86f;
                    var last = Vector2.FromAngle(a + Mathf.Pi / 4) * .86f;
                    var mid = Vector2.FromAngle(a + Mathf.Pi / 8);
                    float lift = i % 2 == 0 ? .202f : .142f;
                    for (int k = 0; k < 12; k++)
                    {
                        float t = Mathf.Pi * k / 12;
                        var edge = first.Lerp(last, (1 - MathF.Cos(t)) / 2);
                        points.Add((edge + mid * (lift * MathF.Sin(t))) * r);
                    }
                }
                break;
            case Silhouette.Burst:
                for (int i = 0; i < 20; i++)
                    points.Add(Vector2.FromAngle((i - .37f) * Mathf.Pi / 10) * r * (i % 2 == 0 ? 1f : .756f));
                break;
            case Silhouette.Torn:
                return Scaled([new(-1,-1),new(.91f,-1),new(.91f,-.12f),new(.79f,.02f),
                    new(.94f,.34f),new(.87f,.52f),new(1,.86f),new(.53f,.84f),new(.42f,1),
                    new(-.25f,.81f),new(-.39f,.93f),new(-1,.93f)],r);
            case Silhouette.Tilt:
                return Scaled([new(-1,-.81f),new(.52f,-.84f),new(.45f,-1),new(1,-.78f),
                    new(.98f,.78f),new(-.79f,1)],r);
            case Silhouette.Bolt:
                return Scaled([new(-.98f,-1),new(1,-.94f),new(.99f,.92f),new(-.68f,1),new(-1,.71f)],r);
            default:
                float corner = Math.Min(r.X,r.Y) * (shape == Silhouette.Cushion ? .60f : .31f);
                var c = r - Vector2.One * corner;
                for (int i = 0; i < 4; i++)
                {
                    var pivot = new Vector2(i is 0 or 3 ? c.X : -c.X, i < 2 ? c.Y : -c.Y);
                    Arc(pivot, Vector2.One * corner, i * Mathf.Pi / 2, Mathf.Pi / 2, 10);
                    points.Add(pivot + Vector2.FromAngle((i+1) * Mathf.Pi / 2) * corner);
                }
                break;
        }
        return points.ToArray();
    }

    private static Vector2[] Scaled(Vector2[] points, Vector2 radius)
    {
        for (int i = 0; i < points.Length; i++) points[i] *= radius;
        return points;
    }

    internal readonly record struct Outline(Vector2[] Fill, Vector2[] Stroke, (Vector2 Center, float Radius)[] Dots);

    internal static Outline Trace(Vector2[] body, Vector2 r, Silhouette shape, Vector2 tip)
    {
        Vector2[] fill = body;
        (Vector2, float)[] dots = [];
        if (tip.LengthSquared() > 1 && !Geometry2D.IsPointInPolygon(tip, body))
        {
            var axis = tip.Normalized();
            var across = new Vector2(-axis.Y,axis.X);
            float edge = 1 / (axis / r).Length();
            float span = Math.Min(34, .45f / (across / r).Length());
            float length = Math.Max(0, tip.Length() - edge);
            if (shape == Silhouette.Cloud)
            {
                int count = Math.Clamp((int)(length / 48) + 3, 3, 10);
                dots = new (Vector2,float)[count];
                for (int i = 0; i < count; i++)
                {
                    float t = i / (count - .25f);
                    float radius = Math.Min(2.8f + t * 10, length / count * .36f);
                    dots[i] = (tip - axis * (length * t) + across * (MathF.Sin(t * 5) * radius), radius);
                }
            }
            else
            {
                var tail = Tail(shape, tip, axis * edge, across * span, length);
                // Union before outlining keeps the join open and avoids a darker
                // patch where two translucent fills would otherwise overlap.
                var merged = Geometry2D.MergePolygons(body,tail);
                if (merged.Count > 0) fill = merged[0];
            }
        }
        var inset = Geometry2D.OffsetPolygon(fill,-5,Geometry2D.PolyJoinType.Round);
        var stroke = inset.Count == 0 ? Array.Empty<Vector2>() : inset.MaxBy(p => p.Length)!;
        return new(fill,stroke,dots);
    }

    private static Vector2[] Tail(Silhouette shape, Vector2 tip, Vector2 neck, Vector2 side, float length)
    {
        float reach = Mathf.Clamp(length / 60, 0, 1);
        var start = neck * .46f;
        if (shape is Silhouette.Bolt or Silhouette.Tilt && length > 32)
        {
            var kink = neck.Lerp(tip,.48f);
            side *= Math.Max(.88f,reach);
            return [start - side * 1.15f, kink - side * 1.45f, kink - side * .40f, tip,
                kink + side * 1.45f, kink + side * .50f, start + side * 1.15f];
        }
        if (shape is Silhouette.Oval or Silhouette.Burst or Silhouette.Torn)
            return [start - side,tip,start + side];

        if (shape == Silhouette.Corner) start += side * 1.1f;
        float bend = shape switch
        {
            Silhouette.Corner => 1.3f,
            Silhouette.Swoop => -1.15f,
            Silhouette.Cushion => 0,
            _ => .85f
        };
        float pinch = shape == Silhouette.Cushion ? .75f : .2f;
        var path = new Vector2[25];
        for (int i = 0; i < 12; i++)
        {
            float t = i / 12f;
            var mid = start.Lerp(tip,t) + side * (bend * reach * 4 * t * (1-t));
            var width = side * ((1-t) * (1 - pinch * t));
            path[i] = mid - width;
            path[24-i] = mid + width;
        }
        path[12] = tip;
        return path;
    }

    // Rasterize a small mask once per new message, never while dragging.
    internal static Bitmap Mask(Vector2[] body, Vector2 radius)
    {
        const int size = 128;
        using var image = Image.CreateEmpty(size,size,false,Image.Format.Rgba8);
        var points = body.Select(p => (p / radius + Vector2.One) * (size / 2)).ToArray();
        List<float> crossings = [];
        for (int y = 0; y < size; y++)
        {
            float row = y + .5f;
            crossings.Clear();
            var a = points[^1];
            foreach (var b in points)
            {
                if ((a.Y > row) != (b.Y > row)) crossings.Add(a.X + (b.X-a.X) * (row-a.Y) / (b.Y-a.Y));
                a = b;
            }
            crossings.Sort();
            for (int i = 1; i < crossings.Count; i += 2)
            {
                int x = Math.Max(0,Mathf.RoundToInt(crossings[i-1]));
                int end = Math.Min(size,Mathf.RoundToInt(crossings[i]));
                if (end > x) image.FillRect(new Rect2I(x,y,end-x,1),Colors.White);
            }
        }
        var mask = new Bitmap();
        mask.CreateFromImageAlpha(image);
        return mask;
    }
}
