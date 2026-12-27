using Godot;
using OppressiveCombatUI.Core;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Owns the slots for one encounter, independently of the lifetime of enemy sprites.</summary>
internal sealed class EncounterBars(NCombatRoom room, CombatState state, CombatHudLayers layers, Action<string> disable) : IDisposable
{
    private readonly Control root = new()
    {
        Name = "OppressiveBossBars",
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None,
        // Native battle scenery and models are at -10. Leave the rest of the HUD at 0.
        ZAsRelative = false,
        ZIndex = CombatHudLayers.UpperBar
    };
    // Row geometry outlives the UI. An empty slot still contributes its original weight and gap.
    private sealed class Slot(Bar bar)
    {
        public readonly Creature Enemy = bar.Enemy;
        public readonly int Weight = bar.Weight;
        public readonly float Center = bar.Center;
        public readonly bool Secondary = bar.Secondary;
        public Bar? Display = bar;
    }
    private readonly Dictionary<Creature, Slot> slots = [];
    private readonly List<Slot[]> rows = [];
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

    // CreatureNodes excludes sprites already handed off to the death animation.
    private bool Retained(Slot slot) => slot.Display is { } bar && state.Enemies.Contains(slot.Enemy) &&
        GodotObject.IsInstanceValid(bar.Node) && room.CreatureNodes.Contains(bar.Node);

    private void SyncEnemies()
    {
        List<Slot>? newcomers = null;
        var enemies = state.Enemies;
        for (int i = 0; i < enemies.Count; ++i)
        {
            var enemy = enemies[i];
            if (!enemy.IsAlive || enemy.MaxHp <= 0) continue;
            slots.TryGetValue(enemy, out var slot);
            if (slot?.Display is { NeedsNewPhase: false } && Retained(slot)) continue;
            // A creature may enter combat state before its visual nodes are in the tree.
            var node = room.GetCreatureNode(enemy);
            if (!GodotObject.IsInstanceValid(node) || !node!.IsNodeReady() || !node.IsVisibleInTree()) continue;
            var display = node.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar");
            var native = display?.GetNodeOrNull<NHealthBar>("%HealthBar");
            var powers = display?.GetNodeOrNull<NPowerContainer>("%PowerContainer");
            if (powers == null || native == null || native.GetNodeOrNull<Control>("%BlockContainer") == null)
                throw new InvalidOperationException("Native enemy UI was replaced or is incomplete");

            // A mod can bring the same creature back even after its previous UI was released.
            if (slot == null && newcomers == null && slots.Count > 0 && !slots.Values.Any(Retained))
                ClearWave();
            slot?.Display?.Dispose();
            var bar = new Bar(root, enemy, node, native, powers, Fail);
            if (slot == null)
            {
                slot = new Slot(bar);
                slots.Add(enemy, slot);
                (newcomers ??= []).Add(slot);
            }
            else slot.Display = bar;
            bar.Mount();
        }
        if (newcomers == null) return;

        // The parasite spawns its split one creature at a time. Their visuals can
        // become ready on different frames, even in a different order on each peer.
        bool IsSplit(Slot slot) => state.Encounter is PhrogParasiteElite && slot.Enemy.Monster is Wriggler;
        foreach (var group in newcomers.GroupBy(s => (s.Secondary, Split: IsSplit(s))).OrderBy(g => g.Key.Secondary))
        {
            // Only extend the split row. Other reinforcements keep the existing
            // rows fixed, including gaps left by enemies that have already died.
            int index = group.Key.Split ? rows.FindIndex(row => IsSplit(row[0]) && row[0].Secondary == group.Key.Secondary) : -1;
            if (index < 0)
                rows.Add(group.OrderBy(s => s.Center).ToArray());
            else
                rows[index] = rows[index].Concat(group).OrderBy(s => s.Center).ToArray();
        }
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
            layers.UpperBandOccupied = false;
            if (!frame.HasArea()) return;
            bool onScreen = root.IsVisibleInTree();
            float y = frame.Position.Y;
            foreach (var row in rows)
            {
                float gap = frame.Size.Y * .56f;
                float usable = frame.Size.X - gap * (row.Length - 1);
                float total = 0;
                foreach (var bar in row) total += bar.Weight;
                float x = frame.Position.X, bottom = y;
                foreach (var slot in row)
                {
                    var box = new Rect2(x, y, usable * (slot.Weight / total), frame.Size.Y);
                    x = box.End.X + gap;
                    if (slot.Display is not { } bar) continue;
                    bottom = Math.Max(bottom, bar.Layout(box, Retained(slot)));
                    if (bar.Finished)
                    {
                        bar.Dispose();
                        slot.Display = null;
                    }
                    else if (onScreen) layers.UpperBandOccupied = true;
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
        foreach (var slot in slots.Values)
        {
            try { slot.Display?.Dispose(); }
            catch (Exception e) { GD.PrintErr($"[OppressiveCombatUI] Bar cleanup: {e}"); }
        }
        slots.Clear();
        rows.Clear();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        layers.UpperBandOccupied = false;
        if (GodotObject.IsInstanceValid(tree)) tree.ProcessFrame -= Tick;
        ClearWave();
        if (!GodotObject.IsInstanceValid(root)) return;
        root.TreeExiting -= Dispose;
        root.Hide();
        root.QueueFree();
    }
}
