using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Lives on one custom bar. There is no overlay on the combat room or native bars.</summary>
internal sealed class SelectionHalo(NSelectionReticle reticle) : IDisposable
{
    private readonly ColorRect surface = new()
    {
        Name = "SelectionHalo",
        Visible = false,
        ZIndex = 1,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly Shader shader = new();
    private readonly ShaderMaterial material = new();
    private Rect2 previous;
    private ulong started;

    public void Mount(Control bar)
    {
        shader.Code = Source;
        material.Shader = shader;
        surface.Material = material;
        bar.AddChild(surface);
    }

    public void Update(Rect2 bounds, bool alive)
    {
        if (!alive || !GodotObject.IsInstanceValid(reticle) || !reticle.IsSelected)
        {
            if (surface.Visible) surface.Hide();
            return;
        }

        // Work in a constant 84-unit bar height. Padding reserves space for the outer glow.
        if (previous != bounds)
        {
            previous = bounds;
            float unit = bounds.Size.Y / 84f;
            Rect2 area = bounds.Grow(36 * unit);
            surface.Position = area.Position;
            surface.Size = area.Size;
            material.SetShaderParameter("area_size", area.Size / unit);
        }
        var now = Time.GetTicksUsec();
        if (!surface.Visible)
        {
            started = now;
            surface.Show();
        }
        material.SetShaderParameter("elapsed", (now - started) / 1000000f);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(surface))
        {
            surface.Hide();
            surface.Material = null;
            surface.QueueFree();
        }
        material.Dispose();
        shader.Dispose();
    }

    private const string Source = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec2 area_size;
        uniform float elapsed;
        const float radius = 21.0;

        float hash(float x) {
            return fract(sin(x * 43.891 + 91.73) * 5231.47);
        }

        // Tangential and normal coordinates keep motion continuous around all four arcs.
        vec2 contour(vec2 p) {
            vec2 straight = 0.5 * area_size - vec2(36.0 + radius);
            vec2 q = abs(p) - straight;
            float dist = length(max(q, vec2(0.0))) + min(max(q.x,q.y),0.0) - radius;
            float quarter = straight.x + straight.y + radius * PI * 0.5;
            float arc = min(abs(p.x), straight.x) + max(-q.y, 0.0);
            arc += radius * atan(max(q.x, 0.0), max(q.y, 0.0001));
            if (p.y > 0.0) arc = 2.0 * quarter - arc;
            if (p.x < 0.0) arc = 4.0 * quarter - arc;
            return vec2(arc / (4.0 * quarter), dist);
        }

        // Sparks drift away from the rim. Seeds and motion never touch combat RNG.
        float sparks(float s, float d, float t, float cells, float seed) {
            float slot = s * cells;
            float k = floor(slot) + seed;
            float rnd = hash(k);
            float age = fract(t * (0.92 + 0.85 * rnd) + hash(k+7.0));
            float x = (fract(slot) - 0.29 - 0.42*age - 0.15*sin(5.0*age+k)) * 4200.0 / cells;
            float y = d - 3.0 - (9.0 + 19.0*hash(k+2.0)) * age;
            vec2 v = abs(vec2(x,y)) / (0.8 + rnd);
            float ember = exp(-1.5 * length(v));
            float star = exp(-0.5*v.x - 3.2*v.y) + exp(-3.0*v.x - 0.38*v.y);
            return smoothstep(0.0,0.23,age) * (1.0-smoothstep(0.3,1.0,age))
                   * (ember * 2.1 + star * step(0.72,rnd));
        }

        void fragment() {
            vec2 p = (UV - vec2(0.5)) * area_size;
            vec2 sd = contour(p);
            float d = sd.y;
            if (d < -10.0 || d > 34.0) discard;
            float s = sd.x;
            float t = elapsed;
            float onset = exp(-9.0*t);
            float wave = sin(TAU*(s*11.0 - 1.38*t) + 0.68*sin(TAU*(s*5.0 - 0.51*t)));
            float fine = sin(TAU*(s*19.0 + 0.92*t) + 0.97*wave);
            float tide = 0.5 + 0.5*sin(TAU*(s*7.0 - 0.83*t) + fine*0.55);
            float center = 0.75*wave + 0.33*fine + 1.9*onset;
            float width = 2.85 + 0.88*tide + 0.35*fine;
            float da = abs(d-center);
            float aa = clamp(fwidth(d), 0.75, 2.4);
            float rim = 1.0 - smoothstep(width-aa*0.6,width+aa*0.6,da);

            // A pair of narrow, crossing strands outside the molten band.
            float gold = abs(d - (4.7 + wave*2.8 + 1.3*fine));
            float silk = abs(d - (5.7 - 2.9*wave + 0.85*fine));
            float strands = exp(-gold*1.25)*(0.60+0.47*tide)
                          + exp(-silk*1.65)*(0.68-0.29*fine);

            // Four light crests with long trailing tails and short, star-like cores.
            float travel = fract(s*4.0 - t*0.81 + 0.31) - 0.5;
            float tail = exp(-abs(travel) * (travel > 0.0 ? 52.0 : 7.5));
            float core = exp(-abs(travel)*136.0);
            float flare = core * exp(-abs(d-center)*0.125);
            float filament = exp(-abs(d-center-1.55*fine)*1.2);
            float glow = exp(-da*0.146) * (0.52+0.34*tide+0.56*tail+0.31*onset);
            float dust = 0.0;
            if (d > 1.0) {
                dust = sparks(s,d,t,61.0,11.0) + sparks(s,d,t,39.0,95.0);
            }
            float heat = clamp(0.35+0.33*tide+0.30*tail+0.16*wave+0.19*onset,0.0,1.0);
            vec3 band = mix(vec3(1.0,0.41,0.018), vec3(1.0,0.92,0.31), heat);
            band = mix(band, vec3(1.0,1.0,0.87), clamp(0.84*filament+tail*0.79+onset*0.6,0.0,1.0));
            float sheen = clamp(strands+flare*1.6+dust,0.0,1.0);
            vec3 light = mix(vec3(1.0,0.52,0.045), vec3(1.0,0.93,0.43), sheen);
            vec3 color = mix(light, band, rim);
            color = mix(color, vec3(1.0,1.0,0.90), clamp(flare*1.8+dust*0.59,0.0,1.0));
            float alpha = clamp(rim+glow+strands*0.95+flare+dust,0.0,1.0);
            alpha *= smoothstep(-10.0,-4.0,d) * (1.0-smoothstep(27.0,34.0,d));
            COLOR = vec4(color,alpha);
        }
        """;
}
