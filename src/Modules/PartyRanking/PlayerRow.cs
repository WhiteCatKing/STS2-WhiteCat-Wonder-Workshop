using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class PlayerRow : IDisposable
{
    internal const int Step = 110;
    private readonly Player player;
    private readonly Control root, body, meter;
    private readonly NMultiplayerPlayerState? native;
    private readonly Control? health;
    private readonly uint originalLayer;
    private readonly List<Placement> layout = [];
    private readonly Label life, amount, percent, block;
    private readonly RowArt art;
    private readonly Vector2 origin;
    private readonly int baseZ;
    private int lastZ;
    private float lastScale = 1;
    private Vector2 last;
    private float start, y, lift, startLift, startScale = 1, share;
    private ulong moved;
    private bool rising, placed;
    private int slot = -1;
    internal ulong Id => player.NetId;

    // Store per-node edits independently so another mod's later changes survive disposal.
    private sealed class Placement(Control node, Vector2 position, Vector2 scale)
    {
        private readonly Vector2 origin = node.Position, originalScale = node.Scale;
        internal void Apply()
        {
            node.Position = position;
            node.Scale = scale;
        }
        internal bool Owned => GodotObject.IsInstanceValid(node) &&
            node.Position.IsEqualApprox(position) && node.Scale.IsEqualApprox(scale);
        internal void Restore()
        {
            if (!GodotObject.IsInstanceValid(node)) return;
            if (node.Position.IsEqualApprox(position)) node.Position = origin;
            if (node.Scale.IsEqualApprox(scale)) node.Scale = originalScale;
        }
    }

    internal PlayerRow(Player player, NMultiplayerPlayerState? native, Control root, Font font, Action<Exception> fail)
    {
        this.player = player;
        this.native = native;
        origin = native?.Position ?? Vector2.Zero;
        this.root = root;
        if (native != null)
        {
            body = native;
            if (!body.Scale.IsEqualApprox(Vector2.One) || body.HasNode("OCU_Meter") || body.ClipContents)
                throw new InvalidOperationException("Native player row already has a custom layout.");
            health = body.GetNode<Control>("%HealthBar");
            originalLayer = health.VisibilityLayer;
            if (originalLayer == 0) throw new InvalidOperationException("Another UI owns the player health bar.");
            var icon = body.GetNode<Control>("%CharacterIcon");
            var top = body.GetNode<Control>("TopInfoContainer");
            var iconScale = icon.Scale * 1.24f;
            layout.Add(new(icon, RowArt.Center - icon.Size * iconScale * .5f - icon.PivotOffset * (Vector2.One - iconScale), iconScale));
            layout.Add(new(top, new(88, 0), top.Scale));
            foreach (var name in new[] { "%TurnEndIndicator", "%DisconnectedIndicator", "%NetworkProblemIndicator" })
            {
                var indicator = body.GetNode<Control>(name);
                if (indicator.GetParent() == body)
                    layout.Add(new(indicator, indicator.Position + new Vector2(4, 24), indicator.Scale));
            }
        }
        else
        {
            body = new Control { Name = "Solo", MouseFilter = Control.MouseFilterEnum.Ignore };
            root.AddChild(body);
            body.AddChild(new TextureRect
            {
                Texture = player.Character.IconTexture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Position = RowArt.Center - new Vector2(30, 30), Size = new(60, 60), MouseFilter = Control.MouseFilterEnum.Ignore
            });
            var name = Text(body, font, 22, new Color("ffd56b"), new(88, 0), 248, HorizontalAlignment.Left);
            name.Text = player.Character.Title.GetFormattedText();
        }
        baseZ = lastZ = body.ZIndex;
        meter = new Control { Name = "OCU_Meter", MouseFilter = Control.MouseFilterEnum.Ignore };
        art = new RowArt(meter, fail);
        life = Text(meter, font, 19, Colors.White, new(125, 30), 162);
        block = Text(meter, font, 16, Colors.White, new(273, 30), 56);
        amount = Text(meter, font, 20, Colors.White, new(126, 62), 111, HorizontalAlignment.Left);
        percent = Text(meter, font, 20, Colors.White, new(237, 62), 82, HorizontalAlignment.Right);
        body.AddChild(meter);
        body.MoveChild(meter, 0);
    }

    private static Label Text(Control parent, Font font, int size, Color color, Vector2 at, float width,
        HorizontalAlignment align = HorizontalAlignment.Center)
    {
        var label = new Label
        {
            Position = at, Size = new(width, 32), ClipText = true, HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { Font = font, FontColor = color, FontSize = size,
                OutlineSize = 5, OutlineColor = new Color("0b1017ee") }
        };
        parent.AddChild(label);
        return label;
    }

    internal void Update(Metrics.Score score)
    {
        share = Mathf.Clamp(score.Share, 0, 1);
        amount.Text = score.Amount;
        percent.Text = score.Percent;
        amount.LabelSettings!.FontSize = score.Amount.Length > 9 ? 15 : 20;
        amount.Size = new(score.Percent.Length == 0 ? 194 : 111, 32);
    }

    internal void MoveTo(int rank)
    {
        if (slot == rank) return;
        if (slot < 0) y = rank * Step;
        rising = rank < slot;
        start = y;
        startLift = lift;
        startScale = lastScale;
        moved = Time.GetTicksMsec();
        slot = rank;
    }

    private static float Ease(float x)
    {
        x = Mathf.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    private float Pose(float elapsed)
    {
        float end = slot * Step;
        if (!rising)
        {
            y = Mathf.Lerp(start, end, Ease((elapsed - .14f) / .36f));
            lift = Mathf.Lerp(startLift, 0, Ease(elapsed / .19f));
            return Mathf.Lerp(startScale, 1, Ease(elapsed / .19f));
        }

        // Take the whole row out of the stack, carry it over the intervening
        // players, then let its weight settle. Retarget from the last rendered pose.
        float take = Ease(elapsed / .16f);
        float travel = Ease((elapsed - .14f) / .34f);
        float land = Ease((elapsed - .46f) / .16f);
        float rebound = Mathf.Sin(Mathf.Clamp((elapsed - .62f) / .13f, 0, 1) * Mathf.Pi);
        lift = Mathf.Lerp(startLift, 1, take) * (1 - land);
        y = Mathf.Lerp(start - 7 * take, end - 5, travel) + 5 * land - 1.6f * rebound;
        return Mathf.Lerp(Mathf.Lerp(startScale, 1.135f, take), 1, land) + .014f * rebound;
    }

    internal void Draw(ulong now, NMultiplayerPlayerStateContainer parent)
    {
        if (!GodotObject.IsInstanceValid(body) || !GodotObject.IsInstanceValid(meter) ||
            body.GetParent() != (native != null ? parent : root) || meter.GetParent() != body ||
            (placed && (!body.Position.IsEqualApprox(last) || !body.Scale.IsEqualApprox(Vector2.One * lastScale)
                || body.ZIndex != lastZ || layout.Exists(item => !item.Owned)
                || (health != null && (!GodotObject.IsInstanceValid(health) || health.VisibilityLayer != 0)))))
            throw new InvalidOperationException("Player row was replaced or moved by another UI.");
        if (!placed)
        {
            foreach (var item in layout) item.Apply();
            if (health != null) health.VisibilityLayer = 0;
            placed = true;
        }

        float elapsed = Math.Max(0, ((long)now - (long)moved) * .001f);
        lastScale = Pose(elapsed);
        lastZ = baseZ + (lift > 0 ? 6 : 0);
        var offset = new Vector2(-4 + 42 * lift, 46 + y - (lastScale - 1) * 48);
        last = (native != null ? root.Position + offset - parent.Position : offset) + body.PivotOffset * (lastScale - 1);
        body.Position = last;
        body.Scale = Vector2.One * lastScale;
        body.ZIndex = lastZ;
        var creature = player.Creature;
        int hp = creature.CurrentHp, max = creature.MaxHp, armor = creature.Block;
        if (art.HealthChanged(hp, max, armor))
        {
            life.Text = $"{hp} / {max}";
            block.Text = armor > 0 ? armor.ToString() : "";
        }
        art.Update(now, hp, max, armor, share, slot == 0, lift, rising ? elapsed : 2);
    }

    public void Dispose()
    {
        if (native == null || !GodotObject.IsInstanceValid(native)) return;
        if (placed)
        {
            foreach (var item in layout) item.Restore();
            if (GodotObject.IsInstanceValid(health) && health!.VisibilityLayer == 0) health.VisibilityLayer = originalLayer;
            if (native.Position.IsEqualApprox(last)) native.Position = origin;
            if (native.Scale.IsEqualApprox(Vector2.One * lastScale)) native.Scale = Vector2.One;
            if (native.ZIndex == lastZ) native.ZIndex = baseZ;
        }
        if (GodotObject.IsInstanceValid(meter))
        {
            meter.Hide();
            meter.QueueFree();
        }
    }
}
