using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Module : IUiModule
{
    private Action<string>? disable;
    private NRun? run;
    private Overlay? overlay;
    private Messages? messages;
    private ulong self;

    public void Attach(Action<string> stop)
    {
        disable = stop;
        RenderingServer.FramePreDraw += Frame;
    }

    private void Frame()
    {
        if (disable == null) return;
        try
        {
            var manager = RunManager.Instance;
            var active = manager.IsInProgress && !manager.IsCleaningUp ? NRun.Instance : null;
            if (!ReferenceEquals(active, run)) Clear();
            if (active == null || !active.IsInsideTree() || !GodotObject.IsInstanceValid(active.GlobalUi)) return;
            if (overlay == null)
            {
                var state = manager.DebugOnlyGetState();
                if (state == null || state.Players.Count < 2 || !manager.NetService.IsConnected) return;
                self = manager.NetService.NetId;
                run = active;
                overlay = new Overlay(active, state, self, Fail);
                messages = new Messages(manager.NetService, state.Players.Select(p => p.NetId).ToArray(),
                    state.Rng.StringSeed, Receive);
            }
            ulong now = Time.GetTicksMsec();
            messages!.Poll(now);
            overlay.Tick(now);
        }
        catch (Exception e) { Fail(e); }
    }

    // Main-thread entry for the upcoming composer. Reject before broadcasting.
    internal bool TrySend(string text)
    {
        if (disable == null || messages == null || overlay == null || string.IsNullOrWhiteSpace(text)) return false;
        bool attempted = false;
        try
        {
            if (Messages.Fits(text) && overlay.Show(self, text, () =>
                {
                    attempted = true;
                    return RunManager.Instance.NetService.IsConnected && messages.Send(text);
                })) return true;
            overlay.Notify(!attempted);
        }
        catch (Exception) { overlay.Notify(false); }
        return false;
    }

    private void Receive(ulong author, string text)
    {
        if (disable == null || string.IsNullOrWhiteSpace(text)) return;
        try { overlay?.Show(author, text); }
        catch (Exception e) { Fail(e); }
    }

    private void Fail(Exception error)
    {
        if (disable is not { } stop) return;
        disable = null;
        Callable.From(() => stop(error.GetBaseException().Message)).CallDeferred();
    }

    private void Clear()
    {
        run = null;
        messages?.Dispose();
        messages = null;
        overlay?.Dispose();
        overlay = null;
    }

    public void Dispose()
    {
        disable = null;
        RenderingServer.FramePreDraw -= Frame;
        Clear();
    }
}
