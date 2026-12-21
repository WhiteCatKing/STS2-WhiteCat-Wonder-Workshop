using Godot;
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
    private static readonly FieldInfo? Tilted = typeof(NCursorManager).GetField("_overriddenCursorTilted", Fields);
    private static readonly FieldInfo? Flat = typeof(NCursorManager).GetField("_overriddenCursorNotTilted", Fields);
    private SceneTree? tree;
    private Action<string>? stop;
    private HandPair? rig;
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
                tree = (SceneTree)Engine.GetMainLoop();
                tree.ProcessFrame += Update;
            }
            catch (Exception ex) { Fail(ex); }
        }).CallDeferred();
    }

    private bool OwnsCursor(NCursorManager manager) =>
        clear != null && ReferenceEquals(Flat!.GetValue(manager), clear)
                      && ReferenceEquals(Tilted!.GetValue(manager), clear);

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
                !map.IsVisibleInTree() || map.IsTraveling || !ActiveScreenContext.Instance.IsCurrent(map) ||
                NControllerManager.Instance?.InputType != InputType.MouseAndKeyboard ||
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
            // Vanilla replaces the cursor on tool changes. Reacquire it without
            // interrupting the current trip, even when the mouse just left the window.
            bool changed = owner != null && (owner != manager || !OwnsCursor(manager));
            if (changed) Release(resetMotion: false);
            if (owner == null)
            {
                if (!inside && !changed) return;
                var mode = map.Drawings.GetLocalDrawingMode();
                var flat = Flat!.GetValue(manager);
                var tilted = Tilted!.GetValue(manager);
                if (flat != null || tilted != null)
                {
                    bool erase = mode == DrawingMode.Erasing;
                    string path = erase ? NMapDrawings.erasingCursorPath : NMapDrawings.drawingCursorPath;
                    string tilt = erase ? NMapDrawings.erasingCursorTiltedPath : NMapDrawings.drawingCursorTiltedPath;
                    if ((!erase && mode != DrawingMode.Drawing) ||
                        !ReferenceEquals(flat, PreloadManager.Cache.GetAsset<Image>(path)) ||
                        !ReferenceEquals(tilted, PreloadManager.Cache.GetAsset<Image>(tilt)))
                        throw new InvalidOperationException("已有自定义地图光标，保留现有效果");
                    originalHotspot = erase ? NMapDrawings.erasingCursorHotspot : NMapDrawings.drawingCursorHotspot;
                    originalFlat = (Image)flat!;
                    originalTilted = (Image)tilted!;
                }
            }

            if (rig == null)
            {
                rig = new HandPair();
                screen = map;
                rig.Root.ZIndex = 100;
                map.AddChild(rig.Root);
                map.TreeExiting += Detach;
                map.VisibilityChanged += OnVisibility;
            }
            if (!GodotObject.IsInstanceValid(rig.Root) || rig.Root.GetParent() != map)
                throw new InvalidOperationException("换手节点失去原挂载点");
            bool down = QuillMotion.Pressing(Input.IsMouseButtonPressed(MouseButton.Left),
                Input.IsMouseButtonPressed(MouseButton.Right));
            rig.Root.Transform = map.GetGlobalTransformWithCanvas().AffineInverse();
            // Engine time may be scaled or capped during a slow frame. Keep
            // the UI handoff on the real clock, independent of simulation time.
            ulong now = Time.GetTicksUsec();
            double delta = lastTick == 0 ? 0 : (now - lastTick) / 1_000_000d;
            lastTick = now;
            rig.Update(rect, mouse, delta, down, Input.IsMouseButtonPressed(MouseButton.Middle));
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
        if (screen?.IsVisibleInTree() != true) Release();
    }

    private void Release(bool resetMotion = true)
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
        if (resetMotion)
        {
            lastTick = 0;
            rig?.Reset();
        }
    }

    private void Detach()
    {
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
        if (GodotObject.IsInstanceValid(tree)) tree!.ProcessFrame -= Update;
        Detach();
        clear?.Dispose();
        clear = null;
    }
}
