using Godot;
using static OppressiveCombatUI.Modules.PartyRanking.BadgeGrid;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;

namespace OppressiveCombatUI.Modules.PartyRanking;

// Mirror the same visible powers as NPowerContainer. No second NPower, event subscriptions or hitboxes.
internal sealed class StatusDrawer
{
    private readonly record struct Badge(PowerModel Model, Texture2D Icon, string Count, Color Color);
    private readonly List<Badge> badges = [];
    private readonly Control clip, content;
    private readonly Font font;
    private float height, start, target, time;
    internal float Height => height;

    internal StatusDrawer(Control meter, Font font, Action<Exception> fail)
    {
        this.font = font;
        clip = new Control
        {
            Name = "StatusDrawer",
            Position = new(0, RowArt.Size.Y),
            Size = new(RowArt.Size.X, 1),
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        content = new Control { Name = "Powers", MouseFilter = Control.MouseFilterEnum.Ignore };
        meter.AddChild(clip);
        clip.AddChild(content);
        // Native rows are composited separately. Include the clip itself in the
        // group bounds even when all badge drawing is on the clipped child.
        clip.Draw += () => clip.DrawRect(new Rect2(Vector2.Zero, clip.Size), Colors.Transparent);
        content.Draw += () => { try { Paint(); } catch (Exception e) { fail(e); } };
    }

    internal void Refresh(Player player)
    {
        int index = 0;
        bool changed = false;
        foreach (var power in player.Creature.Powers)
        {
            if (!power.IsVisible || power.Icon is not { } icon) continue;
            var badge = new Badge(power, icon, power.StackType == PowerStackType.Counter ? power.DisplayAmount.ToString() : "",
                power.AmountLabelColor);
            if (index == badges.Count) { badges.Add(badge); changed = true; }
            else if (badges[index] != badge) { badges[index] = badge; changed = true; }
            index++;
        }
        if (index < badges.Count) { badges.RemoveRange(index, badges.Count - index); changed = true; }
        if (changed) content.QueueRedraw();
    }

    internal void Animate(bool open, float dt)
    {
        float next = open && badges.Count > 0 ? 6 + Cell * ((badges.Count + Columns - 1) / Columns) : 0;
        if (next != target)
        {
            start = height;
            target = next;
            time = 0;
        }
        if (height != target)
        {
            time = Math.Min(1, time + dt / .21f);
            height = Mathf.Lerp(start, target, time * time * (3 - 2 * time));
        }

        // A zero/subpixel clip can be ignored for one frame on reveal. Keep the
        // clipping control mounted at full size and slide only the sheet behind it.
        float full = 6 + Cell * ((badges.Count + Columns - 1) / Columns);
        clip.Size = new(RowArt.Size.X, full);
        content.Position = new(0, Math.Min(0, height - full));
        content.Modulate = new Color(1, 1, 1, Math.Min(1, height / 3));
    }

    internal PowerModel? IconAt(Vector2 point)
    {
        if (height < 1 || !clip.IsVisibleInTree()) return null;
        var local = clip.GetGlobalTransformWithCanvas().AffineInverse() * point;
        int index = BadgeGrid.Hit(local, height, content.Position.Y, badges.Count);
        return index < 0 ? null : badges[index].Model;
    }

    private void Paint()
    {
        if (badges.Count == 0) return;
        int lines = (badges.Count + Columns - 1) / Columns;
        content.DrawRect(new(0, 0, RowArt.Size.X, 6 + Cell * lines), new Color("0b1621ca"));
        for (int i = 0; i < badges.Count; i++)
        {
            var badge = badges[i];
            var at = Origin(i);
            content.DrawTextureRect(badge.Icon, new Rect2(at, new(29, 29)), false);
            if (badge.Count.Length == 0) continue;
            int size = badge.Count.Length > 3 ? 11 : 15;
            content.DrawStringOutline(font, at + new Vector2(-1, 29), badge.Count, HorizontalAlignment.Right, 33, size, 4, Colors.Black);
            content.DrawString(font, at + new Vector2(-1, 29), badge.Count, HorizontalAlignment.Right, 33, size, badge.Color);
        }
    }
}
