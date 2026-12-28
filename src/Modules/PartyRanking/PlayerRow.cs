using Godot;
using OppressiveCombatUI.Core;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class PlayerRow : IDisposable
{
    private const float Winner = 1.07f;
    private readonly Player player;
    private readonly Control root, body, meter, icon;
    private readonly NMultiplayerPlayerState? native;
    private readonly Control? health, top, reticle;
    private readonly uint healthLayer, topLayer;
    private readonly Vector2 origin, iconOrigin, iconScale, fittedIcon, fittedScale;
    private readonly Vector2 hitSize, reticleSize, reticleOrigin, reticleScale, pivot;
    // Vanilla border textures protrude 10 px beyond the reticle and have a 2 px transparent edge.
    private static readonly Vector2 Inset = new(8, 8);
    private readonly RowArt art;
    private readonly StatusDrawer drawer;
    private readonly int baseZ;
    private readonly bool relative;
    private readonly SoftFocus? focus;
    private bool recessed;
    private int lastZ;
    private float scale = 1, startScale = 1, progress = 1, lift, startLift, start, y;
    private Vector2 last;
    private bool rising, placed;
    private int slot = -1;
    internal int Desired { get; set; }
    internal ulong Id => player.NetId;
    internal float Extra => drawer.Height * (slot == 0 ? Winner : 1);
    private readonly List<(CanvasItem Item, Material? Material)> tinted = [];
    private ShaderMaterial? gray;

    internal bool Attached(NMultiplayerPlayerStateContainer list) =>
        Ranking.Alive(body) && body.GetParent() == (native != null ? list : root)
        && Ranking.Alive(meter) && meter.GetParent() == body && Ranking.Alive(icon)
        && (native == null || (ReferenceEquals(native.Player, player) && Ranking.Alive(health!)
            && Ranking.Alive(top!) && Ranking.Alive(reticle!) && Ranking.Alive(native.Hitbox)));

    internal bool Represents(Player current) => ReferenceEquals(player, current);

    internal void CheckPlacement(Dictionary<NMultiplayerPlayerState, RowHandoff> moved)
    {
        if (!placed || native == null) return;
        var applied = new RowPose(last, Vector2.One * scale, fittedIcon, fittedScale);
        if (!applied.Matches(RowPose.Read(body, icon)))
            moved[native] = new(new(origin, Vector2.One, iconOrigin, iconScale), applied);
    }

    internal PlayerRow(Player player, NMultiplayerPlayerState? native, Control root, Font font, int seat,
        Action<Exception> fail, RowPose? original)
    {
        this.player = player;
        this.native = native;
        this.root = root;
        origin = original?.Position ?? native?.Position ?? Vector2.Zero;
        if (native != null)
        {
            body = native;
            focus = new SoftFocus(body);
            if (body.HasNode("OCU_Meter") || body.ClipContents)
                throw new InvalidOperationException("Native player row already has a custom layout.");
            health = body.GetNode<Control>("%HealthBar");
            top = body.GetNode<Control>("TopInfoContainer");
            healthLayer = health.VisibilityLayer;
            topLayer = top.VisibilityLayer;
            if (healthLayer == 0 || topLayer == 0) throw new InvalidOperationException("Another UI owns player information.");
            icon = body.GetNode<Control>("%CharacterIcon");
            reticle = body.GetNode<Control>("%SelectionReticle");
            reticleSize = reticle.Size;
            reticleOrigin = reticle.Position;
            reticleScale = reticle.Scale;
            pivot = reticle.PivotOffset;
            hitSize = native.Hitbox.Size;
        }
        else
        {
            body = new Control { Name = "Solo", MouseFilter = Control.MouseFilterEnum.Ignore };
            root.AddChild(body);
            icon = new TextureRect
            {
                Texture = player.Character.IconTexture,
                Size = new(60, 60),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            body.AddChild(icon);
        }
        iconOrigin = original?.IconPosition ?? icon.Position;
        iconScale = original?.IconScale ?? icon.Scale;
        fittedScale = iconScale * 60 / Math.Max(1, Math.Max(icon.Size.X * iconScale.X, icon.Size.Y * iconScale.Y));
        fittedIcon = RowArt.Center - icon.Size * fittedScale * .5f - icon.PivotOffset * (Vector2.One - fittedScale);
        relative = body.ZAsRelative;
        baseZ = lastZ = body.ZIndex;
        meter = new Control { Name = "OCU_Meter", Size = RowArt.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        body.AddChild(meter);
        body.MoveChild(meter, 0);
        try
        {
            art = new RowArt(meter, font, player, seat, native, fail);
            drawer = new StatusDrawer(meter, font, fail);
        }
        catch
        {
            // The caller cannot dispose a row whose constructor never returned.
            meter.QueueFree();
            throw;
        }
    }

    internal bool CanTarget(NTargetManager manager)
    {
        // Some target modes accept only non-creature objects such as a merchant.
        try { return native != null && manager.AllowedToTargetNode(native); }
        catch (ArgumentOutOfRangeException) { return false; }
    }
    internal void Update(Metrics.Score score) => art.Score(score);

    internal void Refresh()
    {
        art.Refresh();
        drawer.Refresh(player);
    }

    private void SetGray(bool dead)
    {
        if (dead == (tinted.Count > 0)) return;
        if (!dead)
        {
            foreach (var (item, original) in tinted)
                if (GodotObject.IsInstanceValid(item) && item.Material == gray) item.Material = original;
            tinted.Clear();
            return;
        }
        gray ??= new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            void fragment() {
                float y = dot(COLOR.rgb, vec3(0.299, 0.587, 0.114));
                COLOR.rgb = vec3(y);
            }
            """ } };
        void Tint(CanvasItem item)
        {
            tinted.Add((item, item.Material));
            item.Material = gray;
            foreach (var child in item.GetChildren().OfType<CanvasItem>()) Tint(child);
        }
        Tint(meter);
        Tint(icon);
        if (reticle != null) Tint(reticle);
    }

    private static float Ease(float x)
    {
        x = Mathf.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    internal void Layout(float dt, bool open, bool locked, bool justLocked)
    {
        if (locked && slot >= 0)
        {
            // Never leave two hitboxes superimposed when a selection starts mid-swap.
            if (justLocked) progress = 1;
            return;
        }
        drawer.Animate(open, dt);
        if (slot == Desired) return;
        rising = Desired < slot;
        progress = slot < 0 ? 1 : 0;
        (start, startLift, startScale, slot) = (y, lift, scale, Desired);
    }

    internal int Slot => slot;

    private void Pose(float end, float dt)
    {
        progress = Math.Min(1, progress + dt / .51f);
        float final = slot == 0 ? Winner : 1;
        if (progress >= 1) { (y, lift, scale) = (end, 0, final); return; }
        if (!rising)
        {
            float fall = Ease((progress - .205f) / .605f);
            y = Mathf.Lerp(start, end, fall);
            lift = startLift * (1 - Ease(progress / .2f));
            scale = Mathf.Lerp(startScale, final, fall);
            return;
        }
        float take = Ease(progress / .21f), travel = Ease((progress - .19f) / .542f);
        float land = Ease((progress - .698f) / .154f), hit = land - Ease((progress - .852f) / .148f);
        lift = Mathf.Lerp(startLift, 1, take) * (1 - land);
        y = Mathf.Lerp(start, end, travel) - 6 * lift + 3 * hit;
        scale = Mathf.Lerp(Mathf.Lerp(startScale, 1.14f, take), final, land) - .022f * hit;
    }

    internal Rect2 Bounds => new(body.GlobalPosition, new Vector2(RowArt.Size.X, RowArt.Size.Y + drawer.Height) * scale);
    internal bool Owns(Control hit) => native != null && (native == hit || native.IsAncestorOf(hit));

    internal PowerHit? Inspect(Vector2 point)
    {
        if (!placed || !body.IsVisibleInTree() || !player.Creature.IsAlive) return null;
        var area = PowerTips.Bounds(meter);
        if (area.HasPoint(point)) return new(player.Creature, null, area);
        if (drawer.IconAt(point) is not { } power) return null;
        return new(player.Creature, power, new Rect2(area.Position.X, point.Y, area.Size.X, 1));
    }

    internal void SetDepth(bool behind)
    {
        if (native == null) return;
        if (recessed != behind)
        {
            focus!.Set(behind);
            native.ZAsRelative = behind ? false : relative;
            recessed = behind;
        }
        lastZ = behind ? CombatHudLayers.Recessed + (lift > 0 ? 1 : 0) : baseZ + (lift > 0 ? 6 : 0);
        native.ZIndex = lastZ;
    }

    internal void Draw(ulong now, float dt, float end, NMultiplayerPlayerStateContainer parent)
    {
        if (placed && (body.ZIndex != lastZ || (health != null && (health.VisibilityLayer != 0 || top!.VisibilityLayer != 0))))
            throw new InvalidOperationException("Player row visibility or depth changed.");
        if (!placed)
        {
            placed = true;
            icon.Position = fittedIcon;
            icon.Scale = fittedScale;
            if (health != null) { health.VisibilityLayer = 0; top!.VisibilityLayer = 0; }
        }
        Pose(end, dt);
        var offset = new Vector2(10 * lift, 44 + y - (scale - 1) * RowArt.Size.Y / 2);
        last = (native != null ? root.Position + offset - parent.Position : offset) + body.PivotOffset * (scale - 1);
        body.Position = last;
        body.Scale = Vector2.One * scale;
        if (native != null)
        {
            // Vanilla writes a deferred width on focus. Use local coordinates throughout, including while lifted.
            native.Hitbox.Size = RowArt.Size;
            reticle!.Size = RowArt.Size - 2 * Inset;
            reticle.PivotOffset = reticle.Size / 2;
            reticle.Position = Inset;
            reticle.Scale = Vector2.One;
        }
        SetGray(player.Creature.IsDead);
        art.Animate(now, dt, slot == 0, lift);
    }

    public void Dispose()
    {
        focus?.Set(false);
        SetGray(false);
        if (native == null || !GodotObject.IsInstanceValid(native)) return;
        if (placed)
        {
            if (GodotObject.IsInstanceValid(icon))
            {
                if (icon.Position.IsEqualApprox(fittedIcon)) icon.Position = iconOrigin;
                if (icon.Scale.IsEqualApprox(fittedScale)) icon.Scale = iconScale;
            }
            if (GodotObject.IsInstanceValid(health) && health!.VisibilityLayer == 0) health.VisibilityLayer = healthLayer;
            if (GodotObject.IsInstanceValid(top) && top!.VisibilityLayer == 0) top.VisibilityLayer = topLayer;
            if (GodotObject.IsInstanceValid(native.Hitbox) && native.Hitbox.Size == RowArt.Size) native.Hitbox.Size = hitSize;
            if (GodotObject.IsInstanceValid(reticle))
            {
                if (reticle!.PivotOffset == RowArt.Size / 2 - Inset) reticle.PivotOffset = pivot;
                if (reticle.Size == RowArt.Size - 2 * Inset) reticle.Size = reticleSize;
                if (reticle.Position == Inset) reticle.Position = reticleOrigin;
                if (reticle.Scale == Vector2.One) reticle.Scale = reticleScale;
            }
            if (native.Position.IsEqualApprox(last)) native.Position = origin;
            if (native.Scale.IsEqualApprox(Vector2.One * scale)) native.Scale = Vector2.One;
            if (recessed && !native.ZAsRelative) native.ZAsRelative = relative;
            if (native.ZIndex == lastZ) native.ZIndex = baseZ;
        }
        if (GodotObject.IsInstanceValid(meter))
        {
            meter.Hide();
            meter.QueueFree();
        }
    }
}
