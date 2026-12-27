using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Use native tints and numeric bounds. Only extension overlays need the offscreen canvas.</summary>
internal sealed class ForegroundPalette : IDisposable
{
    private readonly SubViewport swatch = new()
    {
        Name = "BossForegroundPalette",
        Size = new Vector2I(4096, 16),
        World2D = new World2D(),
        Disable3D = true,
        TransparentBg = true,
        GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
    };
    private readonly Shader shader = new();
    private readonly ShaderMaterial material = new();
    private Control? container, foreground;
    private readonly Dictionary<Control, uint> layers = [];
    private Control life = null!, poison = null!, doom = null!;
    private NHealthBar nativeBar = null!;
    private float start, end;
    private (int Left, int Width, HealthSegments Edges, Color Life, Color Poison, Color Doom)? previous;
    private bool routed;
    private bool previouslyRouted;

    public bool Intact
    {
        get
        {
            if (!GodotObject.IsInstanceValid(foreground) || foreground.IsQueuedForDeletion()) return false;
            foreach (var part in layers.Keys)
                if (!GodotObject.IsInstanceValid(part) || part.IsQueuedForDeletion()) return false;
            return true;
        }
    }

    public static bool Ready(NHealthBar native)
    {
        var container = native.HpBarContainer;
        var front = native.GetNodeOrNull<Control>("%HpForegroundContainer");
        if (!GodotObject.IsInstanceValid(container) || container.IsQueuedForDeletion() ||
            !container.Visible || container.VisibilityLayer == 0 || front == null || !front.Visible ||
            front.GetParent() != container || front.VisibilityLayer == 0 || !front.IsInsideTree()) return false;
        foreach (var path in Required)
            if (native.GetNodeOrNull<Control>(path) is not { } part || part.IsQueuedForDeletion()) return false;
        return native.GetNodeOrNull<Label>("%HpLabel") != null;
    }

    private static readonly string[] Required =
        ["%HpForeground", "%PoisonForeground", "%DoomForeground", "%HpMiddleground", "%BlockContainer"];

    public void Mount(Control view, NHealthBar native)
    {
        nativeBar = native;
        life = native.GetNode<Control>("%HpForeground");
        poison = native.GetNode<Control>("%PoisonForeground");
        doom = native.GetNode<Control>("%DoomForeground");
        container = native.HpBarContainer;
        foreground = native.GetNode<Control>("%HpForegroundContainer");
        var delayed = native.GetNode<Control>("%HpMiddleground");
        view.AddChild(swatch);
        shader.Code = PaletteShader;
        material.Shader = shader;
        material.SetShaderParameter("palette", swatch.GetTexture());
        view.Material = material;
        UpdateTransform();
        foreground.ItemRectChanged += UpdateTransform;

        // Exclude native padding and corners from the extension pass without
        // changing node paths, layout, mod hooks, or the game's Visible flags.
        foreach (Control part in new[] { container, delayed, life, poison, doom })
            layers.Add(part, part.VisibilityLayer);
    }

    public bool TryRoute()
    {
        if (container == null || foreground == null || !foreground.IsInsideTree() ||
            foreground.GetParent() != container || !container.Visible || !foreground.Visible ||
            foreground.VisibilityLayer == 0) return false;
        // A temporary overlay can restore a snapshot taken while the native fill
        // was already routed. Accept that snapshot as well as the original layers.
        foreach (var (part, original) in layers)
        {
            uint current = part.VisibilityLayer;
            if (routed ? current != 0 : current != original && !(previouslyRouted && current == 0)) return false;
        }
        if (routed) return true;
        foreach (var part in layers.Keys) part.VisibilityLayer = 0;
        previouslyRouted = routed = true;
        RenderingServer.CanvasItemSetParent(foreground.GetCanvasItem(), swatch.World2D.Canvas);
        return true;
    }

    private void UpdateTransform()
    {
        if (foreground == null || foreground.Size.X <= 0 || foreground.Size.Y <= 0) return;
        var scale = (Vector2)swatch.Size / foreground.Size;
        swatch.CanvasTransform = Transform2D.Identity.Scaled(scale) * foreground.GetTransform().AffineInverse();
    }

    public void SetRange(float left, float width)
    {
        start = left;
        end = left + width;
    }

