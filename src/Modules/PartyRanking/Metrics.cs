using System.Collections;
using System.Reflection;
using Godot;
using STS2RitsuMetrics.Api;
using STS2RitsuMetrics.Ui;

namespace OppressiveCombatUI.Modules.PartyRanking;

// The public API supplies snapshots and controls. Only the floating dashboard owns
// its current scope, exact renderer, selected metric and saved window preferences.
internal static class Metrics
{
    private const BindingFlags All = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
    private static Type TypeOf(string name) => typeof(DashboardRenderContext).Assembly.GetType("STS2RitsuMetrics." + name, true)!;
    private static FieldInfo Field(Type type, string name, Type? expected = null)
    {
        if (type.GetField(name, All) is { } exact) return exact;
        // A field rename is safe only if its type unambiguously identifies it.
        if (expected != null && type.GetFields(All).Where(f => !f.IsStatic && f.FieldType == expected).ToArray() is [var unique])
            return unique;
        throw new MissingFieldException(type.FullName, name);
    }
    private static PropertyInfo Property(Type type, string name) => type.GetProperty(name, All) ?? throw new MissingMemberException(type.FullName, name);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, All) ?? throw new MissingMethodException(type.FullName, name);

    private static readonly Type Host = TypeOf("Ui.DashboardHost");
    private static readonly Type Window = TypeOf("Ui.DashboardWindow");
    private static readonly Type Meter = TypeOf("Ui.MetricMeterRenderer");
    private static readonly PropertyInfo Current = Property(TypeOf("Main"), "DashboardHost");
    private static readonly FieldInfo Windows = Field(Host, "_windows", typeof(Dictionary<,>).MakeGenericType(typeof(string), Window));
    private static readonly PropertyInfo Active = Property(Window, "ConsumesDashboardData");
    private static readonly FieldInfo Renderer = Field(Window, "_renderer");
    private static readonly FieldInfo? Error = Window.GetField("_rendererError", All);
    private static readonly FieldInfo Context = Field(Meter, "_lastContext", typeof(DashboardRenderContext));
    private static readonly FieldInfo Title = Field(Window, "_title", typeof(DashboardDropdown));
    private static readonly FieldInfo Choices = Field(Window, "_dashboardSelections");
    private static readonly Type Choice = Choices.FieldType.GetElementType()!;
    private static readonly PropertyInfo Kind = Property(Choice, "DashboardId");
    private static readonly PropertyInfo Label = Property(Choice, "Title");
    private static readonly PropertyInfo Parameters = Property(Choice, "Parameters");
    private static readonly MethodInfo Select = Method(Window, "OnDashboardSelected");
    private static readonly MethodInfo? Entries = Meter.GetMethod("BuildMeterEntries", All, [typeof(CombatSnapshot), typeof(string), typeof(bool)]);
    private static readonly Type? Entry = Entries?.ReturnType.GetElementType();
    private static readonly PropertyInfo? Subject = Entry?.GetProperty("Player", All);
    private static readonly PropertyInfo? Value = Entry?.GetProperty("Value", All);
    internal static readonly MethodInfo HitTest = Method(Window, "ContainsScreenPoint");

    private static readonly MethodInfo? NotifySettings = Host.GetMethod("OnSettingsChanged", All, Type.EmptyTypes);
    internal static void SettingsChanged()
    {
        if (Current.GetValue(null) is CanvasLayer host && GodotObject.IsInstanceValid(host) && host.IsInsideTree())
            NotifySettings?.Invoke(host, null);
    }

    internal static Control? Find(out string reason, bool includeHidden = false)
    {
        reason = "waiting for dashboard host";
        if (Current.GetValue(null) is not CanvasLayer host || !GodotObject.IsInstanceValid(host)
            || !host.IsInsideTree() || host.IsQueuedForDeletion()) return null;
        reason = "no player dashboard";
        foreach (Control window in ((IDictionary)Windows.GetValue(host)!).Values)
        {
            if (!GodotObject.IsInstanceValid(window) || window.IsQueuedForDeletion() || !window.IsInsideTree()
                || !Meter.IsInstanceOfType(Renderer.GetValue(window))) continue;
            if (Error?.GetValue(window) != null) reason = "dashboard renderer error";
            else if (!includeHidden && !window.IsVisibleInTree()) reason = "dashboard hidden";
            else if (!includeHidden && !(bool)Active.GetValue(window)!) reason = "dashboard inactive or collapsed";
            else return window;
        }
        return null;
    }

    internal static DashboardRenderContext? Read(Control window) => (DashboardRenderContext?)Context.GetValue(Renderer.GetValue(window));
    internal static DashboardDropdown Selector(Control window) => (DashboardDropdown)Title.GetValue(window)!;
    internal static Array Menu(Control window) => (Array)Choices.GetValue(window)!;
    internal static void Choose(Control window, string metric)
    {
        var option = Options(Menu(window)).FirstOrDefault(o => o.Metric == metric);
        if (option != null) Select.Invoke(window, [(long)option.Index]);
    }

    internal sealed record Option(int Index, string Name, string Metric);
    internal static IEnumerable<Option> Options(Array menu)
    {
        for (int i = 0; i < menu.Length; i++)
        {
            object item = menu.GetValue(i)!;
            string? id = (string?)Kind.GetValue(item) switch
            {
                "ritsumetrics.damage-dealt" => MetricIds.DamageDealt,
                "ritsumetrics.damage-contribution" => MetricIds.DamageContribution,
                "ritsumetrics.effective-hp-damage-dealt" => MetricIds.EffectiveHpDamageDealt,
                "ritsumetrics.effective-hp-damage-contribution" => MetricIds.EffectiveHpDamageContribution,
                "ritsumetrics.defense-contribution" => MetricIds.DefenseContribution,
                "ritsumetrics.meter" => ((IReadOnlyDictionary<string, string>)Parameters.GetValue(item)!).GetValueOrDefault("metric_id"),
                _ => null
            };
            if (id != null) yield return new(i, (string)Label.GetValue(item)!, id);
        }
    }

    internal record struct Score(ulong Id, string Amount, string Percent, float Share);

    private static IEnumerable<(PlayerMetricSnapshot Player, decimal Value)> Ordered(CombatSnapshot snapshot, string metric)
    {
        // Prefer the dashboard's own legacy attribution and summon grouping. The public
        // player totals remain usable if a newer renderer drops its private row factory.
        if (Entries is { IsStatic: true } && Subject?.PropertyType == typeof(PlayerMetricSnapshot)
            && Value?.PropertyType == typeof(decimal) && Entries.Invoke(null, [snapshot, metric, false]) is Array entries)
            return entries.Cast<object>().Select(e => ((PlayerMetricSnapshot)Subject.GetValue(e)!, (decimal)Value.GetValue(e)!));
        return snapshot.Players.Select(p => (p, value: p.Totals.GetValueOrDefault(metric))).OrderByDescending(p => p.value);
    }

    internal static IEnumerable<Score> Scores(DashboardRenderContext context, string metric)
    {
        if (context.Snapshot is not { } snapshot) yield break;
        var entries = Ordered(snapshot, metric).ToArray();
        decimal total = entries.Sum(e => e.Value);
        foreach (var (player, value) in entries)
        {
            if (player.PlayerNetId is not ulong id) continue;
            if (player.AvailableMetrics is { } known && !known.Contains(metric))
            {
                yield return new(id, "—", "", 0);
                continue;
            }
            var share = total > 0 ? value / total : 0;
            var amount = value.ToString(value == decimal.Truncate(value) ? "N0" : "N1");
            var percent = context.ShowPercentages && total > 0 ? $"{100 * share:0.#}%" : "";
            yield return new(id, amount, percent, (float)share);
        }
    }
}
