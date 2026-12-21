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
    private QuillRig? rig;
    private QuillMotion motion = new();
    private NMapScreen? screen;
    private NCursorManager? owner;
    private Image? clear;
    private Image? originalQuill, originalTilted;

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
            // Vanilla replaces (or clears) the override when switching tools.
            // Leave the eraser visible and accept only the game's own quill pair.
            // A right click can replace the vanilla cursor twice (down and up).
            // Keep the running finger springs alive across that handoff.
            if (owner != null && (owner != manager || !OwnsCursor(manager)))
                Release(resetMotion: false);
            if (owner == null)
            {
                if (!inside) return;
                var mode = map.Drawings.GetLocalDrawingMode();
                if (mode == DrawingMode.Erasing) return;
                var flat = Flat!.GetValue(manager);
                var tilted = Tilted!.GetValue(manager);
                if (flat != null || tilted != null)
                {
                    const string path = "res://images/packed/common_ui/cursor_quill";
                    if (mode != DrawingMode.Drawing ||
                        !ReferenceEquals(flat, PreloadManager.Cache.GetAsset<Image>(path + ".png")) ||
                        !ReferenceEquals(tilted, PreloadManager.Cache.GetAsset<Image>(path + "_tilted.png")))
                        throw new InvalidOperationException("已有自定义地图光标，保留现有效果");
                    originalQuill = (Image)flat!;
                    originalTilted = (Image)tilted!;
                }
            }

            if (rig == null)
            {
                rig = new QuillRig();
                screen = map;
                rig.Root.ZIndex = 100;
                map.AddChild(rig.Root);
                map.TreeExiting += Detach;
                map.VisibilityChanged += OnVisibility;
            }
            if (!GodotObject.IsInstanceValid(rig.Root) || rig.Root.GetParent() != map)
                throw new InvalidOperationException("羽笔节点失去原挂载点");
            // Only the animated parts lag. The nib follows the nearest point in the viewport.
            float scale = rect.Size.Y / 1080f;
            bool down = QuillMotion.Pressing(Input.IsMouseButtonPressed(MouseButton.Left),
                Input.IsMouseButtonPressed(MouseButton.Right));
            var (tip, pose) = motion.Track(rect, mouse, scale, map.GetProcessDeltaTime(), down);
            rig.Apply(tip, scale, pose);
            rig.Root.Transform = map.GetGlobalTransformWithCanvas().AffineInverse() * rig.Root.Transform;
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
            if (originalQuill != null && originalTilted != null &&
                GodotObject.IsInstanceValid(screen) && screen!.IsOpen)
                previous.OverrideCursor(originalTilted, originalQuill, NMapDrawings.drawingCursorHotspot);
            else previous.StopOverridingCursor();
        }
        originalQuill = originalTilted = null;
        if (resetMotion) motion = new();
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
