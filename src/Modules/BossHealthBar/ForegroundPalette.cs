using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Sample the game's composed foreground without reading pixels back to the CPU.</summary>
internal sealed class ForegroundPalette : IDisposable
{
    private readonly SubViewport swatch = new()
    {
        Name = "BossForegroundPalette",
        Size = new Vector2I(2048, 16),
        World2D = new World2D(),
        Disable3D = true,
        TransparentBg = true,
        GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
    };
    private readonly Shader shader = new();
    private readonly ShaderMaterial material = new();
    private Control? container, foreground, delayed;
    private uint containerLayer, delayedLayer;
    private bool routed;
    public bool TakenOver => routed && GodotObject.IsInstanceValid(container) &&
        (container.VisibilityLayer != 0 || !container.Visible ||
         (GodotObject.IsInstanceValid(delayed) && delayed.VisibilityLayer != 0) ||
         (GodotObject.IsInstanceValid(foreground) &&
          (foreground.GetParent() != container || !foreground.Visible)));

    public void Mount(Control view, NHealthBar native)
    {
        container = native.HpBarContainer;
        foreground = native.GetNode<Control>("%HpForegroundContainer");
        delayed = native.GetNode<Control>("%HpMiddleground");
        if (foreground.GetParent() != container || !foreground.IsInsideTree() ||
            !container.Visible || !foreground.Visible || container.VisibilityLayer == 0 || foreground.VisibilityLayer == 0)
            throw new InvalidOperationException("Unsupported health bar hierarchy");

        view.AddChild(swatch);
        shader.Code = PaletteShader;
        material.Shader = shader;
        material.SetShaderParameter("palette", swatch.GetTexture());
        view.Material = material;
        UpdateTransform();
        foreground.ItemRectChanged += UpdateTransform;

        // Only the rendering parent changes. Scene paths, anchors, game callbacks and
        // injected children all stay on the original nodes. Keep block and hitbox intact.
        containerLayer = container.VisibilityLayer;
        delayedLayer = delayed.VisibilityLayer;
        routed = true;
        container.VisibilityLayer = 0;
        delayed.VisibilityLayer = 0;
        RenderingServer.CanvasItemSetParent(foreground.GetCanvasItem(), swatch.World2D.Canvas);
    }

    private void UpdateTransform()
    {
        if (foreground == null || foreground.Size.X <= 0 || foreground.Size.Y <= 0) return;
        // Measure the native tip in source pixels, independent of this slot's width.
        material.SetShaderParameter("tip", Math.Min(.02f, 3f / foreground.Size.X));
        var scale = (Vector2)swatch.Size / foreground.Size;
        swatch.CanvasTransform = Transform2D.Identity.Scaled(scale) * foreground.GetTransform().AffineInverse();
    }

    public void SetRange(float start, float width, float hp)
    {
        material.SetShaderParameter("bar", new Vector3(start, width, hp));
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(foreground))
        {
            foreground.ItemRectChanged -= UpdateTransform;
            if (routed && GodotObject.IsInstanceValid(container) &&
                foreground.IsInsideTree() && foreground.GetParent() == container)
                RenderingServer.CanvasItemSetParent(foreground.GetCanvasItem(), container.GetCanvasItem());
        }
        if (routed && GodotObject.IsInstanceValid(container) && container.VisibilityLayer == 0) container.VisibilityLayer = containerLayer;
        if (routed && GodotObject.IsInstanceValid(delayed) && delayed.VisibilityLayer == 0) delayed.VisibilityLayer = delayedLayer;
        if (GodotObject.IsInstanceValid(swatch)) swatch.QueueFree();
        material.Dispose();
        shader.Dispose();
    }

    private const string PaletteShader = """
        shader_type canvas_item;
        uniform sampler2D palette : filter_nearest, repeat_disable;
        uniform vec3 bar;
        uniform float tip;
        varying float local_x;
        void vertex() {
            local_x = VERTEX.x;
        }
        vec4 read_palette(float x) {
            // Avoid the transparent tips of the native mask. Average a narrow band so
            // animated detail (e.g. Doom) doesn't turn a single texel into a tall streak.
            // Extend the nearest solid column to both caps. The HP edge can land
            // half an output pixel beyond the native tip after pixel snapping.
            float inset = min(tip, 0.25 * bar.z);
            float u = x <= bar.z || bar.z >= 1.0
                ? clamp(x, inset, bar.z - inset)
                : clamp(x, 0.0, 1.0);
            vec4 sum = vec4(0.0);
            for (int i = 5; i <= 9; i++) {
                sum += texture(palette, vec2(u, (float(i) + 0.5) / 16.0));
            }
            return sum * 0.2;
        }
        void fragment() {
            // Only the 1 x 10 fill and cap sprites use the palette. The 1 x 1 falling
            // blocks, hit flashes and nine-sliced frame keep their own colors.
            if (TEXTURE_PIXEL_SIZE.x > 0.99 && abs(TEXTURE_PIXEL_SIZE.y - 0.1) < 0.001) {
                float x = (local_x - bar.x) / max(1.0, bar.y);
                vec4 sample_color = read_palette(x);
                vec3 source = sample_color.rgb / max(sample_color.a, 0.001);
                // Exact original sprite for the unmodified native red.
                bool normal = distance(source, vec3(241.,55.,62.) / 255.) < 0.025;
                // The mask can return opaque black for empty pixels. Leave the old
                // frame visible there, while allowing forecasts beyond current HP.
                bool empty = sample_color.a < 0.25 || length(source) < 0.045;
                bool beyond = x > bar.z && bar.z < 1.0;
                if (bar.z <= 0.0 || (beyond && (normal || empty))) {
                    COLOR.a = 0.0;
                } else if (!normal && !empty) {
                    // The sprite's red channel carries its ten rows of relief.
                    // Preserve the brighter orange glint as a lighter accent.
                    float value = COLOR.r / 0.828;
                    float gleam = max(0.0, COLOR.g - COLOR.b);
                    vec3 tinted = mix(source * value, vec3(1.0), gleam * 0.62);
                    // The viewport already composited the layers. Alpha describes
                    // mask coverage. Blending it over the sprite again leaks red.
                    COLOR.rgb = clamp(tinted, 0.0, 1.0);
                }
            }
        }
        """;
}
