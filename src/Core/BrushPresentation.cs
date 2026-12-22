using Godot;

namespace OppressiveCombatUI.Core;

// Optional display capabilities for one UI session. No game-state or node ownership.
internal sealed class BrushPresentation
{
    public Func<Line2D, float>? WidthFactor { get; set; }
    public ShaderMaterial? ScreenMaterial { get; set; }
    public bool PreviewVisible { get; set; }
}
