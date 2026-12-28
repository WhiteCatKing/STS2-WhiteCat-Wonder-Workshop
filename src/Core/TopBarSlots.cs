using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace OppressiveCombatUI.Core;

// Each launcher owns one spacer, even when the other launcher is absent.
// The original HBox retains ownership of the timer, including its hour display.
internal sealed class TopBarSlots
{
    private readonly List<Seat> seats = [];
    private Node? notifications;
    private ulong nextCheck;
    private float limit = float.PositiveInfinity;

    internal Seat Add(NTopBar bar, Control icon, int order)
    {
        var seat = new Seat(this, bar, icon, order);
        seats.Add(seat);
        return seat;
    }

    private float RightLimit(NTopBar bar, Vector2 center, ulong now)
    {
        if (now < nextCheck) return limit;
        nextCheck = now + 150;
        limit = float.PositiveInfinity;
        if (!GodotObject.IsInstanceValid(notifications) || !notifications!.IsInsideTree())
            notifications = NGame.Instance?.GetNodeOrNull<Node>("RitsuToastHost/Root");
        if (notifications == null) return limit;
        float minX = bar.GetViewport().GetVisibleRect().Size.X * .55f;
        for (int i = 0; i < notifications.GetChildCount(); i++)
        {
            if (notifications.GetChild(i) is not Control toast || !toast.IsVisibleInTree()) continue;
            var rect = toast.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, toast.Size);
            if (rect.Position.Y < center.Y + 36 && rect.End.Y > center.Y - 36 &&
                rect.Position.X > minX && rect.End.X >= center.X - 208)
                limit = Math.Min(limit, rect.Position.X - 46);
        }
        return limit;
    }

    internal sealed class Seat : IDisposable
    {
        private readonly TopBarSlots slots;
        private readonly NTopBar bar;
        private readonly Control icon, gap;
        private readonly int order;
        private float heldX;

        internal Seat(TopBarSlots slots, NTopBar bar, Control icon, int order)
        {
            (this.slots, this.bar, this.icon, this.order) = (slots, bar, icon, order);
            gap = new Control { Name = icon.Name + "_ClockGap", MouseFilter = Control.MouseFilterEnum.Ignore };
            if (bar.Timer.GetParent() is HBoxContainer row && bar.Map.GetParent() == row)
            {
                row.AddChild(gap);
                row.MoveChild(gap, bar.Timer.GetIndex() + 1);
            }
        }

        internal void Place(ulong now, bool pressed)
        {
            var map = bar.Map;
            var center = map.GetGlobalTransformWithCanvas() * (map.Size * .5f);
            var toBar = bar.GetGlobalTransformWithCanvas().AffineInverse();
            var local = toBar * center;
            var step = Math.Max(76, map.Size.X - 5);
            float right = local.X - step;
            float limit = slots.RightLimit(bar, center, now);
            if (float.IsFinite(limit)) right = Math.Min(right, (toBar * new Vector2(limit, center.Y)).X);
            int prior = 0;
            foreach (var other in slots.seats)
                if (other.bar == bar && other.order < order && GodotObject.IsInstanceValid(other.icon)) prior++;
            if (!pressed || heldX == 0) heldX = right - prior * step;
            icon.Position = (new Vector2(heldX, local.Y) - icon.PivotOffset).Round();
            icon.Visible = map.IsVisibleInTree();
            if (!gap.IsInsideTree()) return;
            float width = Mathf.Ceil((prior == 0 ? local.X - right : step) + 8);
            if (gap.CustomMinimumSize.X != width) gap.CustomMinimumSize = new(width, 0);
            bool reserve = icon.Visible && bar.Timer.IsVisibleInTree();
            if (gap.Visible != reserve) gap.Visible = reserve;
        }

        public void Dispose()
        {
            slots.seats.Remove(this);
            if (GodotObject.IsInstanceValid(gap)) { gap.Hide(); gap.QueueFree(); }
        }
    }
}
