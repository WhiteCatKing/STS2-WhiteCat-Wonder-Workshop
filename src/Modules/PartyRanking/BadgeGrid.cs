using Godot;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal static class BadgeGrid
{
    internal const int Columns = 10, Cell = 34;

    internal static Vector2 Origin(int i) => new(11 + i % Columns * Cell, 4 + i / Columns * Cell);

    // The drawer slides under a stationary clip. Reject the part already clipped
    // and the empty cells in the last row, including during a rank change.
    internal static int Hit(Vector2 local, float visible, float offset, int count)
    {
        if (visible < 1 || local.Y < 0 || local.Y >= visible) return -1;
        local.Y -= offset;
        var p = local - Origin(0);
        if (p.X < 0 || p.Y < 0 || p.X >= Columns * Cell) return -1;
        int index = (int)(p.Y / Cell) * Columns + (int)(p.X / Cell);
        return index < count && new Rect2(Origin(index), new(33, 31)).HasPoint(local) ? index : -1;
    }
}
