using Godot;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal readonly record struct RowPose(Vector2 Position, Vector2 Scale, Vector2 IconPosition, Vector2 IconScale)
{
    internal static RowPose Read(Control body, Control icon) =>
        new(body.Position, body.Scale, icon.Position, icon.Scale);

    internal bool Matches(RowPose other) => Position.IsEqualApprox(other.Position)
        && Scale.IsEqualApprox(other.Scale) && IconPosition.IsEqualApprox(other.IconPosition)
        && IconScale.IsEqualApprox(other.IconScale);
}

// Keep the original baseline across a handoff. A layout may restore either the
// vanilla value or its own snapshot, independently for each transformed property.
internal readonly record struct RowHandoff(RowPose Original, RowPose Applied)
{
    internal bool Released(RowPose current)
    {
        static bool Known(Vector2 value, Vector2 original, Vector2 applied) =>
            value.IsEqualApprox(original) || value.IsEqualApprox(applied);
        return Known(current.Position, Original.Position, Applied.Position)
            && Known(current.Scale, Original.Scale, Applied.Scale)
            && Known(current.IconPosition, Original.IconPosition, Applied.IconPosition)
            && Known(current.IconScale, Original.IconScale, Applied.IconScale);
    }
}
