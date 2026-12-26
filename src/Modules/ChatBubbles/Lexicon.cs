using System.Text;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Lexicon
{
    private record struct Entry(string Code, string Text, int Weight, string? Reading);
    private readonly Dictionary<string, List<Entry>> index = new(StringComparer.Ordinal);
    private static readonly Lazy<Task<Lexicon>> Pin = Load("pin"), Nine = Load("nine"), Wubi = Load("wubi"), Stroke = Load("stroke");
    private static Lazy<Task<Lexicon>> Load(string kind) => new(() => Task.Run(() => new Lexicon(kind)));
    internal static Task<Lexicon> For(string kind) => (kind switch
    {
        "nine" => Nine,
        "wubi" => Wubi,
        "stroke" => Stroke,
        _ => Pin
    }).Value;

    internal static IEnumerable<string> Rows(string file)
    {
        using var reader = new StreamReader(typeof(Lexicon).Assembly.GetManifestResourceStream("assets/ChatBubbles/" + file)!, Encoding.UTF8);
        while (reader.ReadLine() is string row)
            if (row.Length > 0 && row[0] != '#') yield return row;
    }

    private static readonly Lazy<Dictionary<char, char>> Traditional = Map("STCharacters.txt"), Simplified = Map("TSCharacters.txt");
    private static Lazy<Dictionary<char, char>> Map(string file) => new(() =>
        Rows(file).Where(s => s.Length > 2 && s[1] == '\t' && !char.IsSurrogate(s[2]))
            .GroupBy(s => s[0]).ToDictionary(g => g.Key, g => g.First()[2]));
    internal static string ConvertText(string s, bool traditional) =>
        traditional ? new string(s.Select(c => Traditional.Value.GetValueOrDefault(c, c)).ToArray()) : s;

    internal static string SpeechText(string text, string language)
    {
        if (language is not ("zhs" or "zht")) return text;
        string simplified = new string(text.Select(c => Simplified.Value.GetValueOrDefault(c, c)).ToArray())
            .Replace("格档", "格挡", StringComparison.Ordinal);
        return ConvertText(simplified, language == "zht");
    }

    internal static char Digit(char c) => c is >= 'a' and <= 'z' ? "22233344455566677778889999"[c - 'a'] : c;

    private Lexicon(string kind)
    {
        void Add(string code, string text, int weight)
        {
            string? reading = kind == "nine" ? code : null;
            code = code.Replace(" ", "").Replace("ü", "v");
            if (code.Length == 0 || code.Any(c => c < 'a' || c > 'z')) return;
            if (kind == "nine") code = new string(code.Select(Digit).ToArray());
            var entry = new Entry(code, text, weight, reading);
            string key = code[..Math.Min(3, code.Length)];
            if (!index.TryGetValue(key, out var list)) index[key] = list = [];
            list.Add(entry);
        }
        var common = kind == "stroke" ? Rows("chars").Select(s => s.Split('\t'))
            .Where(fields => fields.Length > 2).GroupBy(fields => fields[0])
            .ToDictionary(g => g.Key, g => g.Max(a => int.TryParse(a[2], out var n) ? n : 0)) : null;
        void Table(string name)
        {
            foreach (string row in Rows(name))
            {
                string[] parts = row.Split('\t');
                if (parts.Length < 2) continue;
                int.TryParse(parts.ElementAtOrDefault(2), out int w);
                if (name == "base" && w < 140) continue;
                if (name == "stroke")
                {
                    if (parts[0].Length != 1 || parts[0][0] is < '\u3400' or > '\u9fff') continue;
                    w = common!.GetValueOrDefault(parts[0]);
                }
                Add(parts[1], parts[0], w);
            }
        }
        if (kind is "stroke" or "wubi") Table(kind);
        else
        {
            Table("chars");
            Table("base");
            Table("cyime_spoken_phrases.tsv");
            int rank = 0;
            foreach (var (pinyin, word) in Rows("glide_pinyin.txt").Zip(Rows("glide_pinyin_words.txt")))
                Add(pinyin, word, 2000000 / (++rank));
            foreach (var term in new[]{"你好 nihao","截图 jietu","我也 woye","格挡 gedang","我给你格挡 wogeinigedang",
                "等一下 dengyixia","我来 wolai","打左边 dazuobian","打右边 dayoubian","先别结束 xianbiejieshu",
                "好 hao","杀戮尖塔 shalujianta","药水 yaoshui","谢谢 xiexie","救我 jiuwo"})
            {
                var parts = term.Split(' ');
                Add(parts[1], parts[0], 4000000);
            }
        }
        foreach (var bucket in index.Values) bucket.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        // Keep small prefix lists for the first two taps of longer words.
        foreach (var (key, bucket) in index.ToArray())
        {
            if (key.Length < 3) continue;
            for (int i = 1; i <= 2; i++)
            {
                if (!index.TryGetValue(key[..i], out var shortList)) index[key[..i]] = shortList = [];
                shortList.AddRange(bucket.Take(12));
            }
        }
        foreach (var (key, bucket) in index)
            if (key.Length < 3) bucket.Sort((a, b) => b.Weight.CompareTo(a.Weight));
    }

    internal string? Reading(string code) => index.GetValueOrDefault(code[..Math.Min(3, code.Length)])?
        .Find(e => e.Code == code).Reading;

    internal string[] Find(string code, bool segment)
    {
        if (code.Length == 0) return [];
        List<Entry>? Bucket(string part) => index.GetValueOrDefault(part[..Math.Min(part.Length, 3)]);
        var hit = Bucket(code);
        var result = new List<string>();
        if (hit != null)
            result.AddRange(hit.Where(e => e.Code == code).Take(120).Select(e => e.Text));
        if (segment && code.Length >= 3)
        {
            var best = new (double score, string? text)[code.Length + 1];
            best[0] = (0, "");
            for (int i = 0; i < code.Length; i++)
            {
                if (best[i].text == null) continue;
                for (int n = 1; n <= Math.Min(16, code.Length - i); n++)
                {
                    string part = code.Substring(i, n);
                    if (Bucket(part) is not { } list) continue;
                    var e = list.Find(e => e.Code == part);
                    if (e.Text == null) continue;
                    double score = best[i].score + Math.Log(e.Weight + 1) - 20;
                    if (best[i + n].text == null || best[i + n].score < score)
                        best[i + n] = (score, best[i].text + e.Text);
                }
            }
            if (best[^1].text is { } phrase) result.Add(phrase);
        }
        if (hit != null)
            result.AddRange(hit.Where(e => e.Code.Length > code.Length && e.Code.StartsWith(code, StringComparison.Ordinal))
                .Take(150).Select(e => e.Text));
        return result.Distinct().Take(120).ToArray();
    }
}
