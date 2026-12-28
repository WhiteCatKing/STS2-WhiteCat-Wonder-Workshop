using Godot;
using OppressiveCombatUI.Modules.PartyRanking;

var original = new RowPose(new(0, 68), Vector2.One, new(9, 11), new(.75f, .75f));
var applied = new RowPose(new(4, -27.73f), new(1.07f, 1.07f), new(4, 9), new(.8f, .8f));
var handoff = new RowHandoff(original, applied);
int accepted = 0, rejected = 0;

for (int i = 0; i < 81; i++)
{
    // Each property is independently restored to vanilla, restored to our last
    // snapshot, or still held by the other layout.
    Vector2 Pick(int divisor, Vector2 before, Vector2 after) => (i / divisor % 3) switch
    {
        0 => before,
        1 => after,
        _ => after + new Vector2(.2f, 0)
    };
    var current = new RowPose(Pick(1, original.Position, applied.Position),
        Pick(3, original.Scale, applied.Scale), Pick(9, original.IconPosition, applied.IconPosition),
        Pick(27, original.IconScale, applied.IconScale));
    bool expected = i % 3 != 2 && i / 3 % 3 != 2 && i / 9 % 3 != 2 && i / 27 != 2;
    if (handoff.Released(current) != expected || applied.Matches(current) != (current == applied))
        throw new Exception($"Unexpected ownership for case {i}");
    if (expected) accepted++;
    else rejected++;
}

var rounded = applied with { Position = new(applied.Position.X, MathF.BitIncrement(applied.Position.Y)) };
if (!applied.Matches(rounded) || !handoff.Released(rounded))
    throw new Exception("Rounding noise triggered a handoff");
var mixed = applied with { Position = new(original.Position.X, applied.Position.Y) };
if (handoff.Released(mixed)) throw new Exception("Partially moved row was claimed");

Console.WriteLine($"PartyRanking OK, {accepted} restored, {rejected} still in use, rounding and partial movement.");

int checks = 0;
foreach (float scale in new[] { 0.75f, 1f, 1.07f, 1.14f })
foreach (int count in new[] { 1, 9, 10, 11, 13, 20, 24 })
{
    var transform = new Transform2D(0, new Vector2(scale, scale), 0, new Vector2(16, 172));
    int full = 6 + 34 * ((count + 9) / 10);
    foreach (int visible in new[] { 0, 1, 14, full - 8, full })
    for (int index = 0; index < count + 3; ++index)
    {
        var center = new Vector2(26 + index % 10 * 34, 19 + index / 10 * 34 + visible - full);
        var local = transform.AffineInverse() * (transform * center);
        int expected = center.Y >= 0 && center.Y < visible && index < count ? index : -1;
        if (BadgeGrid.Hit(local, visible, visible - full, count) != expected)
            throw new Exception($"Badge {index}, visible={visible}, scale={scale}");
        checks++;
    }
}
foreach (var outside in new[] { new Vector2(6,10), new Vector2(44,5), new Vector2(352,8), new Vector2(20,36) })
    if (BadgeGrid.Hit(outside, 74, 0, 20) != -1) throw new Exception("Gap hit");
Console.WriteLine($"BadgeGrid OK: {checks} transformed cells and 4 gaps");
