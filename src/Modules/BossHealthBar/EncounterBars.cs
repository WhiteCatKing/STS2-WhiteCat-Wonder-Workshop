using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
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
    private sealed class Slot(Creature enemy, NCreature node)
    {
        public readonly Creature Enemy = enemy;
        public readonly int Weight = Math.Max(1, enemy.MaxHp);
        public readonly float Center = node.Hitbox.GetGlobalRect().GetCenter().X;
        public readonly bool Secondary = enemy.Monster is KinFollower or TorchHeadAmalgam || enemy.IsSecondaryEnemy;
        public NCreature Node = node;
        public Bar? Display;
    }
    private readonly Dictionary<Creature, Slot> slots = [];
    private readonly List<Slot[]> rows = [];
    private SceneTree? tree;
    private bool disposed;

    private bool stopping;
    private PowerTips? tips;

    public void Mount()
    {
        room.Ui.AddChild(root);
        tips = new(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.TreeExiting += Dispose;
        tree = root.GetTree();
        tree.ProcessFrame += Tick;
    }

    // CreatureNodes excludes sprites already handed off to the death animation.
    private bool Retained(Slot slot) => state.Enemies.Contains(slot.Enemy) &&
        GodotObject.IsInstanceValid(slot.Node) && room.CreatureNodes.Contains(slot.Node);

    private void SyncEnemies()
    {
        List<Slot>? newcomers = null;
        var enemies = state.Enemies;
        for (int i = 0; i < enemies.Count; ++i)
        {
            var enemy = enemies[i];
            if (!enemy.IsAlive || enemy.MaxHp <= 0) continue;
            slots.TryGetValue(enemy, out var slot);
            if (slot?.Display is { NeedsNewPhase: false, Intact: true } && Retained(slot)) continue;
            if (slot?.Display is { } previous)
            {
                previous.Dispose();
                slot.Display = null;
            }

            // Reserve the segment even if a mod temporarily owns the native display.
            var node = room.GetCreatureNode(enemy);
            if (!GodotObject.IsInstanceValid(node) || !node!.IsNodeReady() || !node.IsVisibleInTree()) continue;
            if (slot == null)
            {
                if (newcomers == null && slots.Count > 0 && !slots.Values.Any(Retained)) ClearWave();
                slot = new Slot(enemy, node);
                slots.Add(enemy, slot);
                (newcomers ??= []).Add(slot);
            }
            else slot.Node = node;

            var display = node.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar");
            var native = display?.GetNodeOrNull<NHealthBar>("%HealthBar");
            var powers = display?.GetNodeOrNull<NPowerContainer>("%PowerContainer");
            if (powers == null || powers.IsQueuedForDeletion() || native == null || !native.IsNodeReady() ||
                native.IsQueuedForDeletion() || !ForegroundPalette.Ready(native)) continue;

            slot.Display = new Bar(root, enemy, node, native, powers, Fail);
            slot.Display.Mount();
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
            if (!frame.HasArea()) { tips?.Clear(); return; }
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
                    else if (onScreen && bar.Visible) layers.UpperBandOccupied = true;
                }
                y = bottom + frame.Size.Y * .21f;
            }
            Inspect();
        }
        catch (Exception error) { Fail(error); }
    }

    private void Inspect()
    {
        if (tips == null) return;
        if (PowerTips.CanInspect(root, out var point, out var hit) &&
            (hit is NPower || (!layers.RankingBounds.HasPoint(point) && PowerTips.Background(hit))))
        {
            foreach (var slot in slots.Values)
            {
                if (slot.Display?.Inspect(point) is not { } target) continue;
                // A real NPower can already have created a tooltip on its creature's
                // hitbox. Keep that instance and its native subscription, moving only
                // this tip beside the relocated icon. Never remove another owner's tip.
                if (hit is NPower icon && ReferenceEquals(icon.Model, target.Power) &&
                    NativeTip(slot.Node.Hitbox) is { } native)
                {
                    tips.Clear();
                    PowerTips.Align(native, target.Anchor);
                }
                else tips.Show(target);
                return;
            }
        }
        tips.Clear();
    }

    private static NHoverTipSet? NativeTip(Control hitbox)
    {
        if (NGame.Instance?.HoverTipsContainer is not { } host) return null;
        for (int i = host.GetChildCount() - 1; i >= 0; i--)
            if (host.GetChild(i) is NHoverTipSet set && !set.IsQueuedForDeletion() &&
                set.Get(NHoverTipSet.PropertyName._owner).AsGodotObject() == hitbox)
                return set;
        return null;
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
        tips?.Clear();
        ClearWave();
        if (!GodotObject.IsInstanceValid(root)) return;
        root.TreeExiting -= Dispose;
        root.Hide();
        root.QueueFree();
    }
}
