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
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly List<Control> hidden = [];
    private float fraction, trail;
    private Tween? tween;
    private bool disposed;

    public void Mount()
    {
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
        if (item?.Visible != true || native.HpBarContainer.IsAncestorOf(item)) return;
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
            tween?.Kill();
            fraction = Ratio();
            view.Visible = boss.IsAlive;
            if (fraction >= trail || !boss.IsAlive) trail = fraction;
            else
            {
                tween = view.CreateTween();
                tween.TweenInterval(0.16);
                tween.TweenMethod(Callable.From<float>(UpdateTrail), trail, fraction, 0.35)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            }
            Redraw();
        }
        catch (Exception error) { Fail(error); }
    }

    private void UpdateTrail(float value) { trail = value; Redraw(); }
    private void Paint()
    {
        if (disposed) return;
        try { PixelBar.Draw(view, fraction, trail); }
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
        if (!GodotObject.IsInstanceValid(view)) return;
        view.TreeExiting -= Dispose;
        view.Draw -= Paint;
        view.Resized -= Redraw;
        if (GodotObject.IsInstanceValid(tween)) tween.Kill();
        view.Hide();
        view.QueueFree();
    }
}
