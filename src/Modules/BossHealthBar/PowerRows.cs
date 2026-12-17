using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Use the game's actual power nodes, including their counters, UI events and animations.</summary>
internal sealed class PowerRows(NPowerContainer container)
{
    public void Layout(Control view, Rect2 bar)
    {
        if (!GodotObject.IsInstanceValid(container) || !container.IsInsideTree()) return;
        int count = container.GetChildCount();
        if (count == 0) return;
        var transform = container.GetGlobalTransformWithCanvas().AffineInverse()
                        * view.GetGlobalTransformWithCanvas();
        float inset = bar.Size.Y / 14;
        var start = transform * new Vector2(bar.Position.X + inset, bar.End.Y + 1.8f * inset);
        var limit = (transform * new Vector2(bar.End.X - inset, bar.End.Y)).X;
        float x = start.X, y = start.Y, rowHeight = 0;
        for (int i = 0; i < count; i++)
        {
            if (container.GetChild(i) is not NPower icon || !icon.Visible || icon.IsQueuedForDeletion())
                continue;
            var size = icon.Size * icon.Scale.Abs();
            if (x > start.X && x + size.X > limit)
            {
                x = start.X;
                y += rowHeight + 4;
                rowHeight = 0;
            }
            var pos = new Vector2(x, y);
            if (!icon.Position.IsEqualApprox(pos)) icon.Position = pos;
            x += size.X + 2;
            rowHeight = Math.Max(rowHeight, size.Y);
        }
    }

    public void Restore()
    {
        if (GodotObject.IsInstanceValid(container) && container.IsInsideTree() && !container.IsQueuedForDeletion())
            container.Call(NPowerContainer.MethodName.UpdatePositions);
    }
}
