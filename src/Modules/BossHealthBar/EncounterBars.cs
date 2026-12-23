using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Owns the slots for one encounter, independently of the lifetime of enemy sprites.</summary>
internal sealed class EncounterBars(NCombatRoom room, CombatState state, Action<string> disable) : IDisposable
{
    private readonly Control root = new()
    {
        Name = "OppressiveBossBars",
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None,
        // Native battle scenery and models are at -10. Leave the rest of the HUD at 0.
        ZAsRelative = false,
        ZIndex = -7
    };
    private readonly Dictionary<Creature, Bar> slots = [];
    private readonly List<Bar[]> rows = [];
    private SceneTree? tree;
    private bool disposed;

    private bool stopping;

    public void Mount()
    {
        room.Ui.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.TreeExiting += Dispose;
        tree = root.GetTree();
        tree.ProcessFrame += Tick;
    }

    private bool Living(Bar bar) => bar.Enemy.IsAlive && state.Enemies.Contains(bar.Enemy);

    private void SyncEnemies()
    {
        // Test Subject changes form on the same Creature. Rebind only after its next life begins.
        if (slots.Count == 1 && rows[0][0].NeedsNewPhase) ClearWave();
        List<Bar>? newcomers = null;
        var enemies = state.Enemies;
        for (int i = 0; i < enemies.Count; ++i)
        {
            var enemy = enemies[i];
            if (slots.ContainsKey(enemy) || !enemy.IsAlive || enemy.MaxHp <= 0) continue;
            // A creature may enter combat state before its visual nodes are in the tree.
            var node = room.GetCreatureNode(enemy);
            if (node == null || !node.IsNodeReady() || !node.IsVisibleInTree()) continue;
            var display = node.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar");
            var native = display?.GetNodeOrNull<NHealthBar>("%HealthBar");
            var powers = display?.GetNodeOrNull<NPowerContainer>("%PowerContainer");
            if (powers == null || native == null || native.GetNodeOrNull<Control>("%BlockContainer") == null)
                throw new InvalidOperationException("Native enemy UI was replaced or is incomplete");

            // A fresh wave replaces the defeated roster. A death alone never changes the grid.
            if (newcomers == null && slots.Count > 0 && !slots.Values.Any(Living)) ClearWave();
            var bar = new Bar(root, enemy, node, native, powers, Fail);
            slots.Add(enemy, bar);
            bar.Mount();
            (newcomers ??= []).Add(bar);
        }
        if (newcomers == null) return;

        // Enemies entering together share a row. Later reinforcements never resize old slots.
        foreach (var group in newcomers.GroupBy(bar => bar.Secondary).OrderBy(group => group.Key))
            rows.Add(group.OrderBy(bar => bar.Center).ToArray());
        GD.Print($"[OppressiveCombatUI] {state.Encounter?.Id.Entry} layout " +
            string.Join(" / ", rows.Select(row => string.Join(", ", row.Select(bar =>
                $"{bar.Enemy.Monster?.Id.Entry}@{bar.Center:0}({bar.Weight})")))));
    }

    private void Tick()
    {
        if (disposed || stopping) return;
        try
        {
            SyncEnemies();
            var frame = PixelBar.Bounds(root);
            if (!frame.HasArea()) return;
            float y = frame.Position.Y;
            foreach (var row in rows)
            {
                float gap = frame.Size.Y * .56f;
                float usable = frame.Size.X - gap * (row.Length - 1);
                float total = 0;
                foreach (var bar in row) total += bar.Weight;
                float x = frame.Position.X, bottom = y;
                foreach (var bar in row)
                {
                    var box = new Rect2(x, y, usable * (bar.Weight / total), frame.Size.Y);
                    bottom = Math.Max(bottom, bar.Layout(box, Living(bar)));
                    x = box.End.X + gap;
                }
                y = bottom + frame.Size.Y * .21f;
            }
        }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        if (disposed || stopping) return;
        stopping = true;
        // Failure may originate in a Godot draw callback. Unmount outside the traversal.
        Callable.From(() => { if (!disposed) disable(error.ToString()); }).CallDeferred();
    }

    private void ClearWave()
    {
        foreach (var bar in slots.Values)
        {
            try { bar.Dispose(); }
            catch (Exception e) { GD.PrintErr($"[OppressiveCombatUI] Bar cleanup: {e}"); }
        }
        slots.Clear();
        rows.Clear();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (GodotObject.IsInstanceValid(tree)) tree.ProcessFrame -= Tick;
        ClearWave();
        if (!GodotObject.IsInstanceValid(root)) return;
        root.TreeExiting -= Dispose;
        root.Hide();
        root.QueueFree();
    }
}
