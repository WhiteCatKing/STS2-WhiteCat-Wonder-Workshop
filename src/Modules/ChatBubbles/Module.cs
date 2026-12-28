using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Module(TopBarSlots slots) : IUiModule
{
    private Action<string>? disable;
    private NRun? run;
    private Overlay? overlay;
    private Messages? messages;
    private ulong self;
    private Composer? composer;
    private Conversation? chat;
    private readonly Harmony patches = new("OppressiveCombatUI.ChatBubbles");

    public void Attach(Action<string> stop)
    {
        disable = stop;
        patches.Patch(AccessTools.Method(typeof(SaveManager), nameof(SaveManager.DeleteCurrentMultiplayerRun)),
            postfix: new HarmonyMethod(typeof(Conversation), nameof(Conversation.DeletedSave)) { priority = Priority.Last });
        RenderingServer.FramePreDraw += Frame;
    }

    private void Frame()
    {
        if (disable == null) return;
        try
        {
            var manager = RunManager.Instance;
            if (manager.HasRunEnded || manager.IsAbandoned) chat?.End();
            var active = !manager.HasRunEnded && !manager.IsAbandoned && manager.IsInProgress && !manager.IsCleaningUp ? NRun.Instance : null;
            if (!ReferenceEquals(active, run)) Clear();
            if (active == null || !active.IsInsideTree() || !GodotObject.IsInstanceValid(active.GlobalUi)) return;
            if (overlay == null)
            {
                var state = manager.DebugOnlyGetState();
                if (state == null || state.Players.Count < 2 || !manager.NetService.IsConnected) return;
                self = manager.NetService.NetId;
                run = active;
                overlay = new Overlay(active, state, self, Fail);
                // Subscribe at run mount, after the persistent HUD layout callbacks.
                // Reading the native hitbox earlier can catch a deferred focus width.
                RenderingServer.FramePreDraw += PlaceBubbles;
                chat = new Conversation(state, self);
                composer = new Composer(slots, active, chat, overlay.Face, TrySend, Fail);
                messages = new Messages(manager.NetService, state.Players.Select(p => p.NetId).ToArray(),
                    state.Rng.StringSeed, Receive);
            }
            ulong now = Time.GetTicksMsec();
            messages!.Poll(now);
            composer!.Tick(now);
        }
        catch (Exception e) { Fail(e); }
    }

    private void PlaceBubbles()
    {
        if (disable == null || overlay == null) return;
        try { overlay.Tick(Time.GetTicksMsec()); }
        catch (Exception e) { Fail(e); }
    }

    // Main-thread entry for both input paths. Reject before broadcasting.
    internal bool TrySend(string text)
    {
        if (disable == null || messages == null || overlay == null || string.IsNullOrWhiteSpace(text)) return false;
        bool attempted = false;
        try
        {
            var style = chat!.Style;
            if (BubblePacket.Fits(text) && overlay.Show(self, text, style, () =>
                {
                    attempted = true;
                    return RunManager.Instance.NetService.IsConnected && messages.Send(text, style);
                })) { chat?.Record(self, text); return true; }
            overlay.Notify(!attempted);
        }
        catch (Exception) { overlay.Notify(false); }
        return false;
    }

    private void Receive(ulong author, string text, BubbleStyle style)
    {
        if (disable == null || string.IsNullOrWhiteSpace(text)) return;
        try { chat?.Record(author, text); overlay?.Show(author, text, style); }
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
        if (RunManager.Instance.HasRunEnded || RunManager.Instance.IsAbandoned) chat?.End();
        composer?.Dispose();
        composer = null;
        chat = null;
        run = null;
        messages?.Dispose();
        messages = null;
        if (overlay != null) RenderingServer.FramePreDraw -= PlaceBubbles;
        overlay?.Dispose();
        overlay = null;
    }

    public void Dispose()
    {
        disable = null;
        patches.UnpatchAll(patches.Id);
        RenderingServer.FramePreDraw -= Frame;
        Clear();
    }
}
