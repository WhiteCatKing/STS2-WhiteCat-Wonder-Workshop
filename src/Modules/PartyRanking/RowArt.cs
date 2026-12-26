using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class RowArt
{
    internal static readonly Vector2 Size = new(358, 78), Center = new(34, 39);
    private static readonly Color[] Palette = [new("91e6ed"), new("ff967d"), new("e8c695"), new("c5b6f5")];
    private readonly Control plate, halo;
    private readonly Font font;
    private readonly Color accent;
    private readonly Player player;
    private readonly Label? name;
    private readonly TextureRect? location;
    private readonly string soloName;
    private Metrics.Score score;
    private float shown, pulse, lift;
    private ulong haloFrame;
    private record struct Values(string Name, int Hp, int Max, int Block, int Poison, int Doom,
        int Energy, int Hand, int Stars, Texture2D? Location);
    private Values data;

    internal RowArt(Control plate, Font font, Player player, int seat, Control? native, Action<Exception> fail)
    {
        this.plate = plate;
        this.font = font;
        this.player = player;
        name = native?.GetNode<Label>("%NameplateLabel");
        location = native?.GetNode<TextureRect>("%LocationIcon");
        soloName = player.Character.Title.GetFormattedText();
        accent = Palette[seat % Palette.Length];
        halo = new Control { Name = "Halo", MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddChild(halo);
        plate.Draw += () => { try { Paint(); } catch (Exception e) { fail(e); } };
        halo.Draw += () => { try { Glow(); } catch (Exception e) { fail(e); } };
    }

    internal void Score(Metrics.Score value)
    {
        if (score == value) return;
        score = value;
        plate.QueueRedraw();
    }

    internal void Refresh()
    {
        var c = player.Creature;
        var state = player.PlayerCombatState;
        var poison = c.GetPower<PoisonPower>();
        int damage = poison is { IsVisible: true } ? poison.CalculateTotalDamageNextTurn() : 0;
        var doom = c.GetPower<DoomPower>();
        int stars = state != null && (player.Character is Regent || state.Stars > 0) ? state.Stars : -1;
        var next = new Values(name?.Text ?? soloName, c.CurrentHp, c.MaxHp, c.Block,
            damage, doom is { IsVisible: true } ? doom.Amount : 0,
            state?.Energy ?? -1, state?.Hand.Cards.Count ?? -1, stars,
            location?.IsVisibleInTree() == true ? location.Texture : null);
        if (next == data) return;
        data = next;
        plate.QueueRedraw();
    }

    internal void Animate(ulong now, float dt, bool first, float height)
    {
        float share = Mathf.MoveToward(shown, Mathf.Clamp(score.Share, 0, 1), dt * 3.4f);
        if (share != shown || height != lift)
        {
            shown = share;
            lift = height;
            plate.QueueRedraw();
        }
        halo.Visible = first && !player.Creature.IsDead;
        if (!halo.Visible || now < haloFrame) return;
        haloFrame = now + 32;
        pulse = .72f + .28f * Mathf.Cos(now * Mathf.Tau / 2650);
        halo.QueueRedraw();
    }

    private void Glow()
    {
        for (int i = 10; i > 0; i--)
            halo.DrawArc(Center, 30 + i * .45f, 0, Mathf.Tau, 64, new Color(accent, pulse * .055f), i * 1.25f, true);
        halo.DrawArc(Center, 31, 0, Mathf.Tau, 64, new Color(accent, pulse), 1.6f, true);
    }

    private void Text(string s, float x, float mid, int size, float width, Color ink,
        HorizontalAlignment alignment = HorizontalAlignment.Left, int outline = 2)
    {
        if (s.Length == 0) return;
        while (size > 13 && font.GetStringSize(s, fontSize: size).X > width) size--;
        if (font.GetStringSize(s, fontSize: size).X > width)
        {
            var chars = System.Globalization.StringInfo.ParseCombiningCharacters(s);
            for (int j = Math.Min(chars.Length - 1, 22); j >= 0; j--)
            {
                var shortName = s[..chars[j]] + "…";
                if (font.GetStringSize(shortName, fontSize: size).X <= width) { s = shortName; break; }
            }
        }
        var at = new Vector2(x, Mathf.Round(mid + (font.GetAscent(size) - font.GetDescent(size)) * .5f));
        plate.DrawStringOutline(font, at, s, alignment, width, size, outline, new Color("070e18d9"));
        plate.DrawString(font, at, s, alignment, width, size, ink);
    }

    private void Paint()
    {
        var ink = new Color("0b1621");
        if (lift > 0) plate.DrawRect(new(1, 5, Size.X, Size.Y), new Color(Colors.Black, lift * .35f));
        plate.DrawPolygon([new(0, 0), new(83, 0), new(358, 0), new(358, 78), new(83, 78), new(0, 78)],
            [new Color(ink,.22f+.77f*lift),new Color(ink,.94f),new Color(ink,.95f),
             new Color(ink,.95f),new Color(ink,.94f),new Color(ink,.22f+.77f*lift)]);
        plate.DrawLine(new(249, 12), new(249, 61), new Color("ffffff29"), 1);
        plate.DrawRect(new(78, 71, 268, 5), new Color("b3cbd02b"));
        if (shown > 0) plate.DrawRect(new(78, 71, 268 * shown, 5), accent);
        bool split = !string.IsNullOrEmpty(score.Percent);
        if (split)
        {
            Text(score.Percent.TrimEnd('%'), 253, 23, 31, 74, accent, HorizontalAlignment.Right);
            Text("%", 327, 27, 18, 21, accent, HorizontalAlignment.Right);
        }
        Text(score.Amount ?? "0", 254, split ? 53 : 37, split ? 19 : 25, 92, Colors.White, HorizontalAlignment.Right);
        float edge = 238;
        if (data.Location != null)
        {
            edge -= 23;
            plate.DrawTextureRect(data.Location, new(edge, 9, 21, 21), false);
        }
        if (data.Hand >= 0)
        {
            edge = Counter(edge, data.Hand, 0);
            if (data.Stars >= 0) edge = Counter(edge, data.Stars, 1);
            edge = Counter(edge, data.Energy, 2);
        }
        Nameplate(Math.Max(25, edge - 80));
        Health();
    }

    private void Nameplate(float room)
    {
        string text = data.Name;
        int size = 19;
        float width = font.GetStringSize(text, fontSize: size).X;
        while (width > room && size > 14)
            width = font.GetStringSize(text, fontSize: --size).X;
        // Leave the suffix visible so similarly named clients can be distinguished.
        if (width * .68f > room)
        {
            var chars = System.Globalization.StringInfo.ParseCombiningCharacters(text);
            string tail = chars.Length > 2 ? text[chars[^2]..] : "";
            for (int j = Math.Min(24, chars.Length - 1); j >= 0; j--)
            {
                text = data.Name[..chars[j]] + "…" + tail;
                width = font.GetStringSize(text, fontSize: size).X;
                if (width * .68f <= room) break;
            }
        }
        float stretch = Math.Min(1, room / Math.Max(1, width));
        plate.DrawSetTransform(new Vector2(78, 0), 0, new Vector2(stretch, 1));
        Text(text, 0, 20, size, width + 1, new Color("effaff"));
        plate.DrawSetTransform(Vector2.Zero);
    }

    private float Counter(float right, int value, int type)
    {
        var s = value.ToString();
        // A change from 1 to 0 should not cause the player name to reflow.
        float width = s.Length == 1 ? 11 : Math.Min(30, s.Length * 11);
        Text(s, right - width, 20, 15, width, new Color("d6e5e7"), HorizontalAlignment.Center);
        float x = right - width - 15;
        if (type == 0)
        {
            plate.DrawRect(new(x, 14, 8, 11), new Color("8ea5b3"));
            plate.DrawRect(new(x + 4, 16, 9, 12), new Color("d8edee"));
            plate.DrawRect(new(x + 6, 18, 5, 8), new Color("233841"));
        }
        else if (type == 1)
        {
            Vector2[] points = new Vector2[10];
            for (int j = 0; j < 10; j++) points[j] = new Vector2(x + 7, 20) + Vector2.FromAngle(j * Mathf.Pi / 5 - Mathf.Pi / 2) * (j % 2 == 0 ? 8 : 4);
            plate.DrawColoredPolygon(points, new Color("ffdf72"));
        }
        else plate.DrawColoredPolygon([new(x+8,12),new(x+1,21),new(x+6,21),new(x+4,29),
            new(x+14,18),new(x+9,18),new(x+13,12)], new Color("f4bb70"));
        return x - 4;
    }

    private void Health()
    {
        bool guard = data.Block > 0;
        float left = guard ? 101 : 78;
        float width = 237 - left;
        float unit = width / Math.Max(1, data.Max);
        float hp = Mathf.Clamp(unit * data.Hp, 0, width);
        float safe = Mathf.Clamp(hp - unit * data.Poison, 0, hp);
        float doom = Mathf.Clamp(unit * data.Doom, 0, safe);
        plate.DrawRect(new(78, 38, 159, 23), new Color(guard ? "243e54" : "532934"));
        if (hp > 0) plate.DrawPolygon([new(left, 38), new(left + hp, 38), new(left + hp, 61), new(left, 61)],
            guard ? [new Color("27659a"), new("53b4da"), new("53b4da"), new("27659a")]
                  : [new Color("b83747"), new("ec505d"), new("ec505d"), new("b83747")]);
        if (doom > 0) plate.DrawRect(new(left, 38, doom, 23), new Color("9845bd"));
        if (hp > safe) plate.DrawRect(new(left + safe, 38, hp - safe, 23), new Color("87c947"));
        if (guard)
        {
            plate.DrawColoredPolygon([new(74, 37), new(103, 37), new(101, 56), new(89, 65), new(76, 56)], new Color("93dfff"));
            plate.DrawColoredPolygon([new(76, 39), new(101, 39), new(99, 55), new(89, 62), new(78, 55)], new Color("245689"));
            Text(data.Block.ToString(), 74, 49, 16, 29, Colors.White, HorizontalAlignment.Center);
        }
        Text($"{data.Hp} / {data.Max}", guard ? 104 : 78, 49, 18, guard ? 120 : 159, Colors.White, HorizontalAlignment.Center, 4);
    }

    internal static void Bars(Control c, Vector2 p, Color color)
    {
        for (int i = 0; i < 3; i++)
            c.DrawRect(new(p.X + 6 * i, p.Y - i * 4, 4, 7 + i * 4), color);
    }
}