    public void Refresh(Control view, Creature enemy)
    {
        // The native fill nodes may exit separately. Layout still checks for live UI conflicts.
        static bool Ready(Control part) => GodotObject.IsInstanceValid(part) &&
            part.IsInsideTree() && !part.IsQueuedForDeletion();
        if (end <= start || !Ready(life) || !Ready(poison) || !Ready(doom)) return;
        // Canvas coordinates can be 1920 wide even on a 2560-pixel target.
        // Snap both outside edges first, then split that exact raster span.
        var output = view.GetViewport().GetFinalTransform() * view.GetGlobalTransformWithCanvas();
        int Pixel(float x) => Mathf.RoundToInt(output.Origin.X + x * output.X.X);
        int left = Pixel(start);
        int pixelWidth = Math.Max(1, Pixel(end) - left);
        int damage = poison.Visible ? Module.PoisonPreview(nativeBar) ?? enemy.GetPowerAmount<PoisonPower>() : 0;
        int amount = doom.Visible ? enemy.GetPowerAmount<DoomPower>() : 0;
        var edges = HealthSegments.Measure(pixelWidth, enemy.MaxHp, enemy.CurrentHp, damage, amount);
        static Color Tint(Control part) => part.SelfModulate * part.Modulate;
        var state = (left, pixelWidth, edges, Life: Tint(life), Poison: Tint(poison), Doom: Tint(doom));
        if (previous == state) return;
        previous = state;
        material.SetShaderParameter("bar", new Vector2(left, pixelWidth));
        material.SetShaderParameter("edges", new Vector3(edges.DoomEnd, edges.PoisonStart, edges.HpEnd));
        material.SetShaderParameter("life_tint", state.Life);
        material.SetShaderParameter("poison_tint", state.Poison);
        material.SetShaderParameter("doom_tint", state.Doom);
    }

    public void Release()
    {
        if (!routed) return;
        routed = false;
        if (GodotObject.IsInstanceValid(foreground) && GodotObject.IsInstanceValid(container) &&
            foreground.IsInsideTree() && foreground.GetParent() == container)
            RenderingServer.CanvasItemSetParent(foreground.GetCanvasItem(), container.GetCanvasItem());
        foreach (var (item, layer) in layers)
            if (GodotObject.IsInstanceValid(item) && item.VisibilityLayer == 0) item.VisibilityLayer = layer;
    }

    public void Dispose()
    {
        Release();
        if (GodotObject.IsInstanceValid(foreground)) foreground.ItemRectChanged -= UpdateTransform;
        layers.Clear();
        if (GodotObject.IsInstanceValid(swatch)) swatch.QueueFree();
        material.Dispose();
        shader.Dispose();
    }

    private const string PaletteShader = """
        shader_type canvas_item;
        uniform sampler2D palette : filter_nearest, repeat_disable;
        uniform vec2 bar;
        uniform vec3 edges;
        uniform vec4 life_tint;
        uniform vec4 poison_tint;
        uniform vec4 doom_tint;
        void fragment() {
            // Only the fill and cap sprites are 1 x 10. Preserve the frame,
            // hit flash and falling blocks without any recoloring.
            if (TEXTURE_PIXEL_SIZE.x > 0.99 && abs(TEXTURE_PIXEL_SIZE.y - 0.1) < 0.001) {
                // Resolve the supplied ten shading bands at output resolution.
                // Keep the original cap alpha and never interpolate across HP boundaries.
                float offset = fract(UV.y * 10.0) - 0.5;
                float next_y = clamp(UV.y + sign(offset) * 0.1, 0.05, 0.95);
                vec4 neighbor = texture(TEXTURE, vec2(0.5, next_y));
                COLOR.rgb = mix(COLOR.rgb, neighbor.rgb, abs(offset) * neighbor.a);
                float x = FRAGCOORD.x - bar.x;
                vec3 source = x < edges.x ? doom_tint.rgb
                    : (x < edges.y ? life_tint.rgb : poison_tint.rgb);
                // The native mask may output black for empty pixels. A single
                // nearest sample keeps extension edges sharp and allows overcap.
                vec4 overlay = texture(palette, vec2(x / bar.y, 0.5));
                bool extra = overlay.a >= 0.5 && length(overlay.rgb) > 0.045;
                if (extra) source = overlay.rgb / overlay.a;
                if (edges.z <= 0.0 || (x >= edges.z && !extra)) {
                    COLOR.a = 0.0;
                } else if (distance(source, vec3(241.,55.,62.) / 255.) > 0.005) {
                    float value = COLOR.r / 0.828;
                    float gleam = max(0.0, COLOR.g - COLOR.b);
                    COLOR.rgb = clamp(mix(source * value, vec3(1.0), gleam * 0.62), 0.0, 1.0);
                }
            }
        }
        """;
}
