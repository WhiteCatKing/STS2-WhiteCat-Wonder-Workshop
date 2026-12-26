using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class PlayerRow : IDisposable
{
    internal const int Step = 70;
    private const float Scale = .88f;
    private readonly Player player;
    private readonly Control root, body, meter;
    private readonly NMultiplayerPlayerState? native;
    private readonly Vector2 origin, initialScale;
    private readonly ColorRect track, fill;
    private readonly Label amount;
    private readonly Control? hp;
    private readonly ColorRect? soloHealth;
    private Vector2 last;
    private float start, y, share;
    private float? lastOpacity;
    private float originalOpacity;
    private ulong moved;
    private bool placed;
    internal ulong Id => player.NetId;
    internal int Slot { get; private set; } = -1;

    internal PlayerRow(Player player, NMultiplayerPlayerState? native, Control root, Font font)
    {
        this.player = player;
        this.native = native;
        this.root = root;
        if (native != null)
        {
            body = native;
            origin = last = body.Position;
            initialScale = body.Scale;
            if (!initialScale.IsEqualApprox(Vector2.One) || body.HasNode("OCU_Meter") || body.ClipContents)
                throw new InvalidOperationException("Native player row already has a custom layout.");
            hp = body.GetNode<Control>("%HealthBar").FindChild("HpBarContainer", true, false) as Control;
        }
        else
        {
            body = new Control { Name = "Solo", MouseFilter = Control.MouseFilterEnum.Ignore };
            root.AddChild(body);
            body.AddChild(new TextureRect
            {
                Texture = player.Character.IconTexture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Position = new(14, 10), Size = new(48, 48), MouseFilter = Control.MouseFilterEnum.Ignore
            });
            var name = Text(body, font, 21, new Color("ffd56b"));
            name.Text = player.Character.Title.GetFormattedText();
            name.Position = new(67, 5);
            name.Size = new(210, 32);
            var background = Bar(body, new(65, 41), new(172, 15), "122424");
            soloHealth = Bar(background, new(4, 3), new(164, 9), "ed3844");
        }
        meter = new Control { Name = "OCU_Meter", MouseFilter = Control.MouseFilterEnum.Ignore };
        body.AddChild(meter);
        track = Bar(meter, new(68, 61), new(166, 7), "071218c9");
        fill = Bar(track, new(1, 1), new(0, 5), "7be4d6");
        amount = Text(meter, font, 18, new Color("f4fafb"));
        amount.Size = new(170, 28);
    }

    private static ColorRect Bar(Control parent, Vector2 position, Vector2 size, string color)
    {
        var rect = new ColorRect { Position = position, Size = size, Color = new Color(color), MouseFilter = Control.MouseFilterEnum.Ignore };
        parent.AddChild(rect);
        return rect;
    }

    private static Label Text(Control parent, Font font, int size, Color color)
    {
        var label = new Label
        {
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { Font = font, FontColor = color, FontSize = size,
                OutlineSize = 5, OutlineColor = new Color("091216e0") }
        };
        parent.AddChild(label);
        return label;
    }

    internal void Update(Metrics.Score score)
    {
        share = Mathf.Clamp(score.Share, 0, 1);
        amount.Text = score.Text;
        var color = Color.FromString(score.Color, new Color("56d9cf"));
        // Reserve red for health, even for red character identities.
        fill.Color = color.R > color.G * 1.35f && color.R > color.B * 1.3f
            ? new Color("efbe70") : new Color(color.R, color.G, color.B).Lerp(Colors.White, .28f);
    }

    internal void MoveTo(int slot)
    {
        if (Slot == slot) return;
        if (Slot < 0) y = slot * Step;
        start = y;
        moved = Time.GetTicksMsec();
        Slot = slot;
    }

    internal void Draw(ulong now, NMultiplayerPlayerStateContainer parent)
    {
        if (!GodotObject.IsInstanceValid(body) || !GodotObject.IsInstanceValid(meter) ||
            body.GetParent() != (native != null ? parent : root) || meter.GetParent() != body ||
            (placed && (!body.Position.IsEqualApprox(last) || !body.Scale.IsEqualApprox(Vector2.One * Scale))))
            throw new InvalidOperationException("Player row was replaced or moved by another UI.");
        float t = Math.Clamp(((long)now - (long)moved) / 280f, 0, 1);
        float end = Slot * Step;
        y = Mathf.Lerp(start, end, t * t * (3 - 2 * t));
        float crossing = 4 * t * (1 - t);
        float arc = end < start ? 12 * crossing : 0;
        FadeBehind(end > start ? crossing : 0);
        var offset = new Vector2(-12 + arc, 25 + y);
        last = native != null ? root.Position + offset - parent.Position : offset;
        body.Position = last;
        body.Scale = Vector2.One * Scale;
        placed = true;
        float width = hp?.Size.X ?? 175;
        track.Size = new(Math.Max(40, width - 9), 7);
        fill.Size = new((track.Size.X - 2) * share, 5);
        amount.Position = new(78 + width, 39);
        if (soloHealth != null)
        {
            var creature = player.Creature;
            soloHealth.Size = new(164 * Math.Clamp((float)creature.CurrentHp / Math.Max(1, creature.MaxHp), 0, 1), 9);
        }
    }

    // Only own the alpha during a pass. Respect any later tint or opacity from another mod.
    private void FadeBehind(float crossing)
    {
        if (lastOpacity == null && crossing <= 0) return;
        var tint = body.Modulate;
        if (lastOpacity is { } old && !Mathf.IsEqualApprox(tint.A, old))
        {
            lastOpacity = null;
            return;
        }
        if (lastOpacity == null) originalOpacity = tint.A;
        tint.A = originalOpacity * (1 - .92f * crossing * crossing);
        body.Modulate = tint;
        lastOpacity = crossing > 0 ? tint.A : null;
    }

    public void Dispose()
    {
        if (native == null || !GodotObject.IsInstanceValid(native)) return;
        FadeBehind(0);
        if (placed)
        {
            if (native.Position.IsEqualApprox(last)) native.Position = origin;
            if (native.Scale.IsEqualApprox(Vector2.One * Scale)) native.Scale = initialScale;
        }
        if (GodotObject.IsInstanceValid(meter))
        {
            meter.Hide();
            meter.QueueFree();
        }
    }
}
