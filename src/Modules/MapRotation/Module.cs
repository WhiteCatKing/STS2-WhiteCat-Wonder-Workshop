using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using OppressiveCombatUI.Core;
using System.Reflection;

namespace OppressiveCombatUI.Modules.MapRotation;

internal sealed class Module : IUiModule
{
    private const string Owner = "OppressiveCombatUI.MapRotation";
    private readonly Harmony patches = new(Owner);
    private readonly List<MethodInfo> installed = new();
    private static Module? active;
    private Action<string>? stop;
    private MapView? view;
    private bool horizontal = true;
    private float zoom = 1;

    public void Attach(Action<string> disable)
    {
        stop = disable;
        Callable.From(() =>
        {
            if (stop == null) return;
            try
            {
                try { horizontal = Preference.Read(Preference.Location); }
                catch (Exception e) { GD.PrintErr($"[{Owner}] 方向读取失败 {e.Message}"); }
                try { zoom = Preference.ReadZoom(Preference.ZoomPath); }
                catch (Exception e) { GD.PrintErr($"[{Owner}] 视距读取失败 {e.Message}"); }
                PatchCoordinates(typeof(NMapScreen), "ProcessMouseEvent", "GetNetPositionFromScreenPosition");
                PatchCoordinates(typeof(NMouseHeldMapDrawingInput), "_Ready", "_Input");
                PatchCoordinates(typeof(NMouseModeMapDrawingInput), "_Input", "ProcessMouseDrawingEvent");
                PatchCoordinates(typeof(NControllerMapDrawingInput), "_Process");
                Patch(typeof(NMapScreen), "ProcessMouseEvent", nameof(AfterMouse), false);
                Patch(typeof(NMapScreen), "UpdateScrollPosition", nameof(BeforeScroll), true);
                Patch(typeof(NMouseModeMapDrawingInput), "ProcessMouseDrawingEvent", nameof(BeforeDraw), true);
                active = this;
                // Runs after native scrolling and tweens, before canvas rendering.
                RenderingServer.FramePreDraw += Render;
            }
            catch (Exception e) { Fail(e); }
        }).CallDeferred();
    }

    private void Patch(Type type, string method, string handler, bool before)
    {
        var target = AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(method);
        var patch = new HarmonyMethod(typeof(Module), handler) { priority = Priority.Last };
        patches.Patch(target, prefix: before ? patch : null, postfix: before ? null : patch);
        if (!installed.Contains(target)) installed.Add(target);
    }

    private void PatchCoordinates(Type type, params string[] names)
    {
        foreach (var name in names)
        {
            var target = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(name);
            patches.Patch(target, transpiler: new HarmonyMethod(typeof(Module), nameof(UseScaledInverse))
                { priority = Priority.Last });
            installed.Add(target);
        }
    }

    // Only the map's screen-to-paper conversions assume an orthonormal basis.
    // Leave every button, colour, stroke, serialisation and message untouched.
    private static IEnumerable<CodeInstruction> UseScaledInverse(IEnumerable<CodeInstruction> code)
    {
        var original = AccessTools.Method(typeof(Transform2D), nameof(Transform2D.Inverse));
        var affine = AccessTools.Method(typeof(Transform2D), nameof(Transform2D.AffineInverse));
        var replacement = AccessTools.Method(typeof(Module), nameof(Inverse));
        bool found = false;
        foreach (var instruction in code)
        {
            if (instruction.Calls(original))
            {
                instruction.operand = replacement;
                found = true;
            }
            if (instruction.Calls(affine))
                found = true;
            yield return instruction;
        }
        if (!found) throw new InvalidOperationException("无法识别地图坐标换算，保留原版显示");
    }

    private static Transform2D Inverse(in Transform2D transform) =>
        active?.view is { Zoom: < 1 } && transform.Determinant() != 0
            ? transform.AffineInverse() : transform.Inverse();

    private void SaveZoom(float value, bool commit)
    {
        zoom = value;
        if (!commit) return;
        try { Preference.WriteZoom(Preference.ZoomPath, zoom); }
        catch (Exception e) { GD.PrintErr($"[{Owner}] 视距仅在本次有效 {e.Message}"); }
    }

    private void Render()
    {
        if (stop == null) return;
        try
        {
            var run = NRun.Instance;
            var map = GodotObject.IsInstanceValid(run) && run!.IsNodeReady() ? run.GlobalUi?.MapScreen : null;
            if (!GodotObject.IsInstanceValid(map) || !map!.IsInsideTree() || !map.IsNodeReady()) map = null;
            if (view != null && !ReferenceEquals(view.Map, map))
            {
                view.Dispose();
                view = null;
            }
            if (map == null) return;
            if (view == null && map.IsOpen && map.IsVisibleInTree() &&
                !map.GetNode<NMapShareButton>("%ShareButton").IsTakingScreenshot())
                view = new MapView(map, horizontal, Toggle, zoom, SaveZoom, Fail);
            view?.Advance();
        }
        catch (Exception e) { Fail(e); }
    }

    private void Toggle()
    {
        if (stop == null || view == null) return;
        try
        {
            if (!view.Active || view.Map.IsTraveling || !ActiveScreenContext.Instance.IsCurrent(view.Map)) return;
            view.Turn.Toggle();
            horizontal = view.Turn.Horizontal;
            SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
            try { Preference.Write(Preference.Location, horizontal); }
            catch (Exception e) { GD.PrintErr($"[{Owner}] 方向仅在本次有效 {e.Message}"); }
        }
        catch (Exception e) { Fail(e); }
    }

    // Vanilla already added Relative.Y. Replace only that contribution,
    // without changing the input event, wheel, buttons or drawing coordinates.
    private static void AfterMouse(NMapScreen __instance, InputEvent __0,
        bool ____isDragging, NMapDrawingInput? ____drawingInput, ref Vector2 ____targetDragPos)
    {
        if (!____isDragging || ____drawingInput != null || __0 is not InputEventMouseMotion motion) return;
        var module = active;
        try
        {
            if (module?.view is { } v && v.Map == __instance && v.Active && (v.Turn.Angle != 0 || v.Zoom != 1))
                ____targetDragPos.Y += v.Turn.Project(motion.Relative) / v.Zoom - motion.Relative.Y;
        }
        catch (Exception e) { module?.Fail(e); }
    }

    private static void BeforeScroll(NMapScreen __instance, double __0, bool ____isDragging,
        ref Vector2 ____targetDragPos)
    {
        if (____isDragging) return;
        var module = active;
        try
        {
            if (module?.view is { } v && v.Map == __instance && v.Active && (v.Turn.Horizontal || v.Zoom != 1) && v.Turn.AtRest)
                ____targetDragPos.Y = v.Rebound(____targetDragPos.Y, (float)__0);
        }
        catch (Exception e) { module?.Fail(e); }
    }

    // The latched drawing tool watches _Input before GUI hit testing. Do not
    // start a stray line when the user clicks our button. Always allow releases.
    private static bool BeforeDraw(NMouseModeMapDrawingInput __instance, InputEvent __0)
    {
        var module = active;
        try
        {
            if (__0 is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b &&
                module?.view is { } v && __instance.GetParent() == v.Map &&
                ActiveScreenContext.Instance.IsCurrent(v.Map) && v.OnButton(b.GlobalPosition)) return false;
        }
        catch (Exception e) { module?.Fail(e); }
        return true;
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
        try { view?.Dispose(); }
        finally
        {
            foreach (var method in installed) patches.Unpatch(method, HarmonyPatchType.All, Owner);
            installed.Clear();
        }
    }
}
