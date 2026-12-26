using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Nodes;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed partial class Composer : IDisposable
{
    private readonly NRun run;
    private readonly Window window;
    private readonly Conversation chat;
    private readonly Font font;
    private readonly Func<string, bool> publish;
    private readonly Action<Exception> fail;
    private readonly Microphone mic = new();
    private readonly CanvasLayer layer = new() { Name = "OCU_ChatInput", Layer = 127 };
    private readonly Control icon = new() { Name = "Chat", Size = new(68, 68), PivotOffset = new(34, 34), MouseDefaultCursorShape = Control.CursorShape.PointingHand };
    private readonly Control surface = new() { Name = "Keyboard", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Control drawer = new() { Name = "History", MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly TextEdit edit = new()
    {
        Name = "Message",
        WrapMode = TextEdit.LineWrappingMode.Boundary,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        ScrollPastEndOfFile = false,
        ContextMenuEnabled = false,
        CaretBlink = true,
        ShortcutKeysEnabled = true,
        VirtualKeyboardEnabled = false,
        MiddleMousePasteEnabled = false
    };
    private Layout Lang => chat.Language;
    private string Mode => chat.Mode;
    private bool Chinese => Lang.Id is "zhs" or "zht";
    private bool open, hot, pressed, editScrolling;
    private float slide, history, goal, iconScale = 1, menuSlide;
    private int menu, firstOption;
    private Vector2 screen, cursor;
    private ulong last;
    private readonly record struct Target(Rect2 Box, string Action);
    private readonly List<Target> targets = [];
    private string down = "";
    private ulong repeatAt;
    private bool disposed;
    private Node? notifications;
    private ulong nextNotificationCheck;
    private float iconLimit = float.PositiveInfinity;

    internal Composer(NRun parent, Conversation data, Font face, Func<string, bool> send, Action<Exception> error)
    {
        (run, chat, font, publish, fail) = (parent, data, face, send, error);
        if (run.HasNode(layer.Name.ToString())) throw new InvalidOperationException("Duplicate chat keyboard");
        layer.AddChild(icon);
        layer.AddChild(surface);
        surface.AddChild(edit);
        surface.AddChild(drawer);
        edit.AddThemeFontOverride("font", font);
        edit.AddThemeFontSizeOverride("font_size", Overlay.Size);
        edit.AddThemeConstantOverride("outline_size", 7);
        edit.AddThemeColorOverride("font_outline_color", Colors.White);
        edit.AddThemeColorOverride("font_color", Colors.Black);
        edit.AddThemeColorOverride("caret_color", new Color("9afbed"));
        edit.AddThemeColorOverride("selection_color", new Color("589992"));
        foreach (var state in new[] { "normal", "focus", "read_only" }) edit.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        icon.Draw += () => Guard(DrawIcon);
        icon.MouseEntered += () => hot = true;
        icon.MouseExited += () => hot = false;
        icon.GuiInput += e => Guard(() =>
        {
            if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } m) return;
            if (m.Pressed) pressed = true;
            else if (pressed)
            {
                pressed = false;
                if (new Rect2(Vector2.Zero, icon.Size).HasPoint(m.Position)) Toggle();
            }
            icon.AcceptEvent();
        });
        surface.Draw += () => Guard(Paint);
        drawer.Draw += () => Guard(PaintHistory);
        surface.GuiInput += e => Guard(() => Pointer(e));
        drawer.GuiInput += e => Guard(() => HistoryPointer(e));
        edit.GuiInput += e => Guard(() => Editor(e));
        parent.TreeExiting += LostFocus;
        window = parent.GetWindow();
        window.FocusExited += LostFocus;
        run.AddChild(layer);
    }

    private void Guard(Action call)
    {
        if (disposed) return;
        try { call(); } catch (Exception error) { fail(error); }
    }
    private void LostFocus()
    {
        pressed = editScrolling = false;
        down = "";
        grip = 0;
        mic.Dispose();
    }
    private void Toggle()
    {
        SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
        open = !open;
        menu = 0;
        goal = 0;
        if (open)
        {
            surface.Visible = true;
            surface.MouseFilter = Control.MouseFilterEnum.Stop;
            FocusEditor();
            Prepare();
        }
        else
        {
            LostFocus();
            if (edit.HasFocus()) edit.ReleaseFocus();
            surface.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
    }
    private void FocusEditor()
    {
        edit.GrabFocus();
        // The in-game layout composes physical key positions. Do not start a
        // second, OS-level composition while this editor has keyboard focus.
        DisplayServer.WindowSetImeActive(false, window.GetWindowId());
    }
    private void Prepare()
    {
        if (Mode == "ink") Handwriting.Prepare();
        if (Mode is "pin" or "wubi" or "nine" or "stroke") _ = Lexicon.For(Mode);
    }
    internal void Tick(ulong now)
    {
        var map = run.GlobalUi.TopBar?.Map;
        if (map == null || !GodotObject.IsInstanceValid(map) || !map.IsInsideTree()) return;
        screen = run.GetViewport().GetVisibleRect().Size;
        var center = map.GetGlobalTransformWithCanvas() * (map.Size * .5f);
        // A pending RitsuLib notification can cover the same spot and take
        // the click. Give it room without hiding or intercepting its actions.
        if (now >= nextNotificationCheck && !pressed)
        {
            nextNotificationCheck = now + 150;
            if (!GodotObject.IsInstanceValid(notifications) || !notifications!.IsInsideTree())
                notifications = NGame.Instance?.GetNodeOrNull<Node>("RitsuToastHost/Root");
            iconLimit = float.PositiveInfinity;
            if (notifications != null)
            {
                for (int i = 0; i < notifications.GetChildCount(); i++)
                {
                    if (notifications.GetChild(i) is not Control toast || !toast.IsVisibleInTree()) continue;
                    var bounds = toast.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, toast.Size);
                    if (bounds.Position.Y < center.Y + 34 && bounds.End.Y > center.Y - 34 &&
                        bounds.Position.X > screen.X * .55f && bounds.End.X >= center.X - 115)
                        iconLimit = Math.Min(iconLimit, bounds.Position.X - 46);
                }
            }
        }
        center.X = Math.Min(iconLimit, center.X - Math.Max(76, map.Size.X - 5));
        icon.Position = (center - icon.PivotOffset).Round();
        icon.Visible = map.IsVisibleInTree();
        float dt = last == 0 ? 0 : Math.Min(.1f, (now - last) / 1000f);
        last = now;
        float next = Mathf.MoveToward(iconScale, pressed ? .88f : hot ? 1.1f : 1, dt * 3);
        if (next != iconScale) { iconScale = next; icon.Scale = Vector2.One * next; icon.QueueRedraw(); }
        if (!open && slide == 0) return;
        if (open && surface.GetViewport().GuiGetFocusOwner() is { } focus && focus != edit && !surface.IsAncestorOf(focus))
            Toggle();
        if (!icon.Visible && open) Toggle();
        slide = Mathf.MoveToward(slide, open ? 1 : 0, dt * 5);
        if (slide == 0) { surface.Visible = false; return; }
        if (open && !edit.HasFocus() && run.GetViewport().GuiGetFocusOwner() == null) FocusEditor();
        if (mic.Tick(now) is { Length: > 0 } voice) Insert(Lexicon.SpeechText(voice, Lang.Id));
        if (pending && Ready()) Refresh();
        if (inkResult is { IsCompleted: true } completed)
        {
            inkResult = null;
            SetWords(completed.IsCompletedSuccessfully ? completed.Result : []);
        }
        if (down == "back" && now >= repeatAt) { Back(); repeatAt = now + 55; }
        float ease = 1 - MathF.Pow(1 - slide, 3);
        surface.Size = screen;
        surface.Modulate = new Color(1, 1, 1, ease);
        float width = Math.Min(1120, screen.X * .78f);
        edit.Position = new Vector2((screen.X - width) * .5f, screen.Y * .5f - 136 + 24 * (1 - ease));
        edit.Size = new(width, 132);
        menuSlide = Mathf.MoveToward(menuSlide, menu == 0 ? 0 : 1, dt * 7);
        if (grip == 0) history = Mathf.MoveToward(history, goal, dt * 3);
        drawer.Size = new(history * screen.X + 42, screen.Y);
        drawer.Position = new(screen.X - drawer.Size.X, 0);
        drawer.QueueRedraw();
        surface.QueueRedraw();
    }

    public void Dispose()
    {
        disposed = true;
        mic.Dispose();
        if (GodotObject.IsInstanceValid(run)) run.TreeExiting -= LostFocus;
        if (GodotObject.IsInstanceValid(window)) window.FocusExited -= LostFocus;
        if (GodotObject.IsInstanceValid(layer)) { layer.Visible = false; layer.QueueFree(); }
        foreach (var box in styles.Values) box.Dispose();
    }
}
