using System.Text;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Lexicon
{
    private record struct Entry(string Code, string Text, int Weight, string? Reading);
    private readonly Dictionary<int, List<Entry>> index = [];
    private readonly Dictionary<int, string[]> completions = [];
    private static int Prefix(ReadOnlySpan<char> code)
    {
        int key = 0;
        for (int i = 0; i < Math.Min(3, code.Length); i++) key = (key << 8) | code[i];
        return key;
    }

    // Buckets are ordered by code and then by descending frequency. Use a span
    // so attempting every possible syllable never creates temporary strings.
    private static int LowerBound(List<Entry> entries, ReadOnlySpan<char> code)
    {
        int lo = 0, hi = entries.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (entries[mid].Code.AsSpan().SequenceCompareTo(code) < 0) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }
    private Entry Exact(ReadOnlySpan<char> code)
    {
        if (!index.TryGetValue(Prefix(code), out var list)) return default;
        int at = LowerBound(list, code);
        return at < list.Count && list[at].Code.AsSpan().SequenceEqual(code) ? list[at] : default;
    }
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

    // Read the letter groups like a phone and the digits like a PC numpad.
    internal const string Keypad = "789456123";
    internal static char Digit(char c) => c is >= 'a' and <= 'z'
        ? "88899944455566611112223333"[c - 'a'] : c;

    private Lexicon(string kind)
    {
        void Add(ReadOnlySpan<char> code, ReadOnlySpan<char> text, int weight)
        {
            Span<char> buffer = code.Length <= 256 ? stackalloc char[code.Length] : new char[code.Length];
            int n = 0;
            foreach (var raw in code)
            {
                if (raw == ' ') continue;
                char c = raw == 'ü' ? 'v' : raw;
                if (c is < 'a' or > 'z') return;
                buffer[n++] = kind == "nine" ? Digit(c) : c;
            }
            if (n == 0) return;
            var entry = new Entry(new string(buffer[..n]), text.ToString(), weight, kind == "nine" ? code.ToString() : null);
            var key = Prefix(buffer[..n]);
            if (!index.TryGetValue(key, out var list)) index[key] = list = [];
            list.Add(entry);
        }
        var common = kind == "stroke" ? Rows("chars").Select(s => s.Split('\t'))
            .Where(fields => fields.Length > 2).GroupBy(fields => fields[0])
            .ToDictionary(g => g.Key, g => g.Max(a => int.TryParse(a[2], out var n) ? n : 0)) : null;
        void Table(string name)
        {
            using var file = typeof(Lexicon).Assembly.GetManifestResourceStream("assets/ChatBubbles/" + name)!;
            using var reader = new StreamReader(file, Encoding.UTF8);
            var chunk = new char[32768];
            int carry = 0;
            while (true)
            {
                int read = reader.ReadBlock(chunk.AsSpan(carry));
                ReadOnlySpan<char> block = chunk.AsSpan(0, carry + read);
                int end = read == 0 ? block.Length : block.LastIndexOf('\n') + 1;
                if (end == 0 && read > 0) throw new InvalidDataException(name);
                foreach (var range in block[..end].Split('\n'))
                {
                    var row = block[range].TrimEnd('\r');
                    int tab = row.IndexOf('\t');
                    if (tab < 1 || row[0] == '#') continue;
                    var word = row[..tab];
                    var code = row[(tab + 1)..];
                    int w = 0;
                    int second = code.IndexOf('\t');
                    if (second >= 0)
                    {
                        int.TryParse(code[(second + 1)..], out w);
                        code = code[..second];
                    }
                    if (name == "base" && w < 140) continue;
                    if (name == "stroke")
                    {
                        if (word.Length != 1 || word[0] is < '㐀' or > '鿿') continue;
                        w = common!.GetValueOrDefault(word.ToString());
                    }
                    Add(code, word, w);
                }
                if (read == 0) break;
                carry = block.Length - end;
                block[end..].CopyTo(chunk);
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
        foreach (var (key, bucket) in index.ToArray())
        {
            if (key < 65536) continue;
            bucket.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            for (int shift = 8; shift <= 16; shift += 8)
            {
                int prefix = key >> shift;
                if (!index.TryGetValue(prefix, out var shortList)) index[prefix] = shortList = [];
                for (int i = 0; i < Math.Min(12, bucket.Count); i++) shortList.Add(bucket[i]);
            }
        }
        foreach (var (key, bucket) in index)
        {
            // One to three keys can match thousands of entries. Rank those
            // prefixes on the loader thread, never on a mouse-down event.
            int length = key < 256 ? 1 : key < 65536 ? 2 : 3;
            if (bucket.Count > 150)
                completions[key] = bucket.Where(e => e.Code.Length > length)
                    .OrderByDescending(e => e.Weight).Take(150).Select(e => e.Text).ToArray();
            bucket.Sort(static (a, b) => {
                int order = string.CompareOrdinal(a.Code, b.Code);
                return order != 0 ? order : b.Weight.CompareTo(a.Weight);
            });
        }
    }

    internal string? Reading(string code) => Exact(code).Reading;

    internal string[] Find(string code, bool segment)
    {
        if (code.Length == 0) return [];
        index.TryGetValue(Prefix(code), out var hit);
        var result = new List<string>();
        int cursor = hit == null ? 0 : LowerBound(hit, code);
        if (hit != null)
        {
            while (cursor < hit.Count && hit[cursor].Code == code && result.Count < 120)
                result.Add(hit[cursor++].Text);
        }
        if (segment && code.Length >= 3)
        {
            var best = new (double score, string? text)[code.Length + 1];
            best[0] = (0, "");
            for (int i = 0; i < code.Length; i++)
            {
                if (best[i].text == null) continue;
                for (int n = 1; n <= Math.Min(16, code.Length - i); n++)
                {
                    var e = Exact(code.AsSpan(i, n));
                    if (e.Text == null) continue;
                    double score = best[i].score + Math.Log(e.Weight + 1) - 20;
                    if (best[i + n].text == null || best[i + n].score < score)
                        best[i + n] = (score, best[i].text + e.Text);
                }
            }
            if (best[^1].text is { } phrase) result.Add(phrase);
        }
        if (code.Length <= 3 && completions.TryGetValue(Prefix(code), out var common))
            result.AddRange(common);
        else if (hit != null && result.Count < 120)
        {
            int end = cursor;
            while (end < hit.Count && hit[end].Code.StartsWith(code, StringComparison.Ordinal)) end++;
            if (end > cursor)
                result.AddRange(hit.Skip(cursor).Take(end - cursor).OrderByDescending(e => e.Weight).Take(150).Select(e => e.Text));
        }
        return result.Distinct().Take(120).ToArray();
    }
}
