using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using OppressiveCombatUI.Core;
using System.Reflection;

namespace OppressiveCombatUI.Modules.MapUI;

internal sealed class Module : IUiModule
{
    private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;
    private const string PatchOwner = "OppressiveCombatUI.MapUI";
    private static readonly MethodInfo? CursorUpdate = typeof(NMapDrawings).GetMethod(
        "UpdateLocalCursor", Fields, null, Type.EmptyTypes, null);
    private readonly Harmony harmony = new(PatchOwner);
    private static Module? active;
    private static readonly FieldInfo? Tilted = typeof(NCursorManager).GetField("_overriddenCursorTilted", Fields);
    private static readonly FieldInfo? Flat = typeof(NCursorManager).GetField("_overriddenCursorNotTilted", Fields);
    private SceneTree? tree;
    private Action<string>? stop;
    private HandPair? rig;
    private readonly HistoryLayer history = new();
    private ulong lastTick;
    private NMapScreen? screen;
    private NCursorManager? owner;
    private Image? clear;
    private Image? originalFlat, originalTilted;
    private Vector2 originalHotspot;

    public void Attach(Action<string> disable)
    {
        stop = disable;
        Callable.From(() =>
        {
            if (stop == null) return;
            try
            {
                if (Tilted == null || Flat == null) throw new InvalidOperationException("无法识别当前光标所有者");
                if (CursorUpdate?.ReturnType != typeof(void))
                    throw new InvalidOperationException("无法识别地图光标刷新方法");
                harmony.Patch(CursorUpdate, prefix: new HarmonyMethod(typeof(Module), nameof(BeforeLocalCursor))
                    { priority = Priority.Last });
                active = this;
                tree = (SceneTree)Engine.GetMainLoop();
                tree.ProcessFrame += Update;
            }
            catch (Exception ex) { Fail(ex); }
        }).CallDeferred();
    }

    private bool OwnsCursor(NCursorManager manager) =>
        clear != null && ReferenceEquals(Flat!.GetValue(manager), clear)
                      && ReferenceEquals(Tilted!.GetValue(manager), clear);

    // Tool changes can replace the OS cursor several times between process
    // frames. Only defer this map's visual refresh while both slots are ours.
    private static bool BeforeLocalCursor(NMapDrawings __instance)
    {
        var module = active;
        if (module?.stop == null || module.owner == null) return true;
        try
        {
            var map = module.screen;
            if (!GodotObject.IsInstanceValid(map) || map!.Drawings != __instance ||
                !map.IsOpen || !map.IsVisibleInTree() || map.IsTraveling ||
                !GodotObject.IsInstanceValid(module.rig?.Root) || !module.rig!.Root.IsVisibleInTree() ||
                !GodotObject.IsInstanceValid(module.owner) || module.owner != NGame.Instance?.CursorManager ||
                !module.OwnsCursor(module.owner))
                return true;

            // Remember the latest mode, not the mode at the start of the
            // gesture. Release restores it on focus loss or a UI handoff.
            (module.originalFlat, module.originalTilted, module.originalHotspot) =
                NativeCursor(__instance.GetLocalDrawingMode());
            return false;
        }
        catch (Exception ex)
        {
            module.Fail(ex);
            return true;
        }
    }

    private static (Image? Flat, Image? Tilted, Vector2 Hotspot) NativeCursor(DrawingMode mode)
    {
        if (mode != DrawingMode.Drawing && mode != DrawingMode.Erasing)
            return (null, null, Vector2.Zero);
        bool erase = mode == DrawingMode.Erasing;
        return (
            PreloadManager.Cache.GetAsset<Image>(erase ? NMapDrawings.erasingCursorPath : NMapDrawings.drawingCursorPath),
            PreloadManager.Cache.GetAsset<Image>(erase ? NMapDrawings.erasingCursorTiltedPath : NMapDrawings.drawingCursorTiltedPath),
            erase ? NMapDrawings.erasingCursorHotspot : NMapDrawings.drawingCursorHotspot);
    }

