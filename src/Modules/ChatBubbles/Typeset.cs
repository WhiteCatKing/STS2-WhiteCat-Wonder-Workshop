using Godot;
using System.Globalization;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed record Lettering(string[] Lines, Vector2 Radius, BubbleStyle Style = default)
{
    internal Footprint Bounds(float scale = 1) => new(Radius * scale, Style.Box);
}

internal sealed class Typeset(Func<string, float> measure, float lineHeight)
{
    // No formatting markup. Use grapheme boundaries so combining marks and
    // joined emoji never end up split between two lines.
    internal IEnumerable<Lettering> Options(string text, Vector2 screen, BubbleStyle style = default)
    {
        string[] manual = text.ReplaceLineEndings("\n").Replace('\t', ' ').Split('\n');
        float width = manual.Max(measure);
        float height = manual.Length * lineHeight;
        bool tall = height > width * 5;
        bool wide = width > height * 5;
        if (!wide && !tall && Shape(manual, screen, style) is { } preferred) yield return preferred;

        bool merge = tall || height * 1.56f + 40 > screen.Y;
        var paragraphs = merge ? new[] { string.Join(" ", manual.Where(s => s.Length > 0)) } : manual;
        float total = paragraphs.Sum(measure);
        if (total <= 0 || total * lineHeight > screen.X * screen.Y) yield break;
        var words = paragraphs.Select(p => (Text: p, Breaks: StringInfo.ParseCombiningCharacters(p))).ToArray();
        // Measure short candidate spans, never shape the entire remaining
        // paragraph for every line of every candidate.
        var widths = new Dictionary<string, float>();
        float Width(string s)
        {
            if (!widths.TryGetValue(s, out var value)) widths[s] = value = measure(s);
            return value;
        }
        // Start near 4:3, then consider wider and taller shapes for crowded screens.
        int ideal = Math.Max(1, (int)MathF.Round(MathF.Sqrt(total / (lineHeight * 4 / 3))));
        int maxLines = (int)(screen.Y / lineHeight);
        var variants = new Dictionary<int, (Lettering Art, float Error)>();
        foreach (int rows in Enumerable.Range(1, maxLines).OrderBy(i => Math.Abs(i - ideal)))
        {
            float limit = Math.Min(screen.X, total / rows + .5f);
            var lines = new List<string>();
            foreach (var (p, breaks) in words)
            {
                if (p.Length == 0) lines.Add("");
                for (int start = 0; start < breaks.Length && lines.Count <= maxLines;)
                {
                    int lo = start + 1, hi = Math.Min(start + 8, breaks.Length);
                    int At(int i) => i >= breaks.Length ? p.Length : breaks[i];
                    while (hi < breaks.Length && Width(p[At(start)..At(hi)]) <= limit)
                    {
                        lo = hi;
                        hi = Math.Min(start + 2 * (hi - start), breaks.Length);
                    }
                    while (lo < hi)
                    {
                        int mid = (lo + hi + 1) / 2;
                        if (Width(p[At(start)..At(mid)]) <= limit) lo = mid;
                        else hi = mid - 1;
                    }
                    // Prefer a nearby word boundary for Latin text.
                    if (lo < breaks.Length && char.IsAsciiLetterOrDigit(p[At(lo)]))
                        for (int k = lo; k > start + (lo - start) * .72f; k--)
                            if (char.IsWhiteSpace(p[At(k) - 1])) { lo = k; break; }
                    lines.Add(p[At(start)..At(lo)].TrimEnd());
                    start = lo;
                }
                if (lines.Count > maxLines) break;
            }
            if (lines.Count > maxLines || Shape(lines.ToArray(), screen, style) is not { } art) continue;
            float error = Math.Abs(MathF.Log(lines.Max(measure) / (lineHeight * lines.Count) * .75f));
            if (!variants.TryGetValue(lines.Count, out var old) || error < old.Error) variants[lines.Count] = (art, error);
        }
        foreach (var variant in variants.Values.OrderBy(v => v.Error)) yield return variant.Art;
    }

    private Lettering? Shape(string[] lines, Vector2 screen, BubbleStyle style)
    {
        // Fit the corners of each line inside the ellipse, not just the middle line.
        float h = lines.Length * lineHeight;
        if (style.Box)
        {
            var half = new Vector2(Math.Max(62, lines.Max(measure) * .53f + 26), h * .55f + 24);
            if (style.Shape is Silhouette.Tilt or Silhouette.Torn or Silhouette.Bolt) half *= new Vector2(1.2f, 1.23f);
            return half.X * 2 <= screen.X && half.Y * 2 <= screen.Y ? new(lines, half, style) : null;
        }
        float ry = h * .78f + 20;
        if (ry * 2 > screen.Y) return null;
        float rx = 62;
        for (int i = 0; i < lines.Length; i++)
        {
            float y = Math.Abs((i + .5f) * lineHeight - h * .5f) + lineHeight * .46f;
            rx = Math.Max(rx, (measure(lines[i]) * .56f + 25) / MathF.Sqrt(1 - y * y / (ry * ry)));
        }
        var radius = new Vector2(rx, ry) * (style.Shape switch
        {
            Silhouette.Burst => 1.36f, Silhouette.Cloud => 1.18f, _ => 1f
        });
        return radius.X * 2 <= screen.X && radius.Y * 2 <= screen.Y ? new(lines, radius, style) : null;
    }
}
