namespace OppressiveCombatUI.Core;

// Per UI session. Only layout information crosses the module boundary.
internal sealed class CombatHudLayers
{
    internal const int UpperBar = -7;
    internal const int Recessed = UpperBar - 2;
    internal Godot.Rect2 RankingBounds { get; set; }
    internal bool UpperBandOccupied { get; set; }
}
