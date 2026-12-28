using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.WorkshopSettings;

internal sealed class Module(ModuleSwitch[] modules, TopBarSlots slots) : IUiModule
{
    private Panel? panel;
    private Action<string>? stop;

    public void Attach(Action<string> disable)
    {
        stop = disable;
        RenderingServer.FramePreDraw += Frame;
    }

    private void Frame()
    {
        if (stop == null) return;
        try
        {
            var manager = RunManager.Instance;
            var run = manager.IsInProgress && !manager.IsCleaningUp && !manager.HasRunEnded &&
                      !manager.IsAbandoned ? NRun.Instance : null;
            var bar = GodotObject.IsInstanceValid(run) && run!.IsNodeReady() ? run.GlobalUi?.TopBar : null;
            if (!GodotObject.IsInstanceValid(bar) || !bar!.IsInsideTree() || !bar.IsNodeReady()) bar = null;
            if (panel != null && (panel.Bar != bar || panel.Run != run))
            {
                panel.Dispose();
                panel = null;
            }
            if (bar == null || run == null) return;
            if (panel == null)
            {
                panel = new Panel(run, bar, modules, Fail);
                panel.Mount(slots);
            }
            panel.Update();
        }
        catch (Exception e) { Fail(e); }
    }

    private void Fail(Exception e)
    {
        var disable = stop;
        stop = null;
        if (disable != null) Callable.From(() => disable(e.Message)).CallDeferred();
    }

    public void Dispose()
    {
        stop = null;
        RenderingServer.FramePreDraw -= Frame;
        panel?.Dispose();
        panel = null;
    }
}