    private void Update()
    {
        if (stop == null) return;
        try
        {
            var run = NRun.Instance;
            var map = GodotObject.IsInstanceValid(run) && run!.IsNodeReady() ? run.GlobalUi?.MapScreen : null;
            if (screen != null && (screen != map || !GodotObject.IsInstanceValid(screen)))
                Detach();

            if (!GodotObject.IsInstanceValid(map) || !map!.IsInsideTree() || !map.IsOpen ||
                !map.IsVisibleInTree() || map.IsTraveling || !ActiveScreenContext.Instance.IsCurrent(map))
            {
                history.Restore();
                Release();
                return;
            }
            // A history card may itself become the hovered control. Keep its draw order
            // stable for the entire map view, including frames when the OS cursor takes over.
            history.Update(NGame.Instance?.HoverTipsContainer);
            if (NControllerManager.Instance?.InputType != InputType.MouseAndKeyboard ||
                !map.GetWindow().HasFocus() || Input.MouseMode != Input.MouseModeEnum.Visible ||
                Input.GetCurrentCursorShape() != Input.CursorShape.Arrow)
            {
                Release();
                return;
            }
            var viewport = map.GetViewport();
            var rect = viewport.GetVisibleRect();
            var mouse = viewport.GetMousePosition();
            var hovered = viewport.GuiGetHoveredControl();
            bool inside = rect.HasPoint(mouse);
            if (rect.Size.X < 1 || rect.Size.Y < 1 ||
                (inside && hovered != null && hovered != map && !map.IsAncestorOf(hovered)))
            {
                Release();
                return;
            }

            var manager = NGame.Instance!.CursorManager;
            // Losing either slot ends this handoff, even if the map stays open.
            bool changed = owner != null && (owner != manager || !OwnsCursor(manager));
            if (changed) Release();
            // Follow the same effective tool as the map buttons, including temporary overrides.
            var mode = map.Drawings.GetLocalDrawingMode();
            if (owner == null)
            {
                if (!inside && !changed) return;
                var flat = Flat!.GetValue(manager);
                var tilted = Tilted!.GetValue(manager);
                // Hover effects (e.g. at a rest site) can outlive the screen that
                // set them. Yield without writing either slot and retry next frame.
                // Native pen and eraser always use two distinct images.
                if (flat != null || tilted != null)
                {
                    if (flat == null || tilted == null || ReferenceEquals(flat, tilted)) return;
                    var native = NativeCursor(mode);
                    if (!ReferenceEquals(flat, native.Flat) || !ReferenceEquals(tilted, native.Tilted)) return;
                    (originalFlat, originalTilted, originalHotspot) = native;
                }
            }

            if (rig == null)
            {
                rig = new HandPair();
                screen = map;
                rig.Root.ZIndex = HistoryLayer.Hands;
                map.AddChild(rig.Root);
                map.TreeExiting += Detach;
                map.VisibilityChanged += OnVisibility;
            }
            if (!GodotObject.IsInstanceValid(rig.Root) || rig.Root.GetParent() != map)
                throw new InvalidOperationException("换手节点失去原挂载点");
            bool erasing = mode == DrawingMode.Erasing;
            bool down = map.Drawings.IsLocalDrawing() || (!erasing &&
                QuillMotion.Pressing(Input.IsMouseButtonPressed(MouseButton.Left), Input.IsMouseButtonPressed(MouseButton.Right)));
            rig.Root.Transform = map.GetGlobalTransformWithCanvas().AffineInverse();
            // Engine time may be scaled or capped during a slow frame. Keep
            // the UI handoff on the real clock, independent of simulation time.
            ulong now = Time.GetTicksUsec();
            double delta = lastTick == 0 ? 0 : (now - lastTick) / 1_000_000d;
            lastTick = now;
            rig.Update(rect, mouse, delta, down, erasing);
            rig.Root.Visible = true;
            if (owner == null)
            {
                clear ??= Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
                clear.Fill(Colors.Transparent);
                owner = manager;
                manager.OverrideCursor(clear, clear, Vector2.Zero);
            }
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void OnVisibility()
    {
        if (screen?.IsVisibleInTree() == true) return;
        history.Restore();
        Release();
    }

    private void Release()
    {
        if (owner == null) return;
        var previous = owner;
        owner = null;
        if (GodotObject.IsInstanceValid(rig?.Root)) rig!.Root.Visible = false;
        if (GodotObject.IsInstanceValid(previous) && OwnsCursor(previous))
        {
            if (originalFlat != null && originalTilted != null &&
                GodotObject.IsInstanceValid(screen) && screen!.IsOpen)
                previous.OverrideCursor(originalTilted, originalFlat, originalHotspot);
            else previous.StopOverridingCursor();
        }
        originalFlat = originalTilted = null;
        lastTick = 0;
        rig?.Reset();
    }

    private void Detach()
    {
        history.Restore();
        Release();
        if (GodotObject.IsInstanceValid(screen))
        {
            screen!.TreeExiting -= Detach;
            screen.VisibilityChanged -= OnVisibility;
        }
        if (GodotObject.IsInstanceValid(rig?.Root))
        {
            rig!.Root.Visible = false;
            if (rig.Root.GetParent() == screen) rig.Root.QueueFree();
        }
        rig = null;
        screen = null;
    }

    private void Fail(Exception ex)
    {
        var disable = stop;
        stop = null;
        if (disable != null) Callable.From(() => disable(ex.Message)).CallDeferred();
    }

    public void Dispose()
    {
        stop = null;
        if (active == this) active = null;
        if (GodotObject.IsInstanceValid(tree)) tree!.ProcessFrame -= Update;
        Detach();
        clear?.Dispose();
        clear = null;
        if (CursorUpdate != null) harmony.Unpatch(CursorUpdate, HarmonyPatchType.Prefix, PatchOwner);
    }
}
