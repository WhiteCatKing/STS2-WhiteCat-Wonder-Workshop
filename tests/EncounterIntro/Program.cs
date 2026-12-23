using System.Text.Json;
using OppressiveCombatUI.Modules.EncounterIntro;

static void Check(bool condition, string why)
{
    if (!condition) throw new InvalidOperationException(why);
}

var cases = File.ReadAllLines("assets/source/EncounterIntro/titles.tsv").Select(s => s.Split('\t')).ToArray();
Check(cases.Length == 25 && cases.Count(c => c.Length == 3) == 12, "expected 24 encounters and rock");
var monsters = new Dictionary<string, string>
{
    ["FLAIL_KNIGHT.name"] = "连枷骑士", ["SPECTRAL_KNIGHT.name"] = "幽灵骑士", ["MAGI_KNIGHT.name"] = "魔法骑士",
    ["KIN_PRIEST.name"] = "同族神官", ["KIN_FOLLOWER.name"] = "同族信徒",
    ["CRUSHER.name"] = "碾碎爪", ["ROCKET.name"] = "火箭", ["TORCH_HEAD_AMALGAM.name"] = "火炬头聚合体"
};
foreach (var row in cases)
{
    var expect = new Caption(row[1], row.ElementAtOrDefault(2) ?? "");
    var actual = Caption.Resolve(row[0], row[1].Split('&')[0], row[0] == "BOWLBUG_ROCK", "zhs", k => monsters[k]);
    Check(actual == expect && File.Exists($"assets/runtime/images/EncounterIntro/{actual.ImageKey}.png"), row[0]);
}
Check(!Caption.Eligible(false,false) && Caption.Eligible(false,true) && Caption.Eligible(true,false), "room selection");
Check(Caption.Resolve("CUSTOM", "Silver", false, "eng", _ => "") == new Caption("Silver"), "mod fallback");
Check(Caption.Resolve("BOWLBUGS_NORMAL", "Other", true, "zhs", _ => "") == new Caption("安父","安东尼的父亲"), "mixed room");
Check(Caption.Plain("[red][sine]Hello...[/sine][/red]") == "Hello...", "speech");
Check(Motion.DelayMs == 300 && Motion.DelayMs / 1000f + 2.1f < 2.6f, "fit before player turn");
Check(Motion.At(-.01f).Opacity == 0 && Motion.At(0).Opacity == 1 && Motion.At(2.11f).Finished, "timing");
foreach (int hz in new[]{15,30,60,144})
{
    var ticks = Enumerable.Range(0, hz * 5).Select(i => Motion.At((float)i / hz - 1)).ToArray();
    Check(ticks.All(t => t.Opacity is >= 0 and <= 1 && t.Scale is >= 1 and < 1.12f), "motion bounds");
    Check(ticks.Zip(ticks.Skip(1)).Count(p => p.First.Opacity == 0 && p.Second.Opacity > 0) == 1, "one entry");
}
Console.WriteLine("25 titles, mod fallback, room filters and motion OK");
if (args.Length == 0) return;
int count = 0;
foreach (string path in Directory.GetDirectories(args[0]))
{
    Dictionary<string,string> Load(string table) => JsonSerializer.Deserialize<Dictionary<string,string>>(
        File.ReadAllText(Path.Combine(path,table+".json")))!;
    var names = Load("encounters");
    var units = Load("monsters");
    string lang = Path.GetFileName(path);
    // LocTable always chains a non-English language to English.
    foreach (var pair in new[]{ ("monsters",units), ("encounters",names) })
        foreach (var entry in JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(
            Path.Combine(args[0],"eng",pair.Item1+".json")))!)
            pair.Item2.TryAdd(entry.Key, entry.Value);
    foreach (var row in cases)
    {
        bool rock = row[0] == "BOWLBUG_ROCK";
        var caption = Caption.Resolve(row[0], rock ? "" : names[row[0]+".title"], rock, lang, key => units[key]);
        Check(caption.Title.Length > 0 && (caption.Second.Length > 0) == (row.Length == 3) &&
            !caption.Second.Contains('['), lang + row[0]);
        if (lang == "zhs") Check(caption == new Caption(row[1], row.ElementAtOrDefault(2) ?? ""), row[0]);
        if (lang == "tha") Check(caption.Title.Any(c => c > 127), row[0]);
        count++;
    }
}
Console.WriteLine($"{count} localized cases OK");
