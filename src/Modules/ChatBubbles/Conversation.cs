using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using System.Text.Json;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Conversation
{
    private static ModStorage Store => ModStorage.For("OppressiveCombatUI");
    private static string Slot => SaveManager.Instance.CurrentProfileId.ToString();
    private static string Legacy => $"chat/run-{Slot}.jsonl";
    private const string Preferences = "chat/keyboard.json";
    private readonly Dictionary<string, string> choices = [];
    private readonly string? file;
    private readonly Journal? journal;
    private bool saved, ended;
    internal readonly List<string> Lines = [];
    internal Layout Language { get; private set; } = Layout.Get(LocManager.Instance.Language);
    internal BubbleStyle Style { get; private set; }
    internal string Mode => choices.GetValueOrDefault(Language.Id, Language.Modes[0].Id);

    internal Conversation(RunState state, ulong me)
    {
        try
        {
            if (Store.ReadText(Preferences) is string json &&
                JsonSerializer.Deserialize<Dictionary<string, string>>(json) is { } prefs)
            {
                int.TryParse(prefs.GetValueOrDefault("bubbleShape"), out int shape);
                int.TryParse(prefs.GetValueOrDefault("bubbleTheme"), out int theme);
                Style = BubbleStyle.Read(shape, theme);
                Language = Layout.Get(prefs.GetValueOrDefault("selected", Language.Id));
                foreach (var item in Layout.All)
                    if (prefs.TryGetValue(item.Id, out string? mode) && item.Modes.Any(t => t.Id == mode)) choices[item.Id] = mode;
            }
            else Select(Language);
        }
        catch (Exception e) { Warn(e); }
        try
        {
            if (AccessTools.Field(typeof(RunManager), "_startTime")?.GetValue(RunManager.Instance) is not long start || start <= 0) return;
            var manager = RunManager.Instance;
            bool localClock = manager.NetService is NetClientGameService &&
                AccessTools.Field(typeof(RunManager), "_numReloads")?.GetValue(manager) is 0;
            journal = new Journal(me, start, state.Rng.StringSeed,
                string.Join(",", state.Players.Select(p => p.NetId).Order()), localClock);
            file = journal.FileFor(Slot);
            string? content = Store.ReadText(file);
            bool legacy = content == null;
            if (legacy) content = Store.ReadText(Legacy);
            if (content == null) return;
            using var reader = new StringReader(content);
            var header = reader.ReadLine();
            if (!journal.Matches(header))
            {
                // Never remove the other local window's legacy conversation.
                if (!legacy) Delete(file);
                return;
            }
            saved = !legacy && header == journal.Header;
            while (reader.ReadLine() is { } row)
            {
                try { if (JsonSerializer.Deserialize<string>(row) is { } line) Lines.Add(line); }
                catch (JsonException) { /* A partial append cannot invalidate earlier messages. */ }
            }
            if (!saved && SaveAll() && legacy) Delete(Legacy);
        }
        catch (Exception e) { Warn(e); }
    }

    private bool SaveAll()
    {
        var text = new System.Text.StringBuilder().Append(journal!.Header).Append('\n');
        foreach (var line in Lines) text.Append(JsonSerializer.Serialize(line)).Append('\n');
        return saved = Store.WriteText(file!, text.ToString());
    }

    internal void SetStyle(BubbleStyle style)
    {
        Style = style;
        Select(Language);
    }

    internal void Select(Layout language, string? method = null)
    {
        Language = language;
        choices["selected"] = language.Id;
        choices["bubbleShape"] = ((int)Style.Shape).ToString();
        choices["bubbleTheme"] = Style.Theme.ToString();
        if (method != null) choices[language.Id] = method;
        try { Store.WriteText(Preferences, JsonSerializer.Serialize(choices)); }
        catch (Exception e) { Warn(e); }
    }

    internal void Record(ulong author, string text)
    {
        if (ended) return;
        string nick;
        try { nick = PlatformUtil.GetPlayerNameRaw(RunManager.Instance.NetService.Platform, author); }
        catch { nick = author.ToString(); }
        var line = nick.Replace('\n', ' ').Replace('\r', ' ') + "：" + text;
        Lines.Add(line);
        if (journal == null || file == null) return;
        try
        {
            if (!saved || !Store.AppendText(file, JsonSerializer.Serialize(line) + "\n")) SaveAll();
        }
        catch (Exception e) { Warn(e); }
    }

    internal void End()
    {
        if (ended) return;
        ended = true;
        Lines.Clear();
        if (file != null) Delete(file);
    }

    internal static void DeletedSave()
    {
        try
        {
            var manager = RunManager.Instance;
            // An active run owns its journal until an actual end or abandon.
            // Temporary save removal during a reload must not erase messages.
            if (manager.IsInProgress || manager.IsCleaningUp) return;
            Delete(Legacy);
            string prefix = $"chat/run-{Slot}-";
            foreach (var path in Store.List("chat"))
                if (path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(".jsonl", StringComparison.Ordinal)
                    && ulong.TryParse(path.AsSpan(prefix.Length, path.Length - prefix.Length - 6), out _))
                    Delete(path);
        }
        catch (Exception e) { Warn(e); }
    }
    private static void Delete(string name)
    {
        try { if (Store.Exists(name)) Store.Delete(name); }
        catch (Exception e) { Warn(e); }
    }
    private static void Warn(Exception e) => GD.PrintErr("[OppressiveCombatUI] Chat storage: " + e.GetType().Name);
}
