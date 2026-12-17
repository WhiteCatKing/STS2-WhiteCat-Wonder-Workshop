using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

internal sealed class Bar(NCombatUi parent, CombatState state, Creature boss, NHealthBar native) : IDisposable
{
    private readonly Control view = new()
    {
        Name = "OppressiveBossBar",
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly List<Control> hidden = [];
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

        // Leave power icons, block counter and the monster's interaction area alone.
        Hide(native.HpBarContainer);
        Hide(native.GetNodeOrNull<Control>("%HpLabel"));
        Hide(native.GetNodeOrNull<Control>("%InfinityTex"));
        Redraw();
    }

    private void Hide(Control? item)
    {
        if (item?.Visible != true || (item != native.HpBarContainer && native.HpBarContainer.IsAncestorOf(item))) return;
        hidden.Add(item);
        item.Hide();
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
        try { art.Draw(view, fraction, hits); }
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
        foreach (var item in hidden)
            if (GodotObject.IsInstanceValid(item)) item.Show();
        hidden.Clear();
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
