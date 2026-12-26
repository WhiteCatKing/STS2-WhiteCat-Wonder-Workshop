using Godot;

namespace OppressiveCombatUI.Core;

// Optional display capabilities for one UI session. No game-state or node ownership.
internal sealed class BrushPresentation
{
    public Func<Line2D, float>? WidthFactor { get; set; }
    public ShaderMaterial? ScreenMaterial { get; set; }
    private readonly LocalOption<bool> stars = new("StarBrush", "enabled", true);
    public bool StarsEnabled { get => stars.Value; set => stars.Value = value; }
    public ShaderMaterial? ActiveMaterial => StarsEnabled ? ScreenMaterial : null;

    // The old textured pen was opaque across roughly 55% of its nominal width.
    public const float SolidWidth = .55f;
    public bool PreviewVisible { get; set; }
}
