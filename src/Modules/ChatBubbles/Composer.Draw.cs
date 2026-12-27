using Godot;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed partial class Composer
{
    private static readonly Color Ivory = new("fff4d8"), Muted = new("b0c9cc"), Mint = new("9ce2d6"), Dark = new("13252d");
    private readonly Dictionary<(Color, int), StyleBoxFlat> styles = [];
    private void Box(Control c, Rect2 rect, Color color, int radius = 8)
    {
        if (!styles.TryGetValue((color, radius), out var style))
        {
            styles[(color, radius)] = style = new StyleBoxFlat { BgColor = color, AntiAliasing = true };
            style.SetCornerRadiusAll(radius);
        }
        c.DrawStyleBox(style, rect);
    }
    private void Text(Control c, Rect2 r, string value, int size, Color color, bool left = false)
    {
        if (value.Length == 0 || r.Size.X <= 0) return;
        var dim = font.GetStringSize(value, fontSize: size);
        if (dim.X > r.Size.X) size = Math.Max(13, (int)(size * r.Size.X / dim.X));
        var p = r.Position + new Vector2(0, (r.Size.Y - font.GetHeight(size)) / 2 + font.GetAscent(size));
        c.DrawString(font, p.Round(), value, left ? HorizontalAlignment.Left : HorizontalAlignment.Center, r.Size.X, size, color);
    }
    private void DrawIcon()
    {
        var outline = new Color("10191f");
        Vector2[] bubble = [new(6, 19), new(13, 9), new(50, 7), new(61, 15), new(62, 41), new(56, 49), new(36, 51), new(18, 63), new(20, 51), new(10, 48), new(5, 40)];
        void Shape(Vector2 at, Color color)
        {
            var points = bubble.Select(p => p + at).ToArray();
            icon.DrawColoredPolygon(points, color);
            icon.DrawPolyline([.. points, points[0]], outline, 4, true);
        }
        Shape(new(1, 4), new Color("867965"));
        Shape(Vector2.Zero, hot ? Colors.White : new Color("f2e2ba"));
        icon.DrawPolyline([new(11, 22), new(16, 14), new(49, 12)], new Color("fff7d9"), 3, true);
        for (int i = 0; i < 3; i++) icon.DrawCircle(new(21 + 13 * i, 30 - i), 4, outline, true, -1, true);
    }

    private void Arrow(Control c, Vector2 center, int direction, Color color) =>
        c.DrawPolyline([center + new Vector2(-4 * direction, -8), center + new Vector2(4 * direction, 0), center + new Vector2(-4 * direction, 8)], color, 3, true);

    private void Button(Rect2 r, string action, string label, int size = 22, bool special = false, bool selected = false)
    {
        var hit = r.Grow(3);
        targets.Add(new(hit, action));
        bool hover = hit.HasPoint(cursor), held = down == action && hover;
        var baseColor = selected ? Mint : special ? new Color("28444e") : new Color("385661");
        Box(surface, r, new Color("09171d"), 9);
        r = new Rect2(r.Position + new Vector2(0, held ? 3 : 0), r.Size - new Vector2(0, 3));
        Box(surface, r, held ? baseColor.Darkened(.14f) : hover ? baseColor.Lightened(.14f) : baseColor, 9);
        Color fg = selected ? Dark : special ? Muted : Ivory;
        var mid = r.GetCenter();
        if (action is "left" or "right") Arrow(surface, mid, action == "left" ? -1 : 1, fg);
        else if (action == "back")
        {
            Vector2[] line = [new(-17, 0), new(-8, -11), new(15, -11), new(15, 11), new(-8, 11), new(-17, 0)];
            surface.DrawPolyline(line.Select(p => p + mid).ToArray(), fg, 2, true);
            foreach (int d in new[] { -1, 1 }) surface.DrawLine(mid + new Vector2(-2, -5 * d), mid + new Vector2(8, 5 * d), fg, 2, true);
        }
        else if (action == "mic")
        {
            Box(surface, new(mid - new Vector2(7, 18), new(14, 24)), fg, 7);
            surface.DrawArc(mid - new Vector2(0, 2), 13, 0, Mathf.Pi, 28, fg, 3, true);
            surface.DrawLine(mid + new Vector2(0, 11), mid + new Vector2(0, 18), fg, 3, true);
            surface.DrawLine(mid + new Vector2(-8, 18), mid + new Vector2(8, 18), fg, 3, true);
        }
        else if (action.StartsWith("word/")) Text(surface, new Rect2(r.Position + new Vector2(17, 0), r.Size - new Vector2(22, 0)), label, size, fg);
        else Text(surface, r.Grow(-5), label, size, fg);
    }

    private void Paint()
    {
        targets.Clear();
        float w = Math.Min(994, screen.X * .68f), h = Math.Min(366, screen.Y * .37f);
        float x = (screen.X - w) / 2, y = screen.Y - h + h * MathF.Pow(1 - slide, 3);
        var bar = new Rect2(edit.Position - new Vector2(20, 12), edit.Size + new Vector2(40, 28));
        surface.DrawRect(new Rect2(Vector2.Zero, screen), new Color("030d164d"));
        Box(surface, bar, new Color("101d28ab"), 12);
        Box(surface, new Rect2(bar.Position.X, bar.End.Y - 5, bar.Size.X, 5), Ivory, 2);
        if (edit.Text.Length == 0)
            Text(surface, new Rect2(edit.Position, new(edit.Size.X, 42)), Chinese ? (Lang.Id == "zhs" ? "说点什么…" : "說點什麼…") : Lang.History + "…", 23, Muted, true);
        Box(surface, new Rect2(bar.GetCenter().X - 270, bar.End.Y, 540, 38), new Color("0c1723db"), 6);
        Text(surface, new Rect2(bar.GetCenter().X - 261, bar.End.Y + 3, 522, 32), "Alt + Enter  ·  " + Lang.NewLine + "       Enter  ·  " + Lang.Send + "       Esc  ×", 17, Muted);
        var tray = new Rect2(x, y, w, h + 14);
        Box(surface, tray.Grow(3), new Color("57737a"), 18);
        Box(surface, tray, new Color("142833"), 16);
        float left = x + 14, width = w - 28;
        string status = mic.Listening ? (Chinese ? "正在聆听…" : "Listening…") : mic.Busy ? (Chinese ? "正在本地识别…" : "Transcribing…") :
            mic.Error ? (Chinese ? "请在 Steam 中开启麦克风并检查输入设备" : "Check your Steam microphone and permissions") :
            pending || inkResult != null ? "…" : Preview;
        Text(surface, new(left + 8, y + 3, width - 64, 32), status, 18, Mint, true);
        Button(new(x + w - 50, y + 6, 36, 30), "close", "×", 22, true);
        float cell = (width - 108) / Page;
        if (words.Length == 0)
        {
            string hint = Lang.Name + "   /   " + Lang.Modes.First(t => t.Id == Mode).Name;
            if (Chinese && Mode == "stroke") hint += "     H 一     S 丨     P 丿     N 丶     Z 乛";
            else if (Chinese && Mode == "ink") hint += "     " + (Lang.Id == "zhs" ? "在下方书写一个字" : "在下方書寫一個字");
            Text(surface, new(left + 8, y + 34, width - 120, 45), hint, 20, Muted, true);
        }
        for (int i = 0; i < Page && chosen / Page * Page + i < words.Length; i++)
        {
            int index = chosen / Page * Page + i;
            var r = new Rect2(left + cell * i, y + 37, cell - 6, 44);
            Button(r, "word/" + index, words[index], 22, true, index == chosen);
            Text(surface, new(r.Position + new Vector2(4, 0), new(14, 22)), (i + 1).ToString(), 13, index == chosen ? Dark : Muted);
        }
        Button(new(left + width - 101, y + 37, 46, 44), "left", "", 18, true);
        Button(new(left + width - 48, y + 37, 46, 44), "right", "", 18, true);
        float step = (h - 96) / 4;
        float top = y + 88;
        void Row(int row, string letters, float margin = 0)
        {
            float size = width / (letters.Length + margin * 2);
            for (int i = 0; i < letters.Length; i++)
            {
                string s = Layout.Case(letters[i].ToString(), Mode, shift && !symbols);
                var rect = new Rect2(left + size * (i + margin), top + row * step, size - 6, step - 6);
                Button(rect, "key/" + s, !symbols && !shift && s.Length == 1 && char.IsAsciiLetter(s[0]) ? s.ToUpperInvariant() : s, 25);
                if (!symbols && row == 0 && i < 10) Text(surface, new(rect.Position + new Vector2(3, 0), new(16, 22)), ((i + 1) % 10).ToString(), 13, Muted);
            }
        }
        float key = width / 10;
        if (symbols)
        {
            Row(0, "1234567890");
            Row(1, Lang.Extra.Length > 0 ? Lang.Extra : "!@#$%^&*()");
            Row(2, shift ? "_@#$%&*~[]" : "+-=/:;!?()", 1);
        }
        else if (Mode == "ink")
        {
            pad = new Rect2(left, top, width - key * 2 - 6, step * 3 - 6);
            Box(surface, pad, new Color("f4efdc"));
            targets.Add(new(pad, "ink"));
            var c = pad.GetCenter();
            foreach (var d in new[] { Vector2.Right, Vector2.Down }) surface.DrawLine(c - d * pad.Size.Y / 2, c + d * pad.Size.Y / 2, new Color("d9cfb7"), 1);
            foreach (var stroke in ink)
                if (stroke.Count > 1) surface.DrawPolyline(stroke.Select(p => pad.Position + p).ToArray(), Dark, 5, true);
                else surface.DrawCircle(pad.Position + stroke[0], 3, Dark);
            Button(new(pad.End.X + 6, top, 2 * key - 6, step - 6), "back", "", 22, true);
            Button(new(pad.End.X + 6, top + step, 2 * key - 6, step - 6), "clear", Lang.Id == "zhs" ? "重写" : "重寫", 21, true);
            Button(new(pad.End.X + 6, top + step * 2, 2 * key - 6, step - 6), "split", Lang.Id == "zhs" ? "确认" : "確認", 21, true);
        }
        else if (Mode == "nine" || Mode == "stroke")
        {
            string[] labels = Mode == "nine" ? [Lang.Id == "zhs" ? "分词" : "分詞", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ"] : ["一", "丨", "丿", "丶", "乛", "？"];
            float cellWidth = (width - 2 * key) / 3;
            for (int i = 0; i < labels.Length; i++)
            {
                string number = Mode == "nine" ? Lexicon.Keypad[i].ToString() : (i + 1).ToString();
                string action = Mode == "nine" ? (i == 0 ? "split" : "key/" + number) : "key/" + (i < 5 ? "hspnz"[i] : '？');
                int row = i / 3;
                var rect = new Rect2(left + cellWidth * (i % 3), top + row * step, cellWidth - 6, step * (Mode == "nine" ? 1 : 1.5f) - 6);
                if (Mode == "stroke" && i >= 3) rect.Position += new Vector2(0, step * .5f);
                Button(rect, action, labels[i], 24);
                Text(surface, new(rect.Position + new Vector2(8, 4), new(22, 24)), number, 15, Muted);
            }
            Button(new(left + width - key * 2, top, key * 2 - 6, step - 6), "back", "", 22, true);
            Button(new(left + width - key * 2, top + step, key * 2 - 6, step - 6), "clear", "清除", 20, true);
            Button(new(left + width - key * 2, top + step * 2, key * 2 - 6, step - 6), "key/！", "！", 22, true);
        }
        else
        {
            var rows = Layout.Keys(Mode, shift).Split('/');
            Row(0, rows[0]);
            Row(1, rows[1], .4f);
            Row(2, rows[2], 1.45f);
        }
        if (symbols || Mode is not ("ink" or "nine" or "stroke"))
        {
            float edge = width * (symbols ? 1f / 12 : 1.45f / (Layout.Keys(Mode, shift).Split('/')[2].Length + 2.9f));
            Button(new(left, top + 2 * step, edge - 6, step - 6), "shift", "⇧", 25, true, shift);
            Button(new(left + width - edge, top + 2 * step, edge - 6, step - 6), "back", "", 22, true);
        }
        float at = left;
        void Bottom(float units, string action, string label, bool accent = false)
        {
            Button(new(at, top + 3 * step, units * key - 6, step - 6), action, label, 21, true, accent);
            at += units * key;
        }
        Bottom(1.3f, "symbols", symbols ? "ABC" : "?123");
        Bottom(.9f, Chinese ? "key/，" : "key/,", Chinese ? "，" : ",");
        Bottom(3.7f, "space", Lang.Space);
        Bottom(.9f, Chinese ? "key/。" : "key/.", Chinese ? "。" : ".");
        Bottom(1.5f, "return", Lang.NewLine);
        Bottom(1.7f, "send", Lang.Send, true);
        float side = Math.Min(166, x - 26), sx = x - side - 12;
        Button(new(sx, top + step, side, step - 6), "language", Lang.Name + "  ▴", 19, true, menu == 1);
        Button(new(sx, top + 2 * step, side, step - 6), "method", Lang.Modes.First(t => t.Id == Mode).Name + "  ▴", 19, true, menu == 2);
        Button(new(sx, top + 3 * step, side, step - 6), "mic", "", 20, true, mic.Listening);
        StylePicker(tray);
        if (menu is not (1 or 2)) return;
        var options = menu == 1 ? Layout.All.Select(l => (l.Id, l.Name)).ToArray() : Lang.Modes;
        int visible = Math.Min(6, options.Length - firstOption);
        float py = top + step - (visible + (options.Length > 6 ? 1 : 0)) * 49 - 10 + 42 * (1 - menuSlide);
        Box(surface, new(sx - 6, py - 6, side + 12, top + step - py + 6), Dark);
        for (int i = 0; i < visible; i++)
        {
            var option = options[firstOption + i];
            Button(new(sx, py + 49 * i, side, 46), (menu == 1 ? "lang/" : "mode/") + option.Id, option.Name, 18, true, option.Id == (menu == 1 ? Lang.Id : Mode));
        }
        if (options.Length > 6)
        {
            if (firstOption > 0) Button(new(sx, py + 49 * visible, side / 2 - 3, 46), "less", "‹");
            if (firstOption + visible < options.Length) Button(new(sx + side / 2 + 3, py + 49 * visible, side / 2 - 3, 46), "more", "›");
        }
    }
}
