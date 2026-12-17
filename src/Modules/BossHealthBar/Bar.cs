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
    private float fraction, trail, previousTrail, age = 1;
    private bool healing;
    private Tween? tween;
    private bool disposed;

    public void Mount()
    {
        art.Load();
        parent.AddChild(view);
        view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        fraction = trail = Ratio();
        view.Draw += Paint;
        view.Resized += Redraw;
        view.TreeExiting += Dispose;
        boss.CurrentHpChanged += Changed;
        boss.MaxHpChanged += Changed;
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

    private void Changed(int oldValue, int newValue)
    {
        if (disposed) return;
        try
        {
            var next = Ratio();
            if (Mathf.IsEqualApprox(next, fraction) && view.Visible == boss.IsAlive) return;
            if (GodotObject.IsInstanceValid(tween)) tween.Kill();
            healing = next > fraction;
            previousTrail = healing ? next : Math.Max(trail, fraction);
            fraction = next;
            view.Visible = boss.IsAlive;
            if (!boss.IsAlive) return;
            Animate(0);
            tween = view.CreateTween();
            float duration = healing ? .25f : .51f;
            tween.TweenMethod(Callable.From<float>(Animate), 0f, duration, duration);
        }
        catch (Exception error) { Fail(error); }
    }

    private void Animate(float elapsed)
    {
        age = elapsed;
        float t = Math.Clamp((age - .16f) / .35f, 0, 1);
        trail = fraction + (previousTrail - fraction) * (1-t) * (1-t);
        Redraw();
    }

    private void Paint()
    {
        if (disposed) return;
        try { art.Draw(view, fraction, trail, age, healing); }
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
        boss.MaxHpChanged -= Changed;
        state.CreaturesChanged -= CheckRoster;
        foreach (var item in hidden)
            if (GodotObject.IsInstanceValid(item)) item.Show();
        hidden.Clear();
        art.Dispose();
        if (!GodotObject.IsInstanceValid(view)) return;
        view.TreeExiting -= Dispose;
        view.Draw -= Paint;
        view.Resized -= Redraw;
        if (GodotObject.IsInstanceValid(tween)) tween.Kill();
        view.Hide();
        view.QueueFree();
    }
}
