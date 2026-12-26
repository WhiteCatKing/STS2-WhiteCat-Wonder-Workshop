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
    private static FieldInfo Field(Type type, string name) => type.GetField(name, All) ?? throw new MissingFieldException(type.FullName, name);
    private static PropertyInfo Property(Type type, string name) => type.GetProperty(name, All) ?? throw new MissingMemberException(type.FullName, name);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, All) ?? throw new MissingMethodException(type.FullName, name);

    private static readonly Type Host = TypeOf("Ui.DashboardHost");
    private static readonly Type Window = TypeOf("Ui.DashboardWindow");
    private static readonly Type Meter = TypeOf("Ui.MetricMeterRenderer");
    private static readonly PropertyInfo Current = Property(TypeOf("Main"), "DashboardHost");
    private static readonly FieldInfo Windows = Field(Host, "_windows");
    private static readonly PropertyInfo Active = Property(Window, "ConsumesDashboardData");
    private static readonly FieldInfo Renderer = Field(Window, "_renderer");
    private static readonly FieldInfo Error = Field(Window, "_rendererError");
    private static readonly FieldInfo Context = Field(Meter, "_lastContext");
    private static readonly FieldInfo Title = Field(Window, "_title");
    private static readonly FieldInfo Choices = Field(Window, "_dashboardSelections");
    private static readonly Type Choice = Choices.FieldType.GetElementType()!;
    private static readonly PropertyInfo Kind = Property(Choice, "DashboardId");
    private static readonly PropertyInfo Label = Property(Choice, "Title");
    private static readonly PropertyInfo Parameters = Property(Choice, "Parameters");
    private static readonly MethodInfo Select = Method(Window, "OnDashboardSelected");
    private static readonly MethodInfo Entries = Method(Meter, "BuildMeterEntries");
    private static readonly Type Entry = Entries.ReturnType.GetElementType()!;
    private static readonly PropertyInfo Subject = Property(Entry, "Player");
    private static readonly PropertyInfo Value = Property(Entry, "Value");
    private static readonly MethodInfo Format = Method(Meter.BaseType!, "Format");
    internal static readonly MethodInfo HitTest = Method(Window, "ContainsScreenPoint");

    private static readonly MethodInfo NotifySettings = Method(Host, "OnSettingsChanged");
    internal static void SettingsChanged()
    {
        if (Current.GetValue(null) is CanvasLayer host && GodotObject.IsInstanceValid(host) && host.IsInsideTree())
            NotifySettings.Invoke(host, null);
    }

    internal static Control? Find(bool includeHidden = false)
    {
        if (Current.GetValue(null) is not CanvasLayer host || !GodotObject.IsInstanceValid(host) || !host.IsInsideTree()) return null;
        foreach (Control window in ((IDictionary)Windows.GetValue(host)!).Values)
            if (GodotObject.IsInstanceValid(window) && !window.IsQueuedForDeletion()
                && (includeHidden || (window.IsVisibleInTree() && (bool)Active.GetValue(window)!))
                && Error.GetValue(window) == null && Meter.IsInstanceOfType(Renderer.GetValue(window)))
                return window;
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

    internal record struct Score(ulong Id, string Text, float Share, string Color);
    internal static IEnumerable<Score> Scores(DashboardRenderContext context, string metric)
    {
        if (context.Snapshot is not { } snapshot) yield break;
        // One entry per player, including their summons. Keep the renderer's order and legacy attribution.
        var entries = (Array)Entries.Invoke(null, [snapshot, metric, false])!;
        decimal total = 0;
        foreach (var entry in entries) total += (decimal)Value.GetValue(entry)!;
        foreach (var entry in entries)
        {
            var player = (PlayerMetricSnapshot)Subject.GetValue(entry)!;
            if (player.PlayerNetId is not ulong id) continue;
            if (player.AvailableMetrics is { } known && !known.Contains(metric))
            {
                yield return new(id, "—", 0, player.IdentityColor);
                continue;
            }
            var value = (decimal)Value.GetValue(entry)!;
            var share = total > 0 ? value / total : 0;
            var text = (string)Format.Invoke(null, [value])!;
            if (context.ShowPercentages && total > 0) text += $"  ·  {100 * share:0.#}%";
            yield return new(id, text, (float)share, player.IdentityColor);
        }
    }
}
