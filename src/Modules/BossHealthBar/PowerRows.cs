using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Keep the game's actual power icons, counters, hover events and animations.</summary>
internal sealed class PowerRows(NPowerContainer container)
{
    private readonly Vector2 scale = container.Scale;
    private readonly List<(NPower Icon, Vector2 Size)> icons = [];
    private bool hidden;
    private const float Gap = 3;

    public void Mount() => container.Scale = scale * 1.12f;

    // Returns the bottom of the last occupied line in the bar's coordinate system.
    public float Layout(Control view, Rect2 bar, bool alive)
    {
        float bottom = bar.End.Y;
        if (!GodotObject.IsInstanceValid(container) || !container.IsInsideTree()) return bottom;
        if (!alive)
        {
            if (container.Visible) { container.Hide(); hidden = true; }
            return bottom;
        }
        if (hidden) { container.Show(); hidden = false; }
        if (!container.IsVisibleInTree() || container.GetChildCount() == 0) return bottom;

        var relative = view.GetGlobalTransformWithCanvas().AffineInverse() * container.GetGlobalTransformWithCanvas();
        if (Math.Abs(relative.Determinant()) < .0001f) return bottom;
        var inverse = relative.AffineInverse();
        icons.Clear();
        for (int i = 0; i < container.GetChildCount(); ++i)
            if (container.GetChild(i) is NPower icon && icon.Visible && !icon.IsQueuedForDeletion())
                icons.Add((icon, icon.Size * icon.Scale.Abs() * relative.Scale.Abs()));

        float available = bar.Size.X - 2 * Gap;
        for (int first = 0; first < icons.Count;)
        {
            float width = 0, height = 0;
            int end = first;
            while (end < icons.Count)
            {
                var size = icons[end].Size;
                float next = width + (end == first ? 0 : Gap) + size.X;
                if (next > available && end > first) break;
                width = next;
                height = Math.Max(height, size.Y);
                end++;
            }
            float x = bar.GetCenter().X - width / 2;
            float y = bottom + (first == 0 ? 7 : 5);
            for (int i = first; i < end; ++i)
            {
                var (icon, size) = icons[i];
                var pos = inverse * new Vector2(x, y);
                if (!icon.Position.IsEqualApprox(pos)) icon.Position = pos;
                x += size.X + Gap;
            }
            bottom = y + height;
            first = end;
        }
        icons.Clear();
        return bottom;
    }

    public void Restore()
    {
        if (!GodotObject.IsInstanceValid(container) || container.IsQueuedForDeletion()) return;
        container.Scale = scale;
        if (hidden) container.Show();
        if (container.IsInsideTree()) container.Call(NPowerContainer.MethodName.UpdatePositions);
    }
}
