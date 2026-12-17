using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Keep the game's actual power icons, counters, hover events and animations.</summary>
internal sealed class PowerRows(NPowerContainer container)
{
    private readonly Node parent = container.GetParent();
    private readonly Vector2 scale = container.Scale;
    private readonly List<(NPower Icon, Vector2 Size)> icons = [];
    private readonly Dictionary<NPower, Vector2> placed = [];
    private bool hidden;
    private const float Gap = 3;

    public void Mount() => container.Scale = scale * 1.12f;

    private int Columns(float cell, int count) =>
        Math.Max((count + 1) / 2, Mathf.CeilToInt(container.Size.X / Math.Max(cell, 1)));

    // Returns the bottom of the last occupied line in the bar's coordinate system.
    public float Layout(Control view, Rect2 bar, bool alive)
    {
        float bottom = bar.End.Y;
        if (!GodotObject.IsInstanceValid(container) || !container.IsInsideTree()) return bottom;
        if (container.GetParent() != parent || !container.Scale.IsEqualApprox(scale * 1.12f))
            throw new InvalidOperationException("PowerContainer layout was taken over");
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

        // The native refresh resets icons to its own grid on a power/size change.
        // A different layout written between our frames belongs to another mod.
        if (icons.Count > 0 && icons.Count == container.GetChildCount())
        {
            float cell = icons[0].Icon.Size.X;
            int columns = Columns(cell, icons.Count);
            for (int i = 0; i < icons.Count; i++)
            {
                var icon = icons[i].Icon;
                var grid = new Vector2(i % columns, i / columns) * cell;
                if (icon.Position.DistanceSquaredTo(grid) < .01f ||
                    (placed.TryGetValue(icon, out var last) && icon.Position.IsEqualApprox(last))) continue;
                throw new InvalidOperationException("Power icons have an external layout");
            }
        }
        placed.Clear();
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
                placed[icon] = pos;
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
        if (container.GetParent() != parent) return;
        if (container.Scale.IsEqualApprox(scale * 1.12f)) container.Scale = scale;
        if (hidden) container.Show();
        // Only put back icons still at our last position. A full UpdatePositions()
        // would also overwrite icons another mod moved since our last pass.
        if (placed.Count == 0 || !container.IsInsideTree()) return;
        var current = container.GetChildren().OfType<NPower>().Where(icon => !icon.IsQueuedForDeletion()).ToArray();
        if (current.Length == 0) return;
        float cell = current[0].Size.X;
        int columns = Columns(cell, current.Length);
        for (int i = 0; i < current.Length; ++i)
        {
            var icon = current[i];
            if (placed.TryGetValue(icon, out var pos) && icon.Position.IsEqualApprox(pos))
                icon.Position = new Vector2(i % columns, i / columns) * cell;
        }
        placed.Clear();
    }
}
