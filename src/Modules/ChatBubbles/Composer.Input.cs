using Godot;
using V = System.Numerics.Vector2;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed partial class Composer
{
    private string code = "";
    private string[] words = [];
    private int chosen;
    private bool pending, shift, symbols;
    private readonly List<List<Vector2>> ink = [];
    private Task<string[]>? inkResult;
    private Rect2 pad;
    private const int Page = 6;
    private bool DictionaryMode => Mode is "pin" or "wubi" or "stroke" or "nine";
    private bool Ready() => !DictionaryMode || Lexicon.For(Mode).IsCompleted;
    private string Preview => Mode == "nine" && code.Length > 0 && Lexicon.For("nine") is { IsCompletedSuccessfully: true } nine
        ? code + "    " + nine.Result.Reading(code) : Mode == "stroke" ? new string(code.Select(c => "一丨丿丶乛"["hspnz".IndexOf(c)]).ToArray()) : code;

    private void Reset()
    {
        pending = false;
        code = "";
        words = [];
        chosen = 0;
        ink.Clear();
        inkResult = null;
    }
    private void SetWords(string[] list)
    {
        keyboardDirty = true;
        chosen = 0;
        words = Lang.Id == "zht" ? list.Select(s => Lexicon.ConvertText(s, true)).Distinct().ToArray() : list;
    }
    private void Refresh()
    {
        pending = false;
        if (code.Length == 0) { SetWords([]); return; }
        if (Mode == "hangul") SetWords([Layout.Korean(code)]);
        else if (Mode is "hira" or "kata") SetWords([Layout.Roman(code, Mode == "kata", true), Layout.Roman(code, Mode != "kata", true)]);
        else if (DictionaryMode)
        {
            var task = Lexicon.For(Mode);
            pending = !task.IsCompleted;
            SetWords(task.IsCompletedSuccessfully ? task.Result.Find(code, Mode is "pin" or "nine") : []);
        }
    }
    private void InkLookup()
    {
        SetWords([]);
        inkResult = ink.Count == 0 ? null : Handwriting.Match(ink.Select(s => s.Select(p => new V(p.X, p.Y)).ToArray()).ToArray());
    }
    private void Insert(string value)
    {
        if (value.Length == 0) return;
        if (edit.HasSelection()) edit.DeleteSelection();
        edit.InsertTextAtCaret(value);
    }
    private bool Commit(int index = -1)
    {
        if (pending || inkResult != null) return false;
        if (index < 0) index = chosen;
        if (index < words.Length) Insert(words[index]);
        else if (code.Length != 0) Insert(code);
        Reset();
        return true;
    }
    private void Back()
    {
        if (code.Length > 0) { code = code[..^1]; Refresh(); }
        else if (ink.Count > 0) { ink.RemoveAt(ink.Count - 1); InkLookup(); }
        else if (edit.HasSelection()) edit.DeleteSelection();
        else edit.Backspace();
    }
    private void Write(string s)
    {
        if (s.Length == 0) return;
        char c = s[0];
        if (!symbols && Mode == "nine" && char.IsAsciiLetterLower(c)) c = Lexicon.Digit(c);
        if (!symbols && Mode == "stroke" && c is >= '1' and <= '5') c = "hspnz"[c - '1'];
        if (!symbols && s.Length == 1 && (Mode switch
        {
            "pin" or "hira" or "kata" => char.IsAsciiLetterLower(c),
            "wubi" => char.IsAsciiLetterLower(c),
            "stroke" => "hspnz".Contains(c),
            "nine" => c is >= '1' and <= '9' && c != Lexicon.Keypad[0],
            "hangul" => c is >= 'ㄱ' and <= 'ㅣ',
            _ => false
        }))
        {
            if (code.Length >= 48 || (Mode == "wubi" && code.Length >= 4)) { if (!Commit()) return; }
            code += c;
            Refresh();
            return;
        }
        if (Commit())
        {
            if (Mode == "telex" && !symbols && edit.GetCaretColumn() > 0 && !edit.HasSelection())
            {
                char before = edit.GetLine(edit.GetCaretLine()).ElementAtOrDefault(edit.GetCaretColumn() - 1);
                foreach (string group in new[] { "aaâ", "eeê", "ooô", "ddđ", "awă", "owơ", "uwư" })
                    if (before == group[0] && c == group[1]) { edit.Backspace(); s = group[2].ToString(); break; }
                int tone = "sfrxj".IndexOf(c);
                if (tone >= 0)
                {
                    foreach (var group in new[] { "aáàảãạ", "ăắằẳẵặ", "âấầẩẫậ", "eéèẻẽẹ", "êếềểễệ", "iíìỉĩị", "oóòỏõọ", "ôốồổỗộ", "ơớờởỡợ", "uúùủũụ", "ưứừửữự", "yýỳỷỹỵ" })
                        if (before == group[0]) { edit.Backspace(); s = group[1 + tone].ToString(); break; }
                }
            }
            Insert(s);
        }
    }
    private void Act(string action)
    {
        if (action.StartsWith("lang/") || action.StartsWith("mode/"))
        {
            var value = action[5..];
            Reset();
            mic.Dispose();
            if (action.StartsWith("lang/"))
            {
                chat.Select(Layout.Get(value));
                historyDirty = true;
            }
            else chat.Select(Lang, value);
            shift = symbols = false;
            Prepare();
            menu = 0;
            return;
        }
        if (action.StartsWith("shape/") || action.StartsWith("theme/"))
        {
            var current = chat.Style;
            int index = int.Parse(action.AsSpan(6));
            chat.SetStyle(action.StartsWith("shape/") ? BubbleStyle.Read(index,current.Theme)
                : BubbleStyle.Read((int)current.Shape,index));
            menu = 0;
            return;
        }
        if (action is "language" or "method" or "shape" or "theme")
        {
            int id = action switch { "language" => 1, "method" => 2, "shape" => 3, _ => 4 };
            menu = menu == id ? 0 : id;
            menuSlide = 0;
            firstOption = 0;
            return;
        }
        if (action == "more") { firstOption += 6; return; }
        if (action == "less") { firstOption -= 6; return; }
        menu = 0;
        if (action.StartsWith("word/")) { Commit(int.Parse(action[5..])); return; }
        if (action.StartsWith("key/")) { Write(action[4..]); shift = false; return; }
        switch (action)
        {
            case "close": Toggle(); break;
            case "shift": shift = !shift; break;
            case "symbols": symbols = !symbols; break;
            case "back": Back(); break;
            case "clear": Reset(); break;
            case "split": Commit(); break;
            case "left": chosen = Math.Max(0, (chosen / Page - 1) * Page); break;
            case "right": if ((chosen / Page + 1) * Page < words.Length) chosen = (chosen / Page + 1) * Page; break;
            case "return": if (Commit()) Insert("\n"); break;
            case "space":
                bool composing = code.Length > 0 || ink.Count > 0;
                if (Commit() && (!composing || Mode == "hangul")) Insert(" ");
                break;
            case "send":
                if (!mic.Listening && !mic.Busy && Commit() && publish(edit.Text))
                {
                    edit.Clear();
                    edit.ClearUndoHistory();
                    Toggle();
                }
                break;
        }
    }

    private void Editor(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true }) keyboardDirty = true;
        if (e is InputEventMouseButton mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Right) { editScrolling = mouse.Pressed; edit.AcceptEvent(); }
            else if (mouse.ButtonIndex == MouseButton.Left)
            {
                if (mouse.Pressed) { keyboardDirty = true; menu = 0; if (code.Length > 0) Commit(); }
                // TextEdit can also request IME on a click after GuiInput.
                Callable.From(SuppressIme).CallDeferred();
            }
            else if (mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                if (mouse.Pressed) edit.ScrollVertical += mouse.ButtonIndex == MouseButton.WheelUp ? -3 : 3;
                edit.AcceptEvent();
            }
            return;
        }
        if (e is InputEventMouseMotion move && editScrolling) { edit.ScrollVertical -= move.Relative.Y / edit.GetLineHeight(); edit.AcceptEvent(); return; }
        if (e is not InputEventKey k || !open) return;
        if (!k.Pressed) { edit.AcceptEvent(); return; }
        var key = k.PhysicalKeycode != Key.None ? k.PhysicalKeycode : k.Keycode;
        if (k.CtrlPressed || k.MetaPressed) return; // native selection, undo/redo and clipboard
        bool composing = words.Length > 0 || code.Length > 0 || ink.Count > 0;
        if (key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Delete or Key.Pageup or Key.Pagedown)
        {
            if (!composing || key is not (Key.Left or Key.Right)) return;
            chosen = Math.Clamp(chosen + (key == Key.Left ? -1 : 1), 0, Math.Max(0, words.Length - 1));
            edit.AcceptEvent();
            return;
        }
        edit.AcceptEvent();
        if (key == Key.Escape)
        {
            if (menu != 0) { menu = 0; keyboardDirty = true; }
            else if (history > 0) goal = 0;
            else if (composing) Reset();
            else Toggle();
        }
        else if (key is Key.Enter or Key.KpEnter)
        {
            if (!k.Echo) Act(k.AltPressed ? "return" : "send");
        }
        else if (key == Key.Space) Act("space");
        else if (key == Key.Backspace) Back();
        else if (key is >= Key.Key1 and <= Key.Key9 && words.Length > 0 && !k.ShiftPressed)
        {
            int slot = (int)key - (int)Key.Key1;
            int index = chosen / Page * Page + slot;
            if (slot < Page && index < words.Length) Commit(index);
        }
        else if (key == Key.Kp7 && Mode == "nine" && !symbols) Act("split");
        else if (key is >= Key.Kp0 and <= Key.Kp9) Write(((int)key - (int)Key.Kp0).ToString());
        else
        {
            char physical = char.ToLowerInvariant((char)key);
            string s = Layout.Physical(physical, Mode, k.ShiftPressed);
            if (s.Length == 0 && k.Unicode >= 32 && k.Unicode <= 0x10ffff) s = char.ConvertFromUtf32((int)k.Unicode);
            if (Chinese && Mode != "latin" && s.Length == 1 && ",.?!".IndexOf(s[0]) is int j && j >= 0)
                s = "，。？！"[j].ToString();
            Write(s);
        }
    }

    private string HitKey(Vector2 at)
    {
        for (int i = targets.Count - 1; i >= 0; i--)
            if (targets[i].Box.HasPoint(at)) return targets[i].Action;
        return "";
    }
    private void Pointer(InputEvent e)
    {
        if (!open) return;
        if (e is InputEventMouseMotion motion)
        {
            cursor = motion.Position;
            string next = HitKey(cursor);
            if (hoverKey != next) { hoverKey = next; keyboardDirty = true; }
            if (down == "ink" && ink.Count > 0)
            {
                var point = (cursor - pad.Position).Clamp(Vector2.Zero, pad.Size);
                if (point.DistanceSquaredTo(ink[^1][^1]) > 2) { ink[^1].Add(point); keyboardDirty = true; }
            }
            return;
        }
        if (e is not InputEventMouseButton m) return;
        cursor = m.Position;
        if (m.ButtonIndex != MouseButton.Left) return;
        keyboardDirty = true;
        var action = hoverKey = HitKey(cursor);
        if (m.Pressed)
        {
            if (!edit.HasFocus()) FocusEditor();
            if (icon.IsVisibleInTree() && new Rect2(Vector2.Zero, icon.Size)
                .HasPoint(icon.GetGlobalTransformWithCanvas().AffineInverse() * m.GlobalPosition))
            {
                Toggle();
                return;
            }
            if (menu != 0 && action is not ("language" or "method" or "shape" or "theme" or "more" or "less")
                && !action.StartsWith("lang/") && !action.StartsWith("mode/")
                && !action.StartsWith("shape/") && !action.StartsWith("theme/"))
            { menu = 0; return; }
            down = action;
            if (down == "mic") mic.Press(Time.GetTicksMsec(), Lang.Id);
            else if (down == "ink")
            {
                if (ink.Count < 48) ink.Add([cursor - pad.Position]);
            }
            else
            {
                if (action == "back") repeatAt = Time.GetTicksMsec() + 420;
                if (action.Length > 0) Act(action);
            }
        }
        else
        {
            if (down == "ink") InkLookup();
            else if (down == "mic") mic.Release(Time.GetTicksMsec());
            down = "";
        }
        surface.AcceptEvent();
    }
}
