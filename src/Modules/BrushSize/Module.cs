using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using OppressiveCombatUI.Core;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.BrushSize;

internal sealed class Module(BrushPresentation brush) : IUiModule
{
    private const string Owner = "OppressiveCombatUI.BrushSize";
    private static Module? active;
    private readonly Harmony patches = new(Owner);
    private readonly List<MethodInfo> installed = [];
    private sealed record Width(float Original, float Applied, float Factor);
    private readonly ConditionalWeakTable<Line2D, Width> widths = new();
    private Action<string>? stop;
    private BrushTools? tools;
    private WideStroke? stroke;
    private Line2D? current;
    private Func<bool>? stillDrawing;
    private DrawingMode? modeOverride;
    private bool filling;

    public void Attach(Action<string> disable)
    {
        stop = disable;
        Callable.From(() =>
        {
            if (stop == null) return;
            try
            {
                Hook(typeof(NMapDrawings), nameof(NMapDrawings.BeginLineLocal), nameof(AfterBegin), false);
                Hook(typeof(NMapDrawings), nameof(NMapDrawings.UpdateCurrentLinePositionLocal), nameof(AfterMove), false);
                Hook(typeof(NMapDrawings), nameof(NMapDrawings.StopLineLocal), nameof(BeforeStop), true);
                Hook(typeof(NMapDrawings), nameof(NMapDrawings.ClearDrawnLinesLocal), nameof(Cancel), true);
                Hook(typeof(NMapDrawings), nameof(NMapDrawings.ClearAllLines), nameof(Cancel), true);
                Hook(typeof(NMouseModeMapDrawingInput), "ProcessMouseDrawingEvent", nameof(BeforeDraw), true);
                Hook(typeof(NMapScreen), "ProcessMouseDrawingEvent", nameof(BeforeQuickDraw), true);
                active = this;
                brush.WidthFactor = Factor;
                RenderingServer.FramePreDraw += Render;
            }
            catch (Exception error) { Fail(error); }
        }).CallDeferred();
    }

    private void Hook(Type type, string name, string handler, bool before)
    {
        var target = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(name);
        var patch = new HarmonyMethod(typeof(Module), handler) { priority = Priority.Last };
        patches.Patch(target, prefix: before ? patch : null, postfix: before ? null : patch);
        installed.Add(target);
    }

    private float Factor(Line2D line) => widths.TryGetValue(line, out var width) ? width.Factor : 1;

    // Only the local player's pen can start a sweep. Received lines, loaded
    // drawings and erasers never run through the local width control.
    private static void AfterBegin(NMapDrawings __instance, Vector2 __0, DrawingMode? __1, IEnumerable ____drawingStates)
    {
        var self = active;
        if (self?.tools is not { } ui || self.filling || ui.Map.Drawings != __instance) return;
        try
        {
            self.ResetStroke();
            ui.Close();
            if (ui.Factor == 1 || __instance.GetLocalDrawingMode() != DrawingMode.Drawing) return;
            foreach (var state in ____drawingStates)
            {
                var type = state.GetType();
                if ((ulong)AccessTools.Field(type, "playerId").GetValue(state)! != LocalContext.NetId) continue;
                var pen = AccessTools.Field(type, "currentlyDrawingLine");
                if (pen.GetValue(state) is not Line2D line ||
                    line.SceneFilePath != ui.PenPath || self.widths.TryGetValue(line, out _)) return;
                if (ui.Shared)
                {
                    self.modeOverride = __1;
                    self.current = line;
                    self.stillDrawing = () => ReferenceEquals(pen.GetValue(state), line);
                    self.stroke = new WideStroke(__0, ui.InkDiameter, ui.Factor, Time.GetTicksMsec());
                    return;
                }
                var width = new Width(line.Width, line.Width * ui.Factor, ui.Factor);
                self.widths.Add(line, width);
                line.Width = width.Applied;
                return;
            }
        }
        catch (Exception error) { self.Fail(error); }
    }

