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
    private readonly Control icon = new() { Name = "OCU_Chat", Visible = false, Size = new(68, 68), PivotOffset = new(34, 34), MouseDefaultCursorShape = Control.CursorShape.PointingHand };
    private readonly Control clockGap = new() { Name = "OCU_ClockGap", MouseFilter = Control.MouseFilterEnum.Ignore };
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
    private bool disposed, keyboardDirty = true, historyDirty = true;
    private string hoverKey = "";
    private Vector2 lastScreen;
    private (bool, bool, bool) lastMic;
    private int historyCount = -1;
    private Node? notifications;
    private ulong nextNotificationCheck;
    private float iconLimit = float.PositiveInfinity;

    internal Composer(NRun parent, Conversation data, Font face, Func<string, bool> send, Action<Exception> error)
    {
        (run, chat, font, publish, fail) = (parent, data, face, send, error);
        if (run.HasNode(layer.Name.ToString())) throw new InvalidOperationException("Duplicate chat keyboard");
        layer.AddChild(surface);
        surface.AddChild(edit);
        surface.AddChild(drawer);
        edit.AddThemeFontOverride("font", font);
        edit.AddThemeFontSizeOverride("font_size", Overlay.Size);
        edit.AddThemeConstantOverride("outline_size", 0);
        edit.AddThemeColorOverride("font_color", Muted);
        edit.AddThemeColorOverride("font_selected_color", Ivory);
        edit.AddThemeColorOverride("caret_color", new Color("9afbed"));
        edit.AddThemeColorOverride("selection_color", new Color("589992"));
        foreach (var state in new[] { "normal", "focus", "read_only" }) edit.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        icon.Draw += () => Guard(DrawIcon);
        icon.MouseEntered += () => { hot = true; if (DictionaryMode) Prepare(); };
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
        edit.TextChanged += () => keyboardDirty = true;
        edit.Draw += SuppressIme;
        edit.FocusEntered += SuppressIme;
        surface.MouseExited += () => { cursor = new(-1, -1); hoverKey = ""; keyboardDirty = true; };
        parent.TreeExiting += LostFocus;
        window = parent.GetWindow();
        window.FocusExited += LostFocus;
        window.FocusEntered += SuppressIme;
        // Only the editor needs an overlay. The launcher must inherit the
        // native HUD's fade, clipping, and stacking below the game transition.
        run.GlobalUi.TopBar.AddChild(icon);
        // Let the native container lay out the entire clock, including its icon,
        // when the map opens or the duration changes to hours.
        var bar = run.GlobalUi.TopBar;
        if (bar.Timer.GetParent() is HBoxContainer row && bar.Map.GetParent() == row)
        {
            row.AddChild(clockGap);
            row.MoveChild(clockGap, bar.Timer.GetIndex() + 1);
        }
        run.AddChild(layer);
    }

    private void Guard(Action call)
    {
        if (disposed) return;
        try { call(); } catch (Exception error) { fail(error); }
    }
    private void LostFocus()
    {
        keyboardDirty = true;
        pressed = editScrolling = false;
        down = "";
        grip = 0;
        mic.Dispose();
    }
    private void Toggle()
    {
        SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
        keyboardDirty = historyDirty = true;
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
        SuppressIme();
    }

    // A focused Godot TextEdit reactivates IME during its native draw.
    // Its draw signal runs afterwards, before the next physical key arrives.
    private void SuppressIme()
    {
        if (disposed || !open || !edit.HasFocus()) return;
        if (edit.HasImeText()) edit.CancelIme();
        DisplayServer.WindowSetImeActive(false, window.GetWindowId());
    }
    private void Prepare()
    {
        if (Mode == "ink") Handwriting.Prepare();
        if (Mode is "pin" or "wubi" or "nine" or "stroke") _ = Lexicon.For(Mode);
    }
    internal void Tick(ulong now)
    {
        var bar = run.GlobalUi.TopBar;
        var map = bar?.Map;
        if (bar == null || !GodotObject.IsInstanceValid(map) || !map!.IsInsideTree())
        {
            if (GodotObject.IsInstanceValid(icon)) icon.Hide();
            return;
        }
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
        var toBar = bar.GetGlobalTransformWithCanvas().AffineInverse();
        var localCenter = toBar * center;
        localCenter.X -= Math.Max(76, map.Size.X - 5);
        if (float.IsFinite(iconLimit))
            localCenter.X = Math.Min(localCenter.X, (toBar * new Vector2(iconLimit, center.Y)).X);
        icon.Position = (localCenter - icon.PivotOffset).Round();
        icon.Visible = map.IsVisibleInTree();
        if (clockGap.IsInsideTree())
        {
            float width = Mathf.Ceil((toBar * center).X - localCenter.X + 8);
            if (clockGap.CustomMinimumSize.X != width) clockGap.CustomMinimumSize = new(width, 0);
            bool reserve = icon.Visible && bar.Timer.IsVisibleInTree();
            if (clockGap.Visible != reserve) clockGap.Visible = reserve;
        }
        bool blocked = NGame.Instance?.Transition?.InTransition == true;
        icon.MouseFilter = blocked ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        if (blocked) hot = pressed = false;
        float dt = last == 0 ? 0 : Math.Min(.1f, (now - last) / 1000f);
        last = now;
        float next = Mathf.MoveToward(iconScale, pressed ? .88f : hot ? 1.1f : 1, dt * 3);
        if (next != iconScale) { iconScale = next; icon.Scale = Vector2.One * next; icon.QueueRedraw(); }
        if (!open && slide == 0) return;
        if (open && surface.GetViewport().GuiGetFocusOwner() is { } focus && focus != edit && !surface.IsAncestorOf(focus))
            Toggle();
        if (!icon.Visible && open) Toggle();
        float oldSlide = slide, oldMenu = menuSlide, oldHistory = history;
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
        var micState = (mic.Listening, mic.Busy, mic.Error);
        if (lastMic != micState) { lastMic = micState; keyboardDirty = true; }
        bool resized = lastScreen != screen;
        if (resized || slide != oldSlide)
        {
            float ease = 1 - MathF.Pow(1 - slide, 3);
            surface.Size = screen;
            surface.Modulate = new Color(1, 1, 1, ease);
            float width = Math.Min(1120, screen.X * .60f);
            edit.Position = new Vector2((screen.X - width) * .5f, screen.Y * .5f - 136 + 24 * (1 - ease));
            edit.Size = new(width, 132);
            keyboardDirty = true;
        }
        menuSlide = Mathf.MoveToward(menuSlide, menu == 0 ? 0 : 1, dt * 7);
        if (grip == 0) history = Mathf.MoveToward(history, goal, dt * 3);
        // Keep the sheet at half width. Only move it through the viewport edge.
        if (resized)
        {
            drawer.Size = new(screen.X * .5f + 42, screen.Y);
            lastScreen = screen;
            historyDirty = true;
        }
        var drawerAt = new Vector2(Mathf.Round(screen.X * (1 - history)) - 42, 0);
        if (drawer.Position != drawerAt) drawer.Position = drawerAt;
        if ((oldHistory == 0) != (history == 0) || historyCount != chat.Lines.Count)
            historyDirty = true;
        if (historyDirty)
        {
            historyCount = chat.Lines.Count;
            historyDirty = false;
            drawer.QueueRedraw();
        }
        if (keyboardDirty || menuSlide != oldMenu)
        {
            keyboardDirty = false;
            surface.QueueRedraw();
        }
    }

    public void Dispose()
    {
        disposed = true;
        if (GodotObject.IsInstanceValid(clockGap)) { clockGap.Hide(); clockGap.QueueFree(); }
        mic.Dispose();
        if (GodotObject.IsInstanceValid(run)) run.TreeExiting -= LostFocus;
        if (GodotObject.IsInstanceValid(window))
        {
            window.FocusExited -= LostFocus;
            window.FocusEntered -= SuppressIme;
        }
        if (GodotObject.IsInstanceValid(icon)) { icon.Hide(); icon.QueueFree(); }
        if (GodotObject.IsInstanceValid(layer)) { layer.Visible = false; layer.QueueFree(); }
        foreach (var box in styles.Values) box.Dispose();
    }
}
