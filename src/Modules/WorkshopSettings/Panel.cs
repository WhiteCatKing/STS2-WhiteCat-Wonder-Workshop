using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.WorkshopSettings;

internal sealed class Panel(NRun run, NTopBar bar, ModuleSwitch[] features, Action<Exception> fail) : IDisposable
{
    internal NRun Run => run;
    internal NTopBar Bar => bar;
    private static readonly Color Gold = new("ffda8c"), Ivory = new("fff3d6"), Muted = new("afc4d4");
    private const int Width = 776, Row = 70;
    private int Rows => (features.Length + 1) / 2;
    private int Height => 145 + Rows * Row;
    private readonly Button icon = ButtonAt("OCU_Workshop", 0, 0, 66, 66);
    private readonly CanvasLayer layer = new() { Name = "OCU_WorkshopSettings", Layer = 129, Visible = false };
    private readonly Control shade = new() { Name = "Backdrop", MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Control sheet = new() { Name = "FeaturePanel", MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Button close = ButtonAt("Close", Width - 76, 16, 52, 52);
    private readonly List<(ModuleSwitch Feature, Button Button)> items = [];
    private readonly Font font = GD.Load<Font>("res://fonts/zhs/NotoSansMonoCJKsc-Regular.otf") ?? ThemeDB.FallbackFont;
    private TopBarSlots.Seat? slot;
    private bool disposed;
    private string note = "";
    private ulong noteUntil;

    private static Button ButtonAt(string name, float x, float y, float width, float height) => new()
    {
        Name = name, Position = new(x, y), Size = new(width, height), Flat = true,
        MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        FocusMode = Control.FocusModeEnum.All, MouseFilter = Control.MouseFilterEnum.Stop
    };

    private void Guard(Action action)
    {
        if (disposed) return;
        try { action(); } catch (Exception ex) { fail(ex); }
    }

    internal void Mount(TopBarSlots slots)
    {
        if (bar.HasNode("OCU_Workshop") || run.HasNode("OCU_WorkshopSettings"))
            throw new InvalidOperationException("Duplicate workshop panel");
        icon.PivotOffset = icon.Size / 2;
        icon.TooltipText = "白猫的奇幻工坊 · 功能开关";
        icon.FocusMode = Control.FocusModeEnum.Click;
        Hook(icon, DrawIcon, () => SetOpen(!layer.Visible));
        bar.AddChild(icon);
        slot = slots.Add(bar, icon, 1);

        layer.AddChild(shade);
        shade.AddChild(sheet);
        sheet.Size = new(Width, Height);
        sheet.AddChild(close);
        Hook(close, () =>
        {
            var c = close.IsHovered() || close.HasFocus() ? Gold : Muted;
            close.DrawLine(new(17, 17), new(35, 35), c, 3, true);
            close.DrawLine(new(35, 17), new(17, 35), c, 3, true);
        }, () => SetOpen(false));
        shade.Draw += () => Guard(() => shade.DrawRect(new Rect2(Vector2.Zero, shade.Size), new Color("07121f62")));
        sheet.Draw += () => Guard(DrawSheet);
        shade.GuiInput += e => Guard(() =>
        {
            if (e is not InputEventMouseButton { Pressed: true }) return;
            shade.AcceptEvent();
            SetOpen(false);
        });
        for (int i = 0; i < features.Length; i++)
        {
            var feature = features[i];
            var button = ButtonAt(feature.Id, 26 + i / Rows * 370, 88 + i % Rows * Row, 354, 60);
            sheet.AddChild(button);
            items.Add((feature, button));
            Hook(button, () => DrawItem(feature, button), () =>
            {
                // Do not change subscriptions, focus or Harmony patches from an input callback.
                Callable.From(() => Guard(() => Change(feature, button))).CallDeferred();
            });
        }
        run.AddChild(layer);
    }

    private void Hook(Button button, Action draw, Action click)
    {
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" })
            button.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        button.Draw += () => Guard(draw);
        button.Pressed += () => Guard(click);
        button.FocusEntered += button.QueueRedraw;
        button.FocusExited += button.QueueRedraw;
        button.GuiInput += e => Guard(() =>
        {
            if (layer.Visible && e.IsActionPressed("ui_cancel"))
            {
                button.AcceptEvent();
                SetOpen(false);
            }
        });
    }

    private void Change(ModuleSwitch feature, Button button)
    {
        if (!GodotObject.IsInstanceValid(button) || !button.IsInsideTree()) return;
        feature.Toggle();
        note = feature.Locked ? "此项由 disabled-modules.txt 停用，修改后请重启游戏" :
               feature.Failed ? "此功能已在本次游戏中避让，重启后会重新检查" :
               feature.Unsaved ? "本次已切换，设置未能写入本机" :
               feature.Title + (feature.Running ? "已开启" : "已关闭") + "  ·  已保存到本机";
        noteUntil = Time.GetTicksMsec() + 2800;
        sheet.QueueRedraw();
        button.QueueRedraw();
    }

    internal void Update()
    {
        var now = Time.GetTicksMsec();
        slot!.Place(now, icon.ButtonPressed);
        bool blocked = !icon.IsVisibleInTree() || NGame.Instance?.Transition?.InTransition == true;
        if (icon.Disabled != blocked) icon.Disabled = blocked;
        icon.MouseFilter = blocked ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        if (!layer.Visible) return;
        if (blocked || !run.IsVisibleInTree()) { SetOpen(false); return; }
        var size = run.GetViewport().GetVisibleRect().Size;
        shade.Size = size;
        float y = (icon.GetGlobalTransformWithCanvas() * new Vector2(0, icon.Size.Y)).Y + 16;
        float scale = Math.Min(1, Math.Min((size.X - 32) / Width, (size.Y - y - 16) / Height));
        if (scale <= 0) { SetOpen(false); return; }
        sheet.Scale = Vector2.One * scale;
        sheet.Position = new Vector2(size.X - Width * scale - 24, y).Round();
        if (note != "" && now >= noteUntil) { note = ""; sheet.QueueRedraw(); }
        foreach (var (feature, button) in items)
            if (feature.Failed && button.TooltipText.Length == 0)
            {
                button.TooltipText = "本次游戏中已自动避让";
                button.QueueRedraw();
            }
    }

    private void SetOpen(bool open)
    {
        layer.Visible = open;
        icon.QueueRedraw();
        if (!open)
        {
            note = "";
            return;
        }
        Update();
        if (!layer.Visible) return;
        sheet.QueueRedraw();
        foreach (var item in items) item.Button.QueueRedraw();
        close.GrabFocus();
    }

    private static void Box(Control target, Rect2 rect, Color fill, Color edge, int radius, int stroke = 1)
    {
        using var style = new StyleBoxFlat { BgColor = fill, BorderColor = edge };
        style.SetCornerRadiusAll(radius);
        style.SetBorderWidthAll(stroke);
        target.DrawStyleBox(style, rect);
    }

    private void DrawSheet()
    {
        Box(sheet, new Rect2(0, 5, Width, Height), new Color("08131bf0"), new Color("08131b"), 19);
        Box(sheet, new Rect2(Vector2.Zero, sheet.Size), new Color("142635"), new Color("c1a369"), 18, 2);
        sheet.DrawString(font, new(30, 54), "白猫的奇幻工坊", HorizontalAlignment.Left, -1, 31, Gold);
        sheet.DrawString(font, new(277, 53), "功能开关", HorizontalAlignment.Left, -1, 22, Muted);
        sheet.DrawLine(new(28, 74), new(Width - 28, 74), new Color("496174"), 1);
        sheet.DrawString(font, new(30, Height - 25), note == "" ?
            "仅影响本机，自动保存。开场演出从下次登场生效。" : note,
            HorizontalAlignment.Left, Width - 60, 19, Muted);
    }

    private void DrawItem(ModuleSwitch item, Button b)
    {
        bool hot = b.IsHovered() || b.HasFocus();
        Box(b, new Rect2(Vector2.Zero, b.Size), new Color(hot ? "324e62" : "20384a"),
            hot ? Gold : new Color("365264"), 10, hot ? 2 : 1);
        b.DrawString(font, new(17, 39), item.Title, HorizontalAlignment.Left, 226, 23, item.Running ? Ivory : Muted);
        if (item.Failed || item.Locked)
        {
            b.DrawString(font, new(236, 38), item.Locked ? "文件停用" : "本次避让",
                HorizontalAlignment.Right, 100, 18, Gold);
            return;
        }
        Color tint = item.Running ? new Color("7debd1") : Muted;
        b.DrawString(font, new(238, 38), item.Running ? "开" : "关", HorizontalAlignment.Center, 30, 21, tint);
        Box(b, new Rect2(279, 15, 58, 30), new Color(item.Running ? "18695f" : "142838"), tint, 15);
        b.DrawCircle(new Vector2(item.Running ? 322 : 294, 30), 10, tint, true, -1, true);
    }

    private void DrawIcon()
    {
        var center = new Vector2(33, 33);
        Color rim = icon.IsHovered() || layer.Visible ? Gold : new Color("c39d60");
        icon.DrawCircle(center, 30, new Color("10151b"), true, -1, true);
        icon.DrawCircle(center, 26, new Color("203348"), true, -1, true);
        icon.DrawArc(center, 26, 0, Mathf.Tau, 56, rim, 3, true);
        // Quill above the slider ticks, in the colours of the workshop emblem.
        Vector2[] quill = [new(20, 45),new(22, 34),new(26, 28),new(27, 33),new(30, 24),new(39, 19),
            new(38, 23),new(48, 15),new(46, 27),new(40, 30),new(45, 30),new(37, 38),new(27, 40)];
        icon.DrawColoredPolygon(quill, Ivory);
        icon.DrawLine(new(17, 49), new(40, 26), rim, 3, true);
        icon.DrawLine(new(28, 46), new(48, 46), new Color("b9caff"), 3, true);
        icon.DrawCircle(new(41, 46), 4, Gold, true, -1, true);
    }

    public void Dispose()
    {
        disposed = true;
        slot?.Dispose();
        if (GodotObject.IsInstanceValid(icon)) { icon.Hide(); icon.QueueFree(); }
        if (GodotObject.IsInstanceValid(layer)) { layer.Visible = false; layer.QueueFree(); }
    }
}
