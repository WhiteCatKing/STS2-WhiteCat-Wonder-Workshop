using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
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
    private Func<bool>? syncSettings;
    private readonly Dictionary<NMultiplayerPlayerState, RowHandoff> moved = [];
    private string? status;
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
            if (ranking != null && !ranking.CheckRows(moved))
            {
                Clear();
                Report(moved.Count > 0 ? "player layout in use" : "player rows detached");
                nextPoll = now + 65;
                return;
            }
            if (now >= nextPoll || ranking is { Valid: false })
            {
                nextPoll = now + 65;
                Poll();
            }
            ranking?.Draw(now);
        }
        catch (Exception error) { Fail(error); }
    }

    private void Poll()
    {
        var state = RunManager.Instance.IsInProgress ? RunManager.Instance.DebugOnlyGetState() : null;
        if (state == null)
        {
            Clear();
            moved.Clear();
            status = null;
            return;
        }

        var list = NRun.Instance?.GlobalUi?.MultiplayerPlayerContainer;
        string reason = "waiting for player container";
        Control? window = null;
        if (syncSettings?.Invoke() == false) reason = "overlay disabled";
        else if (list != null && Ranking.Alive(list) && state.Players.Count > 0)
            window = Metrics.Find(out reason);

        if (window == null)
        {
            Clear();
            Report(reason);
            return;
        }
        if (ranking != null && (!ranking.Valid || ranking.List != list || ranking.Window != window
            || !ranking.Matches(state.Players)))
        {
            // QueueFree leaves both the root and native meters named until frame end.
            // Never try to mount their replacements in this draw callback.
            Clear();
            Report("rebuilding player UI");
            nextPoll = 0;
            return;
        }
        if (ranking == null)
        {
            if (Metrics.Read(window) == null) { Report("waiting for dashboard data"); return; }
            if (Ranking.Prepare(list!, state.Players, moved, out var seats) is { } wait) { Report(wait); return; }
            ranking = new Ranking(list!, window, layers, Fail);
            ranking.Mount(state.Players, seats, moved);
            moved.Clear();
            suppressed = window;
        }
        ranking.Refresh();
        Report("active");
    }

    private void Report(string reason)
    {
        if (status == reason) return;
        status = reason;
        GD.Print($"[OppressiveCombatUI] PartyRanking: {reason}");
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
        moved.Clear();
        try { Clear(); }
        finally
        {
            if (patched) harmony.Unpatch(Metrics.HitTest, HarmonyPatchType.Postfix, harmony.Id);
        }
    }
}
