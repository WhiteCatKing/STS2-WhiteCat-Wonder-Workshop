using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Relics;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.RelicGrid;

internal sealed class Module : IUiModule
{
    private SceneTree? tree;
    private GridView? view;
    private Action<string>? stop;

    public void Attach(Action<string> disable)
    {
        stop = disable;
        Callable.From(() =>
        {
            if (stop == null) return;
            try
            {
                tree = (SceneTree)Engine.GetMainLoop();
                tree.ProcessFrame += Update;
            }
            catch (Exception ex) { Fail(ex); }
        }).CallDeferred();
    }

    private void Update()
    {
        if (stop == null) return;
        try
        {
            var run = NRun.Instance;
            var inv = GodotObject.IsInstanceValid(run) && run!.IsNodeReady()
                ? run.GlobalUi?.RelicInventory : null;
            if (!GodotObject.IsInstanceValid(inv) || !inv!.IsInsideTree() || !inv.IsNodeReady())
                inv = null;
            if (view?.Inventory != inv)
            {
                view?.Dispose();
                view = null;
                if (inv == null) return;
                view = new GridView(inv, Fail);
                view.Start();
            }
            view?.Tick();
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Fail(Exception error)
    {
        var disable = stop;
        stop = null;
        if (disable != null) Callable.From(() => disable(error.Message)).CallDeferred();
    }

    public void Dispose()
    {
        stop = null;
        if (GodotObject.IsInstanceValid(tree)) tree!.ProcessFrame -= Update;
        view?.Dispose();
        view = null;
    }
}
