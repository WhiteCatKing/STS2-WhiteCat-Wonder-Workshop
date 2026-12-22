using Godot;

namespace OppressiveCombatUI.Modules.StarBrush;

// One cell per 2x2 drawing texels. This field only supplies the halo and
// emission sites. The game's antialiased coverage still cuts out the sky.
internal sealed class RiftField
{
    private const int Radius = 5;
    private static readonly int[] Kernel = MakeKernel();
    private readonly int width, height;
    private readonly int[] slots, light;
    private readonly List<int> occupied = [];
    private readonly byte[] pixels;
    public Vector2I Size { get; }
    public int Count => occupied.Count;
    public bool Dirty { get; private set; } = true;

    public RiftField(Vector2I size)
    {
        Size = size;
        width = (size.X + 1) / 2;
        height = (size.Y + 1) / 2;
        int cells = width * height;
        slots = new int[cells];
        light = new int[cells];
        pixels = new byte[4 * cells];
    }

    private static int[] MakeKernel()
    {
        var weights = new int[(2 * Radius + 1) * (2 * Radius + 1)];
        int i = 0;
        for (int y = -Radius; y <= Radius; y++)
        for (int x = -Radius; x <= Radius; x++)
        {
            int d = x * x + y * y;
            weights[i++] = (int)MathF.Round(26 * MathF.Exp(-d / 2f) + 12 * MathF.Exp(-d / 10f));
        }
        return weights;
    }

    public void Stroke(Vector2[] points, int start, float widthInTexels, bool erase)
    {
        float radius = Math.Max(.76f, widthInTexels * .25f);
        for (int i = Math.Max(1, start); i < points.Length; i++)
        {
            var a = points[i - 1] * .5f;
            var b = points[i] * .5f;
            // Walk the longer axis so a long diagonal costs as much as a straight line.
            bool swap = Math.Abs(a.X - b.X) < Math.Abs(a.Y - b.Y);
            if (swap) { a = new(a.Y, a.X); b = new(b.Y, b.X); }
            if (a.X > b.X) (a, b) = (b, a);
            var delta = b - a;
            float denominator = Math.Max(.000001f, delta.LengthSquared());
            int end = Math.Min(swap ? height : width, (int)MathF.Ceiling(b.X + radius));
            for (int x = Math.Max(0, (int)(a.X - radius)); x < end; x++)
            {
                float t = b.X == a.X ? 0 : Math.Clamp((x + .5f - a.X) / (b.X - a.X), 0, 1);
                float row = Mathf.Lerp(a.Y, b.Y, t);
                int bottom = Math.Min(swap ? width : height, (int)MathF.Ceiling(row + 1.42f * radius));
                for (int y = Math.Max(0, (int)(row - 1.42f * radius)); y < bottom; y++)
                {
                    var c = new Vector2(x + .5f, y + .5f);
                    var closest = a + delta * Math.Clamp((c - a).Dot(delta) / denominator, 0, 1);
                    if (c.DistanceSquaredTo(closest) <= radius * radius)
                        Set(swap ? y : x, swap ? x : y, erase);
                }
            }
        }
    }

    private void Set(int x, int y, bool erase)
    {
        int k = y * width + x;
        bool covered = slots[k] != 0;
        if (covered != erase) return;
        if (erase)
        {
            int last = occupied[^1];
            occupied[slots[k] - 1] = last;
            slots[last] = slots[k];
            occupied.RemoveAt(occupied.Count - 1);
            slots[k] = 0;
        }
        else
        {
            occupied.Add(k);
            slots[k] = occupied.Count;
        }

        // Only a change in coverage contributes light, even at an intersection.
        int sign = erase ? -1 : 1;
        for (int j = Math.Max(-Radius, -y); j <= Math.Min(Radius, height - y - 1); j++)
        for (int i = Math.Max(-Radius, -x); i <= Math.Min(Radius, width - x - 1); i++)
        {
            int cell = k + j * width + i;
            light[cell] += sign * Kernel[(j + Radius) * (2 * Radius + 1) + i + Radius];
            int p = cell * 4;
            pixels[p] = 49;
            pixels[p + 1] = 153;
            pixels[p + 2] = 255;
            pixels[p + 3] = (byte)Math.Min(142, light[cell]);
        }
        Dirty = true;
    }

    public void Upload(ImageTexture texture)
    {
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        if (texture.GetSize() == new Vector2(width, height))
            texture.Update(image);
        else texture.SetImage(image);
        Dirty = false;
    }

    // Sample the ink side and the empty side of the same boundary. Interior
    // sites and sites covered or erased since birth cannot produce a spark.
    public bool Exposed(int from, int to) => slots[from] != 0 && slots[to] == 0;

    public bool Edge(Random random, out int from, out int to, out Vector2 position, out Vector2 normal)
    {
        from = to = 0;
        position = normal = default;
        for (int n = 0; n < 8 && Count != 0; n++)
        {
            from = occupied[random.Next(Count)];
            int x = from % width, y = from / width;
            int dx = random.Next(-1, 2), dy = random.Next(-1, 2);
            if ((uint)(x + dx) >= width || (uint)(y + dy) >= height) continue;
            to = from + dx + dy * width;
            if (!Exposed(from, to)) continue;
            position = new(2 * x + 1 + dx, 2 * y + 1 + dy);
            normal = new Vector2(dx, dy).Normalized();
            return true;
        }
        return false;
    }
}
