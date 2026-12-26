using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using System.Text.Json;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Conversation
{
    private static ModStorage Store => ModStorage.For("OppressiveCombatUI");
    private static string FileName => $"chat/run-{SaveManager.Instance.CurrentProfileId}.jsonl";
    private const string Preferences = "chat/keyboard.json";
    private readonly Dictionary<string, string> choices = [];
    private readonly string file;
    private readonly string? identity;
    private bool saved, ended;
    internal readonly List<string> Lines = [];
    internal Layout Language { get; private set; } = Layout.Get(LocManager.Instance.Language);
    internal string Mode => choices.GetValueOrDefault(Language.Id, Language.Modes[0].Id);

    internal Conversation(RunState state, ulong me)
    {
        file = FileName;
        try
        {
            if (Store.ReadText(Preferences) is string json &&
                JsonSerializer.Deserialize<Dictionary<string, string>>(json) is { } prefs)
            {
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
            identity = JsonSerializer.Serialize(new[] { me.ToString(), start.ToString(), state.Rng.StringSeed });
            if (Store.ReadText(file) is not string content) return;
            using var reader = new StringReader(content);
            if (reader.ReadLine() != identity) { Store.Delete(file); return; }
            saved = true;
            while (reader.ReadLine() is { } row)
            {
                try { if (JsonSerializer.Deserialize<string>(row) is { } line) Lines.Add(line); }
                catch (JsonException) { /* A partial append cannot invalidate earlier messages. */ }
            }
        }
        catch (Exception e) { Warn(e); }
    }

    internal void Select(Layout language, string? method = null)
    {
        Language = language;
        choices["selected"] = language.Id;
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
        if (identity == null) return;
        try
        {
            string json = JsonSerializer.Serialize(line) + "\n";
            if (saved) Store.AppendText(file, json);
            else saved = Store.WriteText(file, identity + "\n" + json);
        }
        catch (Exception e) { Warn(e); }
    }

    internal void End()
    {
        if (ended) return;
        ended = true;
        Lines.Clear();
        Delete(file);
    }

    internal static void DeletedSave() => Delete(FileName);
    private static void Delete(string name)
    {
        try { if (Store.Exists(name)) Store.Delete(name); }
        catch (Exception e) { Warn(e); }
    }
    private static void Warn(Exception e) => GD.PrintErr("[OppressiveCombatUI] Chat storage: " + e.GetType().Name);
}
