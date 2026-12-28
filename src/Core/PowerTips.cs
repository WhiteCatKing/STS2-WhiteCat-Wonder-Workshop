using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace OppressiveCombatUI.Core;

// Coordinates are viewport coordinates, including the CanvasLayer and animated row scale.
internal readonly record struct PowerHit(Creature Creature, PowerModel? Power, Rect2 Anchor);

internal sealed class PowerTips(Control owner)
{
    private Creature? creature;
    private PowerModel? power;
    private NHoverTipSet? shown;
    private Rect2 anchor;
    private bool dirty;

    internal static bool CanInspect(Control root, out Vector2 point, out Control? hit)
    {
        point = default;
        hit = null;
        if (!root.IsVisibleInTree() || NHoverTipSet.shouldBlockHoverTips ||
            NControllerManager.Instance?.InputType != InputType.MouseAndKeyboard ||
            !CombatManager.Instance.IsInProgress || NCombatRoom.Instance is not { } room ||
            !ActiveScreenContext.Instance.IsCurrent(room) || NTargetManager.Instance?.IsInSelection == true ||
            NPlayerHand.Instance?.InCardPlay == true) return false;
        var viewport = root.GetViewport();
        point = viewport.GetMousePosition();
        hit = viewport.GuiGetHoveredControl();
        return viewport.GetVisibleRect().HasPoint(point);
    }

    // Combat artwork and the transparent apron of the top bar may receive the physical
    // mouse event. Popups, buttons and unrelated UI retain their own hover areas.
    internal static bool Background(Control? hit) => hit == null ||
        (hit.Name == "BgImage" && hit.GetParent() == NRun.Instance?.GlobalUi.TopBar) ||
        (NCombatRoom.Instance!.SceneContainer.IsAncestorOf(hit) && hit is not NPower &&
            hit.GetParent() is not NCreature && hit is not BaseButton);

    internal static Rect2 Bounds(Control control) =>
        control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, control.Size);

    private void Changed(CombatState _) => dirty = true;

    internal void Clear()
    {
        if (creature == null) return;
        CombatManager.Instance.StateTracker.CombatStateChanged -= Changed;
        NHoverTipSet.Remove(owner);
        creature = null;
        power = null;
        shown = null;
    }

    internal void Show(PowerHit target)
    {
        var who = target.Creature;
        var single = target.Power;
        if (!who.IsAlive || who.CombatState == null ||
            (single != null && (!single.IsVisible || !who.Powers.Contains(single))))
        {
            Clear();
            return;
        }
        if (creature != who || power != single || dirty ||
            (shown != null && (!GodotObject.IsInstanceValid(shown) || shown.IsQueuedForDeletion())))
        {
            Clear();
            creature = who;
            power = single;
            dirty = false;
            CombatManager.Instance.StateTracker.CombatStateChanged += Changed;
            // Use the actual power instance, including its localized dynamic numbers and keywords.
            var tips = (single != null ? single.HoverTips :
                who.Powers.Where(p => p.IsVisible).SelectMany(p => p.HoverTips)).ToArray();
            if (tips.Length == 0) return;
            shown = NHoverTipSet.CreateAndShow(owner, tips);
            anchor = default;
        }
        if (shown == null || anchor == target.Anchor) return;
        anchor = target.Anchor;
        Align(shown, anchor);
    }

    internal static void Align(NHoverTipSet set, Rect2 rect)
    {
        var side = rect.GetCenter().X < set.GetViewportRect().Size.X / 2
            ? HoverTipAlignment.Right : HoverTipAlignment.Left;
        set.SetAlignment(rect.Grow(12), side);
    }
}
