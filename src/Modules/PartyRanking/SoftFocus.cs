using Godot;

namespace OppressiveCombatUI.Modules.PartyRanking;

// Composite the existing subtree without reparenting the native hitbox or changing
// individual skin materials. Only the isolated group is blurred, never the scene.
internal sealed class SoftFocus(Control target)
{
    private ShaderMaterial? effect;
    private bool applied;

    internal void Set(bool enabled)
    {
        if (enabled == applied || !GodotObject.IsInstanceValid(target)) return;
        if (enabled)
        {
            if (target.Material != null || target.UseParentMaterial)
                throw new InvalidOperationException("Another UI owns the player group material.");
            effect ??= new ShaderMaterial { Shader = new Shader { Code = """
                shader_type canvas_item;
                render_mode unshaded, blend_premul_alpha;
                uniform sampler2D surface : hint_screen_texture, repeat_disable, filter_linear;
                void fragment() {
                    vec2 d = SCREEN_PIXEL_SIZE * 1.15;
                    vec4 s = textureLod(surface, SCREEN_UV, 0.0) * 0.32;
                    s += textureLod(surface, SCREEN_UV + d, 0.0) * 0.17;
                    s += textureLod(surface, SCREEN_UV - d, 0.0) * 0.17;
                    s += textureLod(surface, SCREEN_UV + vec2(d.x,-d.y), 0.0) * 0.17;
                    s += textureLod(surface, SCREEN_UV - vec2(d.x,-d.y), 0.0) * 0.17;
                    COLOR = s * 0.44;
                }
                """ } };
            target.Material = effect;
            RenderingServer.CanvasItemSetCanvasGroupMode(target.GetCanvasItem(),
                RenderingServer.CanvasGroupMode.Transparent, 6, true, 3);
        }
        else
        {
            RenderingServer.CanvasItemSetCanvasGroupMode(target.GetCanvasItem(), RenderingServer.CanvasGroupMode.Disabled);
            // fitEmpty leaves a generated white rectangle in the draw list. Remove
            // it synchronously, before the next frame can draw it without the shader.
            RenderingServer.CanvasItemClear(target.GetCanvasItem());
            target.QueueRedraw();
            if (target.Material == effect) target.Material = null;
        }
        applied = enabled;
    }
}
