using Godot;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Draws the supplied normal Boss slices in battle UI coordinates.</summary>
internal sealed class PixelBar : IDisposable
{
    private readonly Dictionary<string, ImageTexture> textures = new();

    public void Load()
    {
        try
        {
            Read("boxHud", 5, 5);
            Read("boxLifeBoss", 5, 5);
            Read("lifeBossStartEnd", 1, 10);
            Read("lifeFullBoss", 1, 10);
            Read("fxLineRed", 16, 7);
            Read("fxLineGreen", 16, 7);
            Read("fxPixelWhite", 1, 1);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Read(string key, int width, int height)
    {
        var path = $"assets/images/BossHealthBar/{key}.png";
        using var source = typeof(PixelBar).Assembly.GetManifestResourceStream(path)
            ?? throw new InvalidDataException($"Missing {path}");
        using var data = new MemoryStream();
        source.CopyTo(data);
        using var image = new Image();
        if (image.LoadPngFromBuffer(data.ToArray()) != Error.Ok ||
            image.GetWidth() != width || image.GetHeight() != height)
            throw new InvalidDataException($"Invalid sprite: {path}");
        textures.Add(key, ImageTexture.CreateFromImage(image));
    }

    // Use the two original corner pixels on each axis. Stretch only the middle row/column.
    private static void NineSlice(Control view, Texture2D texture, Rect2 box, float unit, Color tint)
    {
        var edge = 2 * unit;
        ReadOnlySpan<float> src = [0, 2, 3, 5];
        ReadOnlySpan<float> x = [box.Position.X, box.Position.X + edge, box.End.X - edge, box.End.X];
        ReadOnlySpan<float> y = [box.Position.Y, box.Position.Y + edge, box.End.Y - edge, box.End.Y];
        for (int row = 0; row < 3; row++)
        for (int col = 0; col < 3; col++)
        {
            var dest = new Rect2(x[col], y[row], x[col+1] - x[col], y[row+1] - y[row]);
            var tile = new Rect2(src[col], src[row], src[col+1] - src[col], src[row+1] - src[row]);
            view.DrawTextureRectRegion(texture, dest, tile, tint);
        }
    }

    public static Rect2 Bounds(Control view)
    {
        var size = view.Size;
        float zoom = Math.Max(0.001f, view.GetScreenTransform().Scale.Y);
        float Snap(float value) => Mathf.Round(value * zoom) / zoom;
        // Halve the old snapped height, keeping the top edge fixed even at fractional scales.
        float oldHeight = 14 * Math.Max(1 / zoom, Snap(size.Y / 240));
        float width = Snap(size.X * .798f);
        return new Rect2(Snap((size.X - width) * .5f), Snap(size.Y * .106f - oldHeight * .5f), width, oldHeight * .5f);
    }

    public static void DrawDead(Control view, Rect2 box)
    {
        float unit = box.Size.Y / 14;
        view.DrawRect(box, new Color(.08f, .08f, .08f, .82f));
        view.DrawRect(box.Grow(-unit), new Color(.23f, .23f, .23f));
        ReadOnlySpan<byte> tones = [85, 100, 117, 103, 90, 81, 73, 69, 71, 79];
        for (int i = 0; i < tones.Length; i++)
        {
            float value = tones[i] / 255f;
            var strip = new Rect2(box.Position.X + 2 * unit, box.Position.Y + (i + 2) * unit,
                                  box.Size.X - 4 * unit, unit);
            view.DrawRect(strip, new Color(value, value, value));
        }
    }

    public void Draw(Control view, Rect2 box, IReadOnlyList<Bar.Hit> hits, ForegroundPalette palette)
    {
        var size = view.Size;
        if (size.X <= 0 || size.Y <= 0) return;
        // Snap in output pixels, even when the scene uses a scaled logical viewport.
        var output = view.GetViewport().GetFinalTransform() * view.GetGlobalTransformWithCanvas();
        float zoom = Math.Max(0.001f, output.Scale.X);
        float Snap(float value) => Mathf.Round(value * zoom) / zoom;
        float u = box.Size.Y / 14, width = box.Size.X, x = box.Position.X, y = box.Position.Y;
        if (width < 10 * u) return;
        NineSlice(view, textures["boxHud"], new Rect2(x, y, width, 14*u), u, new Color(1,1,1,.4f));
        NineSlice(view, textures["boxLifeBoss"], new Rect2(x+2*u, y+2*u, width-4*u, 10*u), u, Colors.White);

        // Both end caps belong to the measured interval, including at low HP.
        float left = x + 2*u, top = y + 2*u, inner = width - 4*u;
        float Edge(float ratio) => ratio <= 0 ? 0 : Math.Clamp(Snap(inner * ratio), 1/zoom, inner);
        float height = 10*u;
        void Strip(string key, float start, float length)
        {
            if (length > 0)
                view.DrawTextureRect(textures[key], new Rect2(start, top, length, height), false);
        }
        palette.SetRange(left, inner);
        Strip("lifeBossStartEnd", left, u);
        Strip("lifeFullBoss", left + u, inner - 2*u);
        Strip("lifeBossStartEnd", left + inner - u, u);

        foreach (var hit in hits)
        {
            if (hit.Healing) continue;
            // Exact displacement at each 60 Hz reference frame, scaled from the 22-unit sample.
            float n = hit.Age * 60;
            float drop = Snap(.05f * n * (n+1) * height / 22);
            float start = Edge(hit.After);
            float length = Edge(hit.Before) - start;
            if (length <= 0) continue;
            var block = new Rect2(left + start + u, top + drop, length, height);
            view.DrawTextureRect(textures["fxPixelWhite"], block, false,
                new Color(1, 1, 1, 1 - hit.Age / Bar.Hit.FallSeconds));
        }

        foreach (var hit in hits)
        {
            if (hit.Age >= Bar.Hit.FlashSeconds) continue;
            var tint = new Color(1, 1, 1, 1 - hit.Age / Bar.Hit.FlashSeconds);
            var center = new Vector2(left + Edge(hit.After) + u, top + height / 2);
            var line = textures[hit.Healing ? "fxLineGreen" : "fxLineRed"];
            var sizePx = line.GetSize() * (1.5f * height / line.GetHeight());
            view.DrawSetTransform(center, Mathf.Pi / 2, Vector2.One);
            view.DrawTextureRect(line, new Rect2(-sizePx / 2, sizePx), false, tint);
            view.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    public void Dispose()
    {
        foreach (var texture in textures.Values) texture.Dispose();
        textures.Clear();
    }
}