    private static void AfterMove(NMapDrawings __instance, Vector2 __0)
    {
        var self = active;
        if (self?.stroke == null || self.filling || self.tools?.Map.Drawings != __instance) return;
        try
        {
            ulong now = Time.GetTicksMsec();
            self.stroke.Add(__0, now);
            if (self.stroke.Ready(now)) self.Fill(__instance);
            // The game copies the line's entire point buffer on each move.
            // Continue long gestures in bounded native lines at the same tip.
            if (self.current is { } line && IsInstanceValid(line) && line.GetPointCount() >= 1024)
            {
                var mode = self.modeOverride;
                __instance.StopLineLocal();
                __instance.BeginLineLocal(__0, mode);
            }
        }
        catch (Exception error) { self.Fail(error); }
    }

    private static void BeforeStop(NMapDrawings __instance)
    {
        var self = active;
        if (self?.stroke == null || self.filling || self.tools?.Map.Drawings != __instance) return;
        try { self.Fill(__instance); }
        catch (Exception error) { self.Fail(error); }
        finally { self.ResetStroke(); }
    }

    private static void Cancel(NMapDrawings __instance)
    {
        if (active?.tools?.Map.Drawings == __instance) active.ResetStroke();
    }

    private void ResetStroke()
    {
        current = null;
        stillDrawing = null;
        modeOverride = null;
        stroke = null;
    }

    private void Fill(NMapDrawings drawings)
    {
        if (!IsInstanceValid(current) || current!.IsQueuedForDeletion() || stillDrawing?.Invoke() != true ||
            !drawings.IsLocalDrawing() || drawings.GetLocalDrawingMode() != DrawingMode.Drawing)
        {
            ResetStroke();
            return;
        }
        // Keep the game's own batching, serialization and cursor handling.
        filling = true;
        try { stroke!.Flush(drawings.UpdateCurrentLinePositionLocal); }
        finally { filling = false; }
    }

    // Right-click normally starts a quick line before the toolbar sees it.
    private static bool BeforeQuickDraw(NMapScreen __instance, InputEvent __0)
    {
        try
        {
            if (__0 is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } b &&
                active?.tools is { } ui && __instance == ui.Map &&
                ActiveScreenContext.Instance.IsCurrent(ui.Map) && ui.Hit(b.GlobalPosition)) return false;
        }
        catch (Exception error) { active?.Fail(error); }
        return true;
    }

    // In latched pen mode the game processes presses before GUI controls.
    // Suppress only a new press inside our own controls, never a release.
    private static bool BeforeDraw(NMouseModeMapDrawingInput __instance, InputEvent __0)
    {
        try
        {
            if (__0 is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } b &&
                active?.tools is { } ui && __instance.GetParent() == ui.Map &&
                ActiveScreenContext.Instance.IsCurrent(ui.Map) && ui.Hit(b.GlobalPosition)) return false;
        }
        catch (Exception error) { active?.Fail(error); }
        return true;
    }

    private void Render()
    {
        if (stop == null) return;
        try
        {
            var run = NRun.Instance;
            var map = IsInstanceValid(run) && run!.IsNodeReady() ? run.GlobalUi?.MapScreen : null;
            if (!IsInstanceValid(map) || !map!.IsInsideTree() || !map.IsNodeReady()) map = null;
            if (tools != null && tools.Map != map)
            {
                ResetStroke();
                tools.Dispose();
                tools = null;
            }
            if (map == null || !map.IsOpen || !map.IsVisibleInTree() ||
                map.GetNode<NMapShareButton>("%ShareButton").IsTakingScreenshot())
            {
                tools?.Close();
                return;
            }
            if (tools == null)
            {
                tools = new BrushTools(map, brush, Fail);
                tools.Mount();
            }
            tools.Update();
            if (stroke?.Ready(Time.GetTicksMsec()) == true) Fill(map.Drawings);
        }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        var disable = stop;
        stop = null;
        if (active == this) active = null;
        if (disable != null) Callable.From(() => disable(error.Message)).CallDeferred();
    }

    public void Dispose()
    {
        stop = null;
        if (active == this) active = null;
        RenderingServer.FramePreDraw -= Render;
        if (brush.WidthFactor == Factor) brush.WidthFactor = null;
        try
        {
            ResetStroke();
            tools?.Dispose();
            foreach (var (line, width) in widths)
                if (IsInstanceValid(line) && line.Width == width.Applied) line.Width = width.Original;
            widths.Clear();
        }
        finally
        {
            foreach (var method in installed) patches.Unpatch(method, HarmonyPatchType.All, Owner);
            installed.Clear();
        }
    }
}
