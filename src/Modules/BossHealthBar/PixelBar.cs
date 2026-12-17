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
            Read("lifeDecay", 1, 10);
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

    public void Draw(Control view, float hp, float trail, float age, bool healing)
    {
        var size = view.Size;
        if (size.X <= 0 || size.Y <= 0) return;
        // Snap in output pixels, even when the scene uses a scaled logical viewport.
        float zoom = Math.Max(0.001f, view.GetScreenTransform().Scale.Y);
        float Snap(float value) => Mathf.Round(value * zoom) / zoom;
        var u = Math.Max(1 / zoom, Snap(size.Y / 240));
        float width = Snap(size.X * .798f);
        if (width < 10 * u) return;
        float x = Snap((size.X - width) * .5f);
        float y = Snap(size.Y * .106f - 7 * u);
        NineSlice(view, textures["boxHud"], new Rect2(x, y, width, 14*u), u, new Color(1,1,1,.4f));
        NineSlice(view, textures["boxLifeBoss"], new Rect2(x+2*u, y+2*u, width-4*u, 10*u), u, Colors.White);

        float left = x + 3*u, top = y + 2*u, inner = width - 6*u;
        float live = hp >= 1 ? inner : Math.Clamp(Snap(inner * hp), 1/zoom, inner);
        float lag = Snap(inner * trail);
        void Strip(string key, float start, float length)
        {
            if (length > 0)
                view.DrawTextureRect(textures[key], new Rect2(start, top, length, 10*u), false);
        }
        Strip("lifeBossStartEnd", left-u, u);
        Strip("lifeFullBoss", left, live);
        Strip("lifeDecay", left + live, lag - live);
        if (hp >= 1) Strip("lifeBossStartEnd", left + inner, u);

        // No battle RNG or physics: short-lived sparks move only on this control.
        if (age >= .25f) return;
        float t = age / .25f;
        var tint = new Color(1, 1, 1, 1-t);
        float front = Math.Clamp(left + live, left+8*u, left+inner-8*u);
        view.DrawTextureRect(textures[healing ? "fxLineGreen" : "fxLineRed"],
            new Rect2(front-8*u, top+(1.5f-2*t)*u,16*u,7*u), false,tint);
        if (healing) return;
        for (var i = 0; i < 6; i++)
        {
            float dx = (i-2.5f) * (1+4*t);
            float dy = 4 + (i%2 == 0 ? -1 : 1) * (2+t*(3+i%3));
            view.DrawTextureRect(textures["fxPixelWhite"],
                new Rect2(Snap(front+dx*u), Snap(top+dy*u), u, u), false, tint);
        }
    }

    public void Dispose()
    {
        foreach (var texture in textures.Values) texture.Dispose();
        textures.Clear();
    }
}
