using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Runs;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed class Overlay : IDisposable
{
    internal const int Size = 26;
    private readonly Vector2[] fill = new Vector2[128], outline = new Vector2[129];
    private static readonly Vector2[] Unit = Enumerable.Range(0, 128).Select(i => Vector2.FromAngle(Mathf.Tau * i / 128)).ToArray();
    private readonly Font font;
    internal Font Face => font;
    private readonly float line;
    private readonly CanvasLayer layer = new() { Name = "OCU_ChatBubbles", Layer = 128 };
    private readonly Node2D canvas = new() { Name = "Lettering" };
    private readonly Dictionary<ulong, TextureButton> handles = [];
    private readonly Dictionary<ulong, NMultiplayerPlayerState> rows = [];
    private readonly Bitmap mask = new();
    private readonly Positions positions;
    private readonly Action<Exception> fail;
    private readonly Typeset typeset;
    private readonly NRun run;
    private readonly ulong[] authors;
    private Board board;
    private bool assigned;
    private Vector2 screen, offset;
    private ulong last, noticeUntil;
    private string notice = "";

    internal Overlay(NRun run, RunState state, ulong me, Action<Exception> fail)
    {
        this.run = run;
        this.fail = fail;
        positions = new Positions(state, me);
        authors = state.Players.Select(p => p.NetId).ToArray();
        var lang = LocManager.Instance.Language;
        string face = lang switch
        {
            "zht" => "zht/NotoSansMonoCJKtc-Regular.otf",
            "jpn" => "jpn/NotoSansCJKjp-Bold.otf",
            "kor" => "kor/GyeonggiCheonnyeonBatangBold.ttf",
            "ara" => "ara/alyamama_bold.ttf",
            "tha" => "tha/CSChatThaiUI.ttf",
            _ => "zhs/NotoSansMonoCJKsc-Regular.otf"
        };
        var chatFont = new FontVariation { BaseFont = GD.Load<Font>("res://fonts/" + face) ?? ThemeDB.FallbackFont };
        foreach (string fallback in new[] { "zhs/NotoSansMonoCJKsc-Regular.otf", "ara/alyamama_bold.ttf", "tha/CSChatThaiUI.ttf" })
            if (fallback != face && GD.Load<Font>("res://fonts/" + fallback) is { } extra) chatFont.Fallbacks.Add(extra);
        font = chatFont;
        line = Math.Max(Size + 4, font.GetHeight(Size));
        typeset = new Typeset(s => font.GetStringSize(s, fontSize: Size).X, line);
        screen = run.GetViewport().GetVisibleRect().Size;
        board = NewBoard();
        if (run.HasNode("OCU_ChatBubbles")) throw new InvalidOperationException("Duplicate bubble layer");
        mask.Create(new Vector2I(160, 160));
        for (int y = 0; y < 160; y++)
        for (int x = 0; x < 160; x++)
            if (new Vector2(x - 79.5f, y - 79.5f).LengthSquared() <= 80 * 80) mask.SetBit(x, y, true);
        layer.AddChild(canvas);
        canvas.Draw += Draw;
        run.AddChild(layer);
    }

    private Board NewBoard() => new(typeset, screen, (id, center) => positions.Set(id, center, screen));

    private Vector2 Anchor(ulong author)
    {
        if (!rows.TryGetValue(author, out var row) || !GodotObject.IsInstanceValid(row) || !row.IsInsideTree())
        {
            var list = run.GlobalUi.MultiplayerPlayerContainer;
            row = list.GetChildren().OfType<NMultiplayerPlayerState>().FirstOrDefault(v => v.Player.NetId == author);
            if (row == null) return new(380, 165 + 95 * Array.IndexOf(authors, author));
            rows[author] = row;
        }
        var box = row.Hitbox;
        return box.GetGlobalTransformWithCanvas() * new Vector2(box.Size.X, box.Size.Y / 2) + new Vector2(12, 0);
    }

    internal bool Show(ulong id, string text, Func<bool>? publish = null)
    {
        if (!assigned)
        {
            // Assign defaults once from visible order, never again on swaps.
            var order = authors.OrderBy(player => Anchor(player).Y).ToArray();
            order.CopyTo(authors, 0);
            assigned = true;
        }
        int seat = Array.IndexOf(authors, id);
        if (seat < 0 || string.IsNullOrWhiteSpace(text)) return false;
        return board.Offer(id, text, positions.Get(id, seat, screen), publish);
    }

    internal void Notify(bool tooBig)
    {
        bool zh = LocManager.Instance.Language is "zhs" or "zht";
        notice = tooBig ? (zh ? "气泡放不下，请缩短消息" : "Not enough room. Shorten your message.")
            : (zh ? "消息未发出，请检查联机状态" : "Message not sent. Check your connection.");
        noticeUntil = Time.GetTicksMsec() + 2400;
    }

    internal void Tick(ulong now)
    {
        if (!GodotObject.IsInstanceValid(layer) || layer.GetParent() != run) throw new InvalidOperationException("Bubble layer unavailable");
        var size = canvas.GetViewportRect().Size;
        if (size.X <= 0 || size.Y <= 0) return;
        if (screen != size)
        {
            var previous = board;
            screen = size;
            board = NewBoard();
            foreach (var b in previous.Active)
            {
                if (b.Returning && b.Next == null) continue;
                if (!Show(b.Author, string.Join("\n", (b.Next ?? b.Art).Lines))) continue;
                var restored = board.Active[^1];
                restored.Resume(b.Next == null ? b.Age : 0);
            }
        }
        float dt = last == 0 ? 0 : (now - last) * .001f;
        last = now;
        positions.Flush();
        if (board.Active.Count == 0 && handles.Count == 0 && noticeUntil == 0) return;
        if (now >= noticeUntil) noticeUntil = 0;
        foreach (var b in board.Active) b.Origin = Anchor(b.Author);
        board.Step(dt);
        foreach (var id in handles.Keys.Where(id => !board.Active.Exists(b => b.Author == id)).ToArray())
        {
            handles[id].Hide();
            handles[id].QueueFree();
            handles.Remove(id);
        }
        foreach (var b in board.Active)
        {
            if (!handles.TryGetValue(b.Author, out var hit)) hit = AddHandle(b.Author);
            var r = b.Art.Radius * b.Scale;
            hit.Visible = b.Scale > .01f;
            hit.Position = b.Center - r;
            hit.Size = 2 * r;
        }
        canvas.QueueRedraw();
    }

    private TextureButton AddHandle(ulong author)
    {
        var hit = new TextureButton
        {
            Name = "Bubble_" + author, TextureClickMask = mask, IgnoreTextureSize = true,
            StretchMode = TextureButton.StretchModeEnum.Scale, FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Pass, MouseDefaultCursorShape = Control.CursorShape.Drag
        };
        hit.GuiInput += input =>
        {
            try
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
                {
                    if (mouse.Pressed && board.Active.Find(b => b.Author == author) is { } b)
                    {
                        board.Grab(b, Time.GetTicksUsec());
                        offset = b.Center - mouse.GlobalPosition;
                    }
                    else if (board.Held?.Author == author)
                    {
                        board.Release(Time.GetTicksUsec());
                        positions.Flush(true);
                    }
                    hit.AcceptEvent();
                }
                if (input is InputEventMouseMotion move && board.Held?.Author == author)
                {
                    if ((move.ButtonMask & MouseButtonMask.Left) == 0) board.Held = null;
                    else board.Drag(move.GlobalPosition + offset, Time.GetTicksUsec());
                    hit.AcceptEvent();
                }
            }
            catch (Exception e) { fail(e); }
        };
        layer.AddChild(hit);
        handles.Add(author, hit);
        return hit;
    }

    private void Draw()
    {
        try
        {
            // Both endpoints of the chord are strictly inside the ellipse.
            // Draw all tails first so crossing tails cannot paint over text.
            foreach (var b in board.Active)
            {
                if (b.Scale < .005f) continue;
                var r = b.Art.Radius * b.Scale;
                var dir = (b.Center - b.Origin) / r;
                if (dir.LengthSquared() <= 1) continue;
                var half = dir.Normalized().Orthogonal() * r * .42f;
                canvas.DrawColoredPolygon([b.Origin, b.Center - half, b.Center + half], Colors.White);
                canvas.DrawPolyline([b.Center - half, b.Origin, b.Center + half], Colors.White, 1, true);
            }
            foreach (var b in board.Active)
            {
                if (b.Scale < .005f) continue;
                canvas.DrawSetTransform(b.Center);
                for (int i = 0; i < Unit.Length; i++) fill[i] = outline[i] = Unit[i] * b.Art.Radius * b.Scale;
                outline[^1] = outline[0];
                canvas.DrawColoredPolygon(fill, Colors.White);
                canvas.DrawPolyline(outline, Colors.White, 1, true);
                canvas.DrawSetTransform(b.Center, 0, Vector2.One * b.Scale);
                float y = (font.GetAscent(Size) - font.GetDescent(Size) - (b.Art.Lines.Length - 1) * line) / 2;
                foreach (var s in b.Art.Lines)
                {
                    float x = -font.GetStringSize(s, fontSize: Size).X / 2;
                    canvas.DrawString(font, new(x, y), s, fontSize: Size, modulate: Colors.Black);
                    y += line;
                }
            }
            canvas.DrawSetTransform(Vector2.Zero);
            if (noticeUntil != 0)
            {
                float width = font.GetStringSize(notice, fontSize: 21).X;
                var rect = new Rect2((screen.X - width) / 2 - 16, screen.Y - 96, width + 32, 44);
                canvas.DrawRect(rect, Colors.White);
                canvas.DrawString(font, rect.Position + new Vector2(16, 29), notice, fontSize: 21, modulate: Colors.Black);
            }
        }
        catch (Exception e) { fail(e); }
    }

    public void Dispose()
    {
        positions.Flush(true);
        if (GodotObject.IsInstanceValid(layer))
        {
            layer.Hide();
            layer.QueueFree();
        }
    }
}
