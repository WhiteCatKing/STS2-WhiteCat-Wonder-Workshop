using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

internal sealed class Bar(NCombatUi parent, CombatState state, Creature boss, NHealthBar native, NPowerContainer container, NSelectionReticle? reticle) : IDisposable
{
    private readonly Control view = new()
    {
        Name = "OppressiveBossBar",
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly PowerRows powers = new(container);
    private readonly SelectionHalo? halo = reticle == null ? null : new SelectionHalo(reticle);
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
    private SceneTree? tree;
    private readonly ForegroundPalette palette = new();
    private readonly PixelBar art = new();
    private float fraction;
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
        fraction = Ratio();
        view.Draw += Paint;
        view.Resized += Redraw;
        view.TreeExiting += Dispose;
        boss.CurrentHpChanged += Changed;
        boss.MaxHpChanged += Rescale;
        state.CreaturesChanged += CheckRoster;

        palette.Mount(view, native);
        halo?.Mount(view);
        view.AddChild(health);
        health.AddThemeFontOverride("font", native.GetNode<Label>("%HpLabel").GetThemeFont("font"));
        health.AddThemeColorOverride("font_color", Colors.White);
        health.AddThemeColorOverride("font_outline_color", Colors.Black);
        tree = view.GetTree();
        tree.ProcessFrame += Layout;
        Layout();
        Redraw();
    }

    private Rect2 lastBox;
    private int lastHp = -1, lastMax = -1;

    private void Layout()
    {
        if (disposed) return;
        try
        {
            var box = PixelBar.Bounds(view);
            if (box.Size.X <= 0) return;
            if (lastBox != box)
            {
                lastBox = box;
                health.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(box.Size.Y * .63f));
                health.AddThemeConstantOverride("outline_size", Math.Max(2, Mathf.RoundToInt(box.Size.Y * .145f)));
                health.Size = box.Size;
                health.Position = box.GetCenter() - health.Size * .5f;
            }
            bool show = boss.IsAlive && boss.HpDisplay.ShowsNumbers();
            if (health.Visible != show) health.Visible = show;
            if (show && (boss.CurrentHp != lastHp || boss.MaxHp != lastMax))
            {
                lastHp = boss.CurrentHp;
                lastMax = boss.MaxHp;
                health.Text = $"{lastHp}/{lastMax}";
            }
            powers.Layout(view, box);
            halo?.Update(box, boss.IsAlive);
        }
        catch (Exception error) { Fail(error); }
    }

    private void CheckRoster(ICombatState _)
    {
        if (state.Enemies.Count != 1 || state.Enemies[0] != boss) Dispose();
    }

    private float Ratio() => Math.Clamp((float)boss.CurrentHp / Math.Max(1, boss.MaxHp), 0, 1);
    private void Redraw() { if (!disposed) view.QueueRedraw(); }

    private void Rescale(int oldMax, int newMax)
    {
        if (disposed) return;
        fraction = Ratio();
        Redraw();
    }

    private void Changed(int oldValue, int newValue)
    {
        if (disposed) return;
        try
        {
            var before = Math.Clamp((float)oldValue / Math.Max(1, boss.MaxHp), 0, 1);
            fraction = Ratio();
            if (before == fraction) return;
            var hit = new Hit(before, fraction);
            hits.Add(hit);
            view.Show();
            Redraw();
            // Each hit owns its clock. A follow-up cannot cancel an earlier falling piece.
            var duration = hit.Healing ? Hit.FlashSeconds : Hit.FallSeconds;
            var clock = view.CreateTween();
            clock.TweenMethod(Callable.From<float>(seconds =>
            {
                if (disposed) return;
                hit.Age = seconds;
                if (seconds >= duration)
                {
                    hits.Remove(hit);
                    if (hits.Count == 0 && !boss.IsAlive) view.Hide();
                }
                Redraw();
            }), 0f, duration, duration);
        }
        catch (Exception error) { Fail(error); }
    }

    private void Paint()
    {
        if (disposed) return;
        try { art.Draw(view, fraction, hits, palette); }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        GD.PrintErr($"[OppressiveCombatUI] Restoring native UI: {error}");
        Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        boss.CurrentHpChanged -= Changed;
        boss.MaxHpChanged -= Rescale;
        state.CreaturesChanged -= CheckRoster;
        if (GodotObject.IsInstanceValid(tree)) tree.ProcessFrame -= Layout;
        powers.Restore();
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
