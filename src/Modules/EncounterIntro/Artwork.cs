using System.Text;
using Godot;

namespace OppressiveCombatUI.Modules.EncounterIntro;

// All drawing is done on a Node2D. No GUI hit targets or focusable controls.
internal sealed class Artwork : IDisposable
{
    private readonly ImageTexture texture;
    private readonly FontVariation? font;
    private readonly FontFile? runes;
    private readonly Caption text;

    internal static byte[] Bytes(string path)
    {
        using var source = typeof(Artwork).Assembly.GetManifestResourceStream("assets/" + path)
            ?? throw new InvalidDataException(path);
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return buffer.ToArray();
    }

    internal Artwork(Caption caption, string language)
    {
        text = caption;
        string path = "images/EncounterIntro/" + text.ImageKey + ".png";
        var rendered = typeof(Artwork).Assembly.GetManifestResourceInfo("assets/" + path) != null;
        using var image = new Image();
        if (image.LoadPngFromBuffer(Bytes(rendered ? path : "images/EncounterIntro/shadow.png")) != Error.Ok)
            throw new InvalidDataException(path);
        image.Convert(Image.Format.Rgba8);
        image.GenerateMipmaps();
        texture = ImageTexture.CreateFromImage(image);
        if (rendered) return;

        var file = language switch
        {
            "zhs" => "zhs/NotoSansMonoCJKsc-Regular.otf",
            "zht" => "zht/NotoSansMonoCJKtc-Regular.otf",
            "jpn" => "jpn/NotoSansCJKjp-Bold.otf",
            "kor" => "kor/GyeonggiCheonnyeonBatangBold.ttf",
            "ara" => "ara/alyamama_bold.ttf",
            "tha" => "tha/CSChatThaiUI.ttf",
            _ => "rus/FiraSansExtraCondensed-Bold.ttf"
        };
        font = new FontVariation
        {
            BaseFont = GD.Load<Font>("res://fonts/" + file) ?? ThemeDB.FallbackFont,
            VariationEmbolden = language is "zhs" or "zht" ? 0.55f : .12f
        };
        if (language is not ("ara" or "tha")) font.SpacingGlyph = 2;
        runes = new FontFile { Data = Bytes("fonts/EncounterIntro/EndfieldByButan.ttf") };
    }

    internal void Paint(Node2D view)
    {
        if (font == null)
        {
            view.DrawTexture(texture, -texture.GetSize() / 2);
            return;
        }

        bool two = text.Second.Length != 0;
        int mainSize = Fit(text.Title, two ? 199 : 267, 1600);
        int smallSize = two ? Fit(text.Second, Math.Min(117, (int)(mainSize * .65f)), 1490) : 0;
        float width = Math.Max(Width(text.Title, mainSize), two ? Width(text.Second, smallSize) : 0);
        float height = mainSize + smallSize + 44;
        var shadowSize = new Vector2(Math.Max(400, width * 1.2f), height);
        view.DrawTextureRect(texture, new Rect2(-shadowSize / 2 + new Vector2(0, height * .2f), shadowSize), false);
        float y = -height * .56f;
        DrawLine(view, text.Title, y, mainSize);
        y += mainSize;
        if (two)
        {
            DrawLine(view, text.Second, y, smallSize);
            y += smallSize;
        }
        var (upper, lower) = RuneRows(text.Title + text.Second);
        DrawRunes(view, upper, y + 19, 1);
        DrawRunes(view, lower, y + 40, .62f);
    }

    private float Width(string line, int size) => font!.GetStringSize(line, fontSize: size).X;

    private int Fit(string line, int size, float limit)
    {
        float width = Width(line, size);
        return width <= limit ? size : Math.Max(1, (int)(size * limit / width));
    }

    private void DrawLine(Node2D view, string line, float top, int size)
    {
        var baseline = top + (size + font!.GetAscent(size) - font.GetDescent(size)) / 2;
        view.DrawString(font, new Vector2(-Width(line, size) / 2, baseline), line, fontSize: size);
    }

    // Keep the two-row ornament for arbitrary scripts without shipping a dictionary.
    private static (string,string) RuneRows(string line)
    {
        var letters = new StringBuilder();
        foreach (char c in line.Normalize(NormalizationForm.FormD).ToUpperInvariant())
        {
            if (c is >= 'A' and <= 'Z') letters.Append(c);
            else if (char.IsLetterOrDigit(c))
            {
                letters.Append((char)('A' + c / 26 % 26));
                letters.Append((char)('A' + c % 26));
            }
            if (letters.Length >= 52) break;
        }
        if (letters.Length == 0) letters.Append("X");
        string raw = letters.ToString();
        while (letters.Length < 12 || letters.Length % 4 != 0) letters.Append(raw[letters.Length % raw.Length]);
        var rows = new[] { new StringBuilder(), new StringBuilder() };
        for (int i = 0; i < letters.Length; i++) rows[i / 2 % 2].Append(letters[i]);
        return (rows[0].ToString(), rows[1].ToString());
    }

    private void DrawRunes(Node2D view, string line, float baseline, float alpha)
    {
        float width = runes!.GetStringSize(line, fontSize: 29).X;
        view.DrawString(runes, new Vector2(-width / 2, baseline), line, fontSize: 29,
            modulate: new Color(1, 1, 1, alpha));
    }

    public void Dispose()
    {
        texture.Dispose();
        font?.Dispose();
        runes?.Dispose();
    }
}
