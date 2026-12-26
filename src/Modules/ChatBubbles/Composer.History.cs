using Godot;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed partial class Composer
{
    private const TextServer.LineBreakFlag Wrap = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive;
    private int grip, laidOut;
    private float grabX, initial, scroll, maxScroll, lastWidth;
    private readonly List<(string Text, float Y, float Height)> log = [];
    private void HistoryPointer(InputEvent e)
    {
        if (e is InputEventMouseMotion move && grip != 0)
        {
            if (grip == 1) history = goal = Math.Clamp(initial + (grabX - move.GlobalPosition.X) / screen.X, 0, .5f);
            else scroll = Math.Clamp(scroll - move.Relative.Y, 0, maxScroll);
        }
        if (e is not InputEventMouseButton m) return;
        if (m.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (m.Pressed) scroll = Math.Clamp(scroll + (m.ButtonIndex == MouseButton.WheelUp ? -100 : 100), 0, maxScroll);
        }
        else if (m.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            if (m.Pressed)
            {
                grip = m.Position.X < 42 ? 1 : 2;
                grabX = m.GlobalPosition.X;
                initial = history;
            }
            else
            {
                if (grip == 1 && Math.Abs(m.GlobalPosition.X - grabX) < 5) goal = initial > 0 ? 0 : .5f;
                grip = 0;
            }
        }
        drawer.AcceptEvent();
    }

    private void PaintHistory()
    {
        float width = drawer.Size.X - 42;
        var tab = new Rect2(0, screen.Y / 2 - 58, 42, 116);
        Box(drawer, tab, new Color("101d26"), 10);
        Arrow(drawer, tab.GetCenter(), width > 0 ? 1 : -1, Ivory);
        if (width < 1) return;
        drawer.DrawRect(new Rect2(42, 0, width, screen.Y), new Color("030506fa"));
        if (width < 88) return;
        float usable = width - 44;
        if (lastWidth != usable)
        {
            lastWidth = usable;
            laidOut = 0;
            log.Clear();
        }
        float y = log.Count > 0 ? log[^1].Y + log[^1].Height : 0;
        while (laidOut < chat.Lines.Count)
        {
            string text = chat.Lines[laidOut++];
            float h = font.GetMultilineStringSize(text, HorizontalAlignment.Left, usable, 23, -1, Wrap).Y + 36;
            log.Add((text, y, h));
            y += h;
            scroll = Math.Max(0, y - screen.Y + 96);
        }
        maxScroll = Math.Max(0, y - screen.Y + 96);
        foreach (var row in log)
        {
            float top = row.Y + 76 - scroll;
            if (top > screen.Y) break;
            if (top + row.Height < 72) continue;
            drawer.DrawMultilineString(font, new(64, top + 16 + font.GetAscent(23)), row.Text, HorizontalAlignment.Left, usable, 23, -1, Colors.White, Wrap);
            drawer.DrawLine(new(58, top + row.Height), new(drawer.Size.X - 16, top + row.Height), new Color("596367"), 1);
        }
        drawer.DrawRect(new Rect2(42, 0, width, 76), new Color("030506"));
        Text(drawer, new(64, 8, usable, 60), Lang.History, 25, Mint, true);
        drawer.DrawLine(new(58, 76), new(drawer.Size.X - 16, 76), Muted, 2);
        if (maxScroll > 0)
        {
            float track = screen.Y - 100, h = Math.Max(36, track * track / (maxScroll + track));
            Box(drawer, new(drawer.Size.X - 9, 86 + (track - h) * scroll / maxScroll, 4, h), Muted, 2);
        }
    }
}
