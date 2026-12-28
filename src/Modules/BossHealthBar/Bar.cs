using Godot;
using OppressiveCombatUI.Core;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;

namespace OppressiveCombatUI.Modules.BossHealthBar;

internal sealed class Bar(Control parent, Creature boss, NCreature node, NHealthBar native, NPowerContainer container, Action<Exception> fail) : IDisposable
{
    private readonly Control view = new()
    {
        Name = "OppressiveBossBar",
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly PowerRows powers = new(container);
    private readonly SelectionHalo? halo = node.GetNodeOrNull<NSelectionReticle>("%SelectionReticle") is { } reticle
        ? new SelectionHalo(reticle) : null;
    private readonly BlockBadge block = new(native, native.GetNode<Control>("%BlockContainer"));
    private readonly LayerOverride shield = new(native.GetNode<Control>("%BlockContainer"), -5);
    private readonly LayerOverride buffs = new(container, -5);
    private readonly LayerOverride intents = new(node.IntentContainer, -3);
    private sealed class LayerOverride(CanvasItem target, int layer)
    {
        private readonly int index = target.ZIndex;
        private readonly bool relative = target.ZAsRelative;
        private bool applied;
        public void Apply()
        {
            if (!GodotObject.IsInstanceValid(target)) return;
            // Leave later draw-order changes alone until the original pair returns.
            if (target.ZAsRelative != relative || target.ZIndex != index) return;
            if (!relative && index >= layer) return;
            target.ZAsRelative = false;
            target.ZIndex = layer;
            applied = true;
        }
        public void Restore()
        {
            if (!applied || !GodotObject.IsInstanceValid(target)) return;
            applied = false;
            if (!target.ZAsRelative && target.ZIndex == layer)
            {
                target.ZIndex = index;
                target.ZAsRelative = relative;
            }
        }
    }
    private readonly Label health = new()
    {
        Name = "BossHealthValue",
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        ClipText = true
    };
    private bool dead;
    private bool numbers;
    private Tween? fade;
    // The stock UI waits another half second before fading. Keep it suppressed
    // until restoring its visibility layers cannot flash a second bar at the feet.
    public bool Finished => dead && !view.Visible &&
        (!GodotObject.IsInstanceValid(native) || !native.IsVisibleInTree() ||
         native.GetParent() is not CanvasItem display || display.Modulate.A <= .001f);
    public bool NeedsNewPhase => dead && boss.IsAlive && boss.Monster is TestSubject;
    private readonly ForegroundPalette palette = new();
    private readonly PixelBar art = new();
    private readonly List<Hit> hits = [];

    internal sealed class Hit(float before, float after)
    {
        public const float FlashSeconds = .25f, FallSeconds = .75f;
        public readonly float Before = before, After = after;
        public bool Healing => After > Before;
        public float Age;
    }
    private bool disposed;

    public void Mount()
    {
        art.Load();
        parent.AddChild(view);
        view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        view.Draw += Paint;
        view.Resized += Redraw;
        view.TreeExiting += Dispose;
        boss.CurrentHpChanged += Changed;
        boss.MaxHpChanged += Rescale;

        palette.Mount(view, native);
        RenderingServer.FramePreDraw += BeforeDraw;
        halo?.Mount(view);
        view.AddChild(health);
        health.AddThemeFontOverride("font", native.GetNode<Label>("%HpLabel").GetThemeFont("font"));
        health.AddThemeColorOverride("font_color", Colors.White);
        health.AddThemeColorOverride("font_outline_color", Colors.Black);
        Redraw();
    }

    private void BeforeDraw()
    {
        if (disposed) return;
        try
        {
            // A split or room change can free the native UI after Layout in this same frame.
            if (!GodotObject.IsInstanceValid(view) || !view.IsInsideTree() || view.IsQueuedForDeletion() ||
                !GodotObject.IsInstanceValid(native) || !native.IsInsideTree() || native.IsQueuedForDeletion()) return;
            bool alive = !dead && boss.IsAlive;
            if (suspended) return;
            if (block.Place(view, lastBox, alive, numbers ? textWidth : 0, out var layout)) shield.Apply();
            else shield.Restore();
            var center = lastBox.GetCenter() + new Vector2(layout.LabelX, 0);
            var pos = center - health.Size * .5f;
            if (health.Position != pos) health.Position = pos;
            if (health.Scale.X != layout.LabelScale) health.Scale = Vector2.One * layout.LabelScale;
            if (alive) palette.Refresh(view, boss);
        }
        catch (Exception e) { fail(e); }
    }

    private bool suspended;
    public bool Visible => !suspended && view.Visible;
    public bool Intact => !disposed && GodotObject.IsInstanceValid(native) && !native.IsQueuedForDeletion() &&
        GodotObject.IsInstanceValid(container) && !container.IsQueuedForDeletion() && block.Valid && palette.Intact;

    private void ReleaseLayout()
    {
        shield.Restore();
        block.Restore();
        buffs.Restore();
        intents.Restore();
        powers.Restore();
        palette.Release();
    }

    private Rect2 lastBox;
    private float textWidth;
    private int lastHp = -1, lastMax = -1;

    public float Layout(Rect2 box, bool retained)
    {
        if (disposed) return box.End.Y;
        bool alive = retained && boss.IsAlive;
        if (alive)
        {
            if (!palette.TryRoute())
            {
                if (!suspended)
                {
                    suspended = true;
                    view.Hide();
                    ReleaseLayout();
                }
                return box.End.Y;
            }
            suspended = false;
            intents.Apply();
            numbers = boss.HpDisplay.ShowsNumbers() ||
                (boss.Monster is WaterfallGiant && boss.HpDisplay == HpDisplay.InfiniteWithoutNumbers);
        }
        if (suspended)
        {
            dead = true;
            return box.End.Y;
        }
        if (dead == alive)
        {
            dead = !alive;
            hits.Clear();
            health.AddThemeColorOverride("font_color", dead ? Colors.LightGray : Colors.White);
            Redraw();
        }
        UpdateFade(!alive && (!retained || boss.Monster is TestSubject or PhrogParasite or WaterfallGiant));
        bool showing = health.Visible != numbers;
        if (showing) health.Visible = numbers;
        int hp = alive ? boss.CurrentHp : 0;
        bool changed = numbers && (hp != lastHp || boss.MaxHp != lastMax);
        if (changed)
        {
            lastHp = hp;
            lastMax = boss.MaxHp;
            health.Text = $"{lastHp}/{lastMax}";
        }
        if (lastBox != box || changed || showing)
        {
            float size = Math.Min(box.Size.Y * .75f, box.Size.X / Math.Max(1, health.Text.Length) * 1.28f);
            health.AddThemeFontSizeOverride("font_size", Math.Max(1, Mathf.RoundToInt(size)));
            health.AddThemeConstantOverride("outline_size", Math.Max(2, Mathf.RoundToInt(size * .19f)));
            health.Size = box.Size;
            health.PivotOffset = health.Size * .5f;
            health.Position = box.GetCenter() - health.PivotOffset;
            textWidth = numbers ? health.GetThemeFont("font").GetStringSize(health.Text,
                HorizontalAlignment.Left, -1, health.GetThemeFontSize("font_size")).X +
                health.GetThemeConstant("outline_size") : 0;
            lastBox = box;
            Redraw();
        }
        halo?.Update(box, alive);
        float bottom = powers.Layout(view, box, alive);
        if (powers.Active) buffs.Apply();
        else buffs.Restore();
        return bottom;
    }

    internal PowerHit? Inspect(Vector2 pointer)
    {
        if (!Visible || dead || disposed || !boss.IsAlive || !Intact) return null;
        var rect = view.GetGlobalTransformWithCanvas() * lastBox;
        if (rect.HasPoint(pointer))
            return new(boss, null, new Rect2(pointer.X - 5, rect.Position.Y, 10, rect.Size.Y));
        if (powers.IconAt(pointer) is { } icon)
            return new(boss, icon.Model, PowerTips.Bounds(icon));
        return null;
    }

    private void UpdateFade(bool retiring)
    {
        if (!retiring)
        {
            if (fade != null)
            {
                if (fade.IsValid()) fade.Kill();
                fade = null;
                view.Modulate = Colors.White;
            }
            if (!view.Visible) view.Show();
            return;
        }
        if (!view.Visible || fade != null) return;
        if (SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant)
        {
            view.Hide();
            return;
        }
        // NCreatureStateDisplay.AnimateOutSimple, without its initial hold.
        fade = view.CreateTween();
        fade.TweenProperty(view, "modulate:a", 0f, .5)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        fade.TweenCallback(Callable.From(view.Hide));
    }

    private float Ratio() => Math.Clamp((float)boss.CurrentHp / Math.Max(1, boss.MaxHp), 0, 1);
    private void Redraw() { if (!disposed) view.QueueRedraw(); }

    private void Rescale(int oldMax, int newMax) => Redraw();

    private void Changed(int oldValue, int newValue)
    {
        if (disposed) return;
        try
        {
            var before = Math.Clamp((float)oldValue / Math.Max(1, boss.MaxHp), 0, 1);
            var fraction = Ratio();
            if (before == fraction || oldValue <= 0 || newValue <= 0) { Redraw(); return; }
            var hit = new Hit(before, fraction);
            hits.Add(hit);
            Redraw();
            // Each hit owns its clock. A follow-up cannot cancel an earlier falling piece.
            var duration = hit.Healing ? Hit.FlashSeconds : Hit.FallSeconds;
            var clock = view.CreateTween();
            clock.TweenMethod(Callable.From<float>(seconds =>
            {
                if (disposed) return;
                hit.Age = seconds;
                if (seconds >= duration) hits.Remove(hit);
                Redraw();
            }), 0f, duration, duration);
        }
        catch (Exception error) { fail(error); }
    }

    private void Paint()
    {
        if (disposed) return;
        try
        {
            if (!lastBox.HasArea()) return;
            if (dead) PixelBar.DrawDead(view, lastBox);
            else art.Draw(view, lastBox, hits, palette);
        }
        catch (Exception error) { fail(error); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (fade?.IsValid() == true) fade.Kill();
        boss.CurrentHpChanged -= Changed;
        boss.MaxHpChanged -= Rescale;
        RenderingServer.FramePreDraw -= BeforeDraw;
        ReleaseLayout();
        if (GodotObject.IsInstanceValid(view)) view.Material = null;
        halo?.Dispose();
        palette.Dispose();
        art.Dispose();
        if (!GodotObject.IsInstanceValid(view)) return;
        view.TreeExiting -= Dispose;
        view.Draw -= Paint;
        view.Resized -= Redraw;
        hits.Clear();
        view.Hide();
        view.QueueFree();
    }
}
