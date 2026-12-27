using Godot;
using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib.Settings;
using STS2RitsuMetrics.Ui;

namespace OppressiveCombatUI.Modules.PartyRanking;

// A separate page in the RitsuMetrics settings group. Both toggles use the
// original bindings, so F10 and the dashboard settings remain the only source of truth.
internal static class RankingPage
{
    private const string Owner = "STS2-RitsuMetrics";
    private const string Id = "OppressiveCombatUI.PartyRanking";

    private static ModSettingsText Text(string zh, string traditional, string en) =>
        ModSettingsText.Dynamic(() => LocManager.Instance.Language switch
        {
            "zhs" => zh, "zht" => traditional, _ => en
        });

    internal static Func<bool> Register(Func<bool> enabled, Action<Exception> fail)
    {
        var toggles = ModSettingsRegistry.GetPages().Where(page => page.ModId == Owner)
            .SelectMany(page => page.Sections).SelectMany(section => section.Entries)
            .OfType<ToggleModSettingsEntryDefinition>().ToArray();
        var overlay = toggles.FirstOrDefault(t => t.Id == "overlay_enabled");
        var percentages = toggles.FirstOrDefault(t => t.Id == "show_percentages");
        ModSettingsRegistry.Register(Owner, page => page
            .WithTitle(Text("实时排名", "即時排名", "Live ranking"))
            .WithDescription(Text("白猫的奇幻工坊 · 左上角玩家栏", "白貓的奇幻工坊 · 左上角玩家欄", "WhiteCat's Wonder Workshop · Party HUD"))
            .WithSortOrder(100)
            .WithVisibleWhen(enabled)
            .AddSection("party", section =>
            {
                var title = Text("排名指标", "排名指標", "Rank by");
                section.WithTitle(title).AddCustom("metric", title, _ => CreatePicker(enabled, fail));
                if (overlay != null)
                    section.AddToggle("ranking", Text("显示实时排名", "顯示即時排名", "Show live ranking"), overlay.Binding, overlay.Description);
                if (percentages != null)
                    section.AddToggle("percentages", percentages.Label, percentages.Binding, percentages.Description);
            }), Id);

        // RitsuLib writes the binding directly. Unlike F10 it does not notify the
        // dashboard host, so ask the host to recheck its settings on an actual change.
        (bool, bool)? previous = null;
        return () =>
        {
            var current = (overlay?.Binding.Read() ?? true, percentages?.Binding.Read() ?? true);
            if (previous != current) Metrics.SettingsChanged();
            previous = current;
            return current.Item1;
        };
    }

    internal static void Open()
    {
        var result = ModSettingsNavigator.RequestOpenByIds(Owner, Id, null, null);
        if (!result.Success) throw new InvalidOperationException(result.Message);
    }

    private static Control CreatePicker(Func<bool> enabled, Action<Exception> fail)
    {
        try
        {
            if (enabled() && Metrics.Find(out _, true) is { } window)
            {
                var options = Metrics.Options(Metrics.Menu(window)).ToArray();
                var picker = new DashboardDropdown
                {
                    Name = "OCU_RankBy", MinimumPopupWidth = 340, CustomMinimumSize = new(305, 42)
                };
                foreach (var option in options) picker.AddItem(option.Name);
                picker.Select(Array.FindIndex(options, option => option.Index == Metrics.Selector(window).Selected));
                // RitsuLib caches setting pages between visits. The HUD can change the selection meanwhile.
                picker.VisibilityChanged += () =>
                {
                    try
                    {
                        if (!picker.IsVisibleInTree() || !enabled() || Metrics.Find(out _, true) is not { } current) return;
                        options = Metrics.Options(Metrics.Menu(current)).ToArray();
                        picker.Clear();
                        foreach (var option in options) picker.AddItem(option.Name);
                        picker.Select(Array.FindIndex(options, option => option.Index == Metrics.Selector(current).Selected));
                    }
                    catch (Exception error) { fail(error); }
                };
                picker.ItemSelected += index =>
                {
                    try
                    {
                        if (!enabled() || index < 0 || index >= options.Length || Metrics.Find(out _, true) is not { } active) return;
                        Metrics.Choose(active, options[index].Metric);
                    }
                    catch (Exception error) { fail(error); }
                };
                return picker;
            }
        }
        catch (Exception error) { fail(error); }
        return new Label { Text = Text("请在排名显示时选择", "請在排名顯示時選擇", "Select while ranking is visible").Resolve() };
    }
}
