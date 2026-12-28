using Godot;
using MegaCrit.Sts2.Core.Nodes.HoverTips;

namespace OppressiveCombatUI.Modules.MapUI;

// History cards belong to the game's hover host, not to the map's drawing surface.
// Lift just that card. Never reparent it or change focus, position or hit testing.
internal sealed class HistoryLayer
{
    internal const int Hands = 100;
    private const int Above = Hands + 1;
    private NMapPointHistoryHoverTip? card;
    private CanvasItem? parent;
    private int oldZ;
    private bool relative, owned;

    internal void Update(Node? host)
    {
        if (GodotObject.IsInstanceValid(card) && card!.IsVisibleInTree() && !card.IsQueuedForDeletion() &&
            card.GetParent() == parent && host != null && host.IsAncestorOf(card)) return;
        Restore();
        if (!GodotObject.IsInstanceValid(host)) return;
        for (int i = host!.GetChildCount() - 1; i >= 0; i--)
        {
            if (host.GetChild(i) is not NHoverTipSet set || set.IsQueuedForDeletion() || !set.IsVisibleInTree()) continue;
            for (int j = 0; j < set.GetChildCount(); j++)
            {
                if (set.GetChild(j) is not Container row) continue;
                for (int k = 0; k < row.GetChildCount(); k++)
                {
                    if (row.GetChild(k) is not NMapPointHistoryHoverTip tip || !tip.IsVisibleInTree()) continue;
                    card = tip;
                    parent = row;
                    oldZ = tip.ZIndex;
                    relative = tip.ZAsRelative;
                    if (oldZ != 0 || !relative) return; // Other mods may already manage this card.
                    tip.ZAsRelative = false;
                    tip.ZIndex = Above;
                    owned = true;
                    return;
                }
            }
        }
    }

    internal void Restore()
    {
        if (owned && GodotObject.IsInstanceValid(card) && card!.GetParent() == parent &&
            card.ZIndex == Above && !card.ZAsRelative)
        {
            card.ZIndex = oldZ;
            card.ZAsRelative = relative;
        }
        card = null;
        parent = null;
        owned = false;
    }
}
