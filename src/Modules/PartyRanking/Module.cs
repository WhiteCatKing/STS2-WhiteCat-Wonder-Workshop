using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class Module(CombatHudLayers layers) : IUiModule
{
    private readonly Harmony harmony = new("OppressiveCombatUI.PartyRanking");
    private static Control? suppressed;
    private Action<string>? stop;
    private Ranking? ranking;
    private ulong nextPoll;
    private Action? syncSettings;
    private bool patched;

    public void Attach(Action<string> disable)
    {
        stop = disable;
        Callable.From(Start).CallDeferred();
    }

    private void Start()
    {
        if (stop == null) return;
        try
        {
            // DashboardHost also hit-tests its windows outside Godot's GUI dispatch.
            harmony.Patch(Metrics.HitTest, postfix: new HarmonyMethod(typeof(Module), nameof(HitTest)) { priority = Priority.Last });
            patched = true;
            syncSettings = RankingPage.Register(() => stop != null, Fail);
            RenderingServer.FramePreDraw += Render;
        }
        catch (Exception error) { Fail(error); }
    }

    private static void HitTest(object __instance, ref bool __result)
    {
        if (ReferenceEquals(__instance, suppressed)) __result = false;
    }

    private void Render()
    {
        if (stop == null) return;
        try
        {
            ulong now = Time.GetTicksMsec();
            if (now >= nextPoll || ranking is { Valid: false })
            {
                nextPoll = now + 65;
                var list = NRun.Instance?.GlobalUi?.MultiplayerPlayerContainer;
                var state = RunManager.Instance.IsInProgress ? RunManager.Instance.DebugOnlyGetState() : null;
                if (state != null) syncSettings?.Invoke();
                var window = state != null && GodotObject.IsInstanceValid(list) && list!.IsInsideTree()
                    ? Metrics.Find() : null;
                if (ranking != null && (!ranking.Valid || ranking.List != list || ranking.Window != window
                    || ranking.Count != state?.Players.Count)) Clear();
                if (window != null && state != null && state.Players.Count > 0)
                {
                    if (ranking == null)
                    {
                        if (Metrics.Read(window) == null || (state.Players.Count > 1 && list!.GetChildCount() < state.Players.Count)) return;
                        ranking = new Ranking(list!, window, layers, Fail);
                        ranking.Mount(state.Players);
                        suppressed = window;
                    }
                    ranking.Refresh();
                }
            }
            ranking?.Draw(now);
        }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        if (stop is not { } disable) return;
        stop = null;
        Callable.From(() => disable(error.GetBaseException().Message)).CallDeferred();
    }

    private void Clear()
    {
        suppressed = null;
        var old = ranking;
        ranking = null;
        old?.Dispose();
    }

    public void Dispose()
    {
        stop = null;
        RenderingServer.FramePreDraw -= Render;
        try { Clear(); }
        finally
        {
            if (patched) harmony.Unpatch(Metrics.HitTest, HarmonyPatchType.Postfix, harmony.Id);
        }
    }
}
