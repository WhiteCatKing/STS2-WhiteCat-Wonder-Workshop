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
