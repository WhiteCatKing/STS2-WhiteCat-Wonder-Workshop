using Godot;
using static System.MathF;
using V = Godot.Vector2;
using R = Godot.RenderingServer;
namespace OppressiveCombatUI.Modules.StarBrush;

internal sealed class StarOcean : IDisposable
{
    public const double Seconds = 36;
    readonly Node2D layer;
    readonly CanvasItemMaterial add = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    readonly ImageTexture chroma, sparks, current, veil, dust, far, lucent;
    readonly Patch air = new(80, 45), river = new(128, 12), plane = new(1, 1);
    readonly Patch stars = new(160, 100);
    readonly (float rate, float seed, bool main)[] pulses = new (float, float, bool)[161 * 101];
    const int count = 365;
    readonly Patch lights = new(count);
    readonly (float u, float v, float size, float angle, float spark, float speed, Color color)[] points = new (float, float, float, float, float, float, Color)[count];
    V viewport;
    float phase;
    readonly Action<Exception> fail;
    public StarOcean(Node parent, Func<string, Image> load, Action<Exception> fail)
    {
        this.fail = fail;
        using var artwork = load("Sky");
        (chroma, sparks) = SkyLayers.Separate(artwork);
        ImageTexture Upload(string id)
        {
            using var image = load(id);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }
        current = Upload("Current"); veil = Upload("Veil");
        dust = Upload("Dust"); far = Upload("Far"); lucent = Upload("Lucent");
        layer = new Node2D
        {
            Name = "StarOcean",
            Material = add,
            TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
        };
        var random = new Random(84569);
        float U() => random.NextSingle();
        Color[] palette = [new("ffaafb"), new("abe9ff"), new("c1acff"), new("fff3da"), new("6ebfff")];
        for (int i = 0; i < count; i++)
        {
            float u = U(), v = U(), s = U(), radius = i < 13 ? 49 + 41 * s : 5 + 34 * Pow(s, 5);
            points[i] = (u, v, radius, (U() - .5f) * .71f, U() * Tau, random.Next(15, 26), palette[random.Next(palette.Length)]);
        }
        // Local glints line up with the existing diffraction spikes of the supplied sky.
        (float x, float y, float r, float tilt)[] anchors = [
            (262,251,79,.13f),(1063,144,72,-.06f),(1395,288,83,.20f),
            (2200,167,76,-.16f),(2446,197,54,-.25f),(847,749,74,.09f),
            (87,806,75,-.19f),(464,1093,85,-.17f),(1338,843,67,-.04f),
            (1697,1226,85,.12f),(2374,936,81,.18f),(1869,478,60,0),(1840,592,56,-.17f)
        ];
        for (int i = 0; i < anchors.Length; i++)
        {
            var a = anchors[i];
            points[i] = (a.x / 2560, a.y / 1440, a.r, a.tilt, points[i].spark, points[i].speed, points[i].color);
        }
        BindStars();
        parent.AddChild(layer);
        layer.Draw += Paint;
    }
    public void Animate(V size, double seconds)
    {
        viewport = size;
        phase = (float)((seconds % Seconds) / Seconds);
        layer.QueueRedraw();
    }
    sealed class Patch
    {
        readonly int[] indexes;
        public readonly V[] screen, uv;
        public readonly Color[] tint;
        public readonly int nx, ny;
        public Patch(int width, int height = 0)
        {
            nx = width; ny = height;
            int length = ny == 0 ? 4 * nx : (nx + 1) * (ny + 1);
            screen = new V[length]; uv = new V[length]; tint = new Color[length];
            indexes = new int[6 * nx * Math.Max(ny, 1)];
            for (int i = 0; i < indexes.Length / 6; i++)
            {
                int a = ny == 0 ? 4 * i : i + i / nx, b = ny == 0 ? a + 2 : a + nx + 1;
                int k = i * 6; indexes[k] = a; indexes[k + 1] = a + 1; indexes[k + 2] = b;
                indexes[k + 3] = b; indexes[k + 4] = a + 1; indexes[k + 5] = b + 1;
            }
        }
        public void Draw(Rid target, Texture2D tex)
        {
            R.CanvasItemAddTriangleArray(target, indexes, screen, tint, uv, Array.Empty<int>(), Array.Empty<float>(), tex.GetRid());
        }
    }
    static Color Light(float k) => new(k, k, k, 1);
    // Travel right over exactly one tile each cycle. The shallow shared arc
    // keeps trajectories coherent without bending the diffraction spikes.
    static float Lift(float u, float t) =>
        -.027f * Sin(2 * t) - .011f * Sin(3 * t) + .011f * (Cos(Tau * u + t) - Cos(Tau * u));
    static float Blink(float t, float speed, float seed)
    {
        float wave = .5f + .5f * Sin(speed * t + seed + .37f * Sin(3 * t + seed));
        return Mathf.SmoothStep(.125f, .97f, wave);
    }
    void BindStars()
    {
        for (int j = 0, k = 0; j <= stars.ny; j++)
            for (int i = 0; i <= stars.nx; i++, k++)
            {
                float u = (float)i / stars.nx, v = (j - 5) / 90f;
                stars.uv[k] = new(u, v);
                float a = Tau * u, b = Tau * v;
                int owner = -1;
                float best = 95 * 95;
                for (int n = 0; n < 13; n++)
                {
                    var p = points[n];
                    float dx = (u - p.u) * 2560, dy = (v - p.v) * 1440;
                    float d = dx * dx + dy * dy;
                    if (d < best) { owner = n; best = d; }
                }
                // Each main star and its rays share one independent light curve.
                if (owner >= 0)
                {
                    var p = points[owner];
                    pulses[k] = (p.speed, p.spark, true);
                }
                else
                {
                    float seed = 6 * Sin(5 * a + 3 * b) + 9 * Cos(4 * b - 2 * a) + 7 * Sin(3 * b + 2 * a);
                    pulses[k] = (17 + ((i / 6 + j / 5) % 4), seed, false);
                }
            }
    }
    void PaintStars(Rid canvas, V dim, V origin, float t)
    {
        for (int k = 0; k < stars.uv.Length; k++)
        {
            var uv = stars.uv[k];
            var p = pulses[k];
            float pulse = Blink(t, p.rate, p.seed);
            stars.tint[k] = Light(p.main ? 1.18f * pulse : .022f + 1.48f * pulse);
            stars.screen[k] = origin + dim * new V(uv.X + phase, uv.Y + Lift(uv.X, t));
        }
        stars.Draw(canvas, sparks);
        if (phase > 0)
        {
            for (int k = 0; k < stars.screen.Length; k++) stars.screen[k].X -= dim.X;
            stars.Draw(canvas, sparks);
        }
    }
    void Paint()
    {
        try { PaintFrame(); }
        catch (Exception error) { fail(error); }
    }
    void PaintFrame()
    {
        if (viewport.X <= 0 || viewport.Y <= 0) return;
        Rid canvas = layer.GetCanvasItem();
        float t = phase * Tau;
        // Use a single isotropic screen space independent of map transforms.
        float size = Max(viewport.X / 1920, viewport.Y / 1080);
        V dim = new(1920 * size, 1080 * size), origin = (viewport - dim) * .5f;
        for (int j = 0, k = 0; j <= air.ny; j++)
            for (int i = 0; i <= air.nx; i++, k++)
            {
                float u = (float)i / air.nx, v = (float)j / air.ny;
                // Overscan keeps every corner filled as the colour field moves.
                float a = .050f * Cos(t) + .017f * Sin(7 * u + 4 * v - 2 * t) + .008f * Cos(12 * v - 3 * t);
                float b = .056f * Sin(t) + .024f * Cos(6 * u - 2 * t) + .011f * Sin(9 * u + 6 * v - 3 * t);
                float glow = .942f + .043f * Cos(8 * u + 3 * v - 2 * t) + .024f * Sin(14 * u - 6 * v - 3 * t);
                air.screen[k] = origin + dim * new V(u, v);
                air.uv[k] = new(.08f + .84f * u + a, .096f + .808f * v + b);
                air.tint[k] = Light(glow);
            }
        air.Draw(canvas, chroma);
        PaintStars(canvas, dim, origin, t);
        for (int i = 0; i < 4; i++)
        {
            var p = new V(i % 2, i / 2);
            plane.screen[i] = p * dim + origin;
            plane.uv[i] = p * new V(1.82f, 1.58f) - new V(phase, .036f * Sin(2 * t));
            plane.tint[i] = Light(.43f + .052f * Cos(6 * t));
        }
        plane.Draw(canvas, far);
        // Streams travel exact integral texture periods per loop.
        for (int pass = 0; pass < 5; pass++)
        {
            for (int i = 0; i <= river.nx; i++)
            {
                float x = (float)i / river.nx;
                float bend = Sin(7.2f * x - .72f + .25f * Sin(t));
                float y = .84f - .7f * x - .111f * bend + .037f * Sin(x * 9 - t) + .012f * Cos(x * 17 - 2 * t);
                float drift = .088f * Cos(x * 7.8f + t);
                float width = .335f + .06f * Sin(9 * x - t);
                float offset = 1.13f * x - phase;
                float strength = .71f;
                switch (pass)
                {
                    case 0: y += .32f + drift * 1.3f; width = .48f; offset = 1.31f * x - phase + .07f; strength = .47f; break;
                    case 1: y -= .345f + drift; width = .39f; offset = 1.69f * x - phase + .27f; strength = .49f; break;
                    case 3: y += drift; width *= .8f; offset = 1.69f * x - phase + .32f; strength = .77f; break;
                    case 4: y += drift * .63f; width *= .78f; offset = 1.22f * x - phase + .75f; strength = .46f; break;
                }
                for (int j = 0; j <= river.ny; j++)
                {
                    float f = (float)j / river.ny;
                    int k = i + j * (river.nx + 1);
                    river.screen[k] = origin + dim * new V(x, y + (2 * f - 1) * width);
                    river.uv[k] = new(offset + .029f * Sin(x * 10 + 3 * f - t), f);
                    river.tint[k] = Light(strength);
                }
            }
            river.Draw(canvas, pass == 2 ? current : pass == 4 ? dust : veil);
        }
        for (int i = 0; i < count; i++)
        {
            var p = points[i];
            float pulse = Blink(t, p.speed, p.spark);
            float intensity = 1.05f * pulse * Min(1, p.size / 16 + .28f);
            float x = p.u + phase;
            float y = p.v + Lift(p.u, t);
            if (i >= 13)
            {
                x += .009f * Cos(2 * t + p.spark);
                y += .014f * Sin(2 * t + p.spark);
                intensity *= .82f;
            }
            x -= Floor(x); y -= Floor(y);
            intensity *= Mathf.SmoothStep(0, .014f, Min(x, 1 - x));
            V c = origin + dim * new V(x, y);
            V dx = V.FromAngle(p.angle) * size * p.size * (.66f + .58f * pulse), dy = new(-dx.Y, dx.X);
            for (int q = 0; q < 4; q++)
            {
                int k = i * 4 + q;
                lights.screen[k] = c + (q % 2 * 2 - 1) * dx + (q / 2 * 2 - 1) * dy;
                lights.uv[k] = new(q % 2, q / 2);
                lights.tint[k] = new Color(p.color * intensity, 1f);
            }
        }
        lights.Draw(canvas, lucent);
    }
    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(layer)) { layer.Draw -= Paint; layer.QueueFree(); }
        foreach (var texture in new[] { chroma, sparks, current, veil, dust, far, lucent }) texture.Dispose();
        add.Dispose();
    }
}