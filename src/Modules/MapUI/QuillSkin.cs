namespace OppressiveCombatUI.Modules.MapUI;

internal static class QuillSkin
{
    internal const string Code = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform bool foreground = false;
        uniform sampler2D silhouette : filter_linear, repeat_disable;
        uniform vec4 angles;
        uniform vec4 fingers;
        varying vec2 at_pen;
        varying vec2 rest_xy;

        vec2 turn(vec2 v, float angle) {
            float c = cos(angle), s = sin(angle);
            return vec2(c*v.x - s*v.y, s*v.x + c*v.y);
        }
        float zone(vec2 p, vec2 pivot, vec2 size) {
            return 1.0 - smoothstep(0.20, 1.0, length((p-pivot)/size));
        }

        // Each digit rotates around its own knuckle. The thumb patch uses the
        // same vertices and weights as the underlying hand to keep the seam closed.
        vec2 flex(vec2 p) {
            float contact = angles.w;
            float thumb = zone(p, vec2(40.,92.), vec2(46.,88.));
            float index = zone(p, vec2(101.,43.), vec2(90.,59.));
            float middle = zone(p, vec2(83.,95.), vec2(36.,28.));
            float ring = zone(p, vec2(108.,121.), vec2(42.,41.));
            float little = zone(p, vec2(137.,149.), vec2(41.,39.));
            vec2 d = vec2(0.);
            vec2 v = p-vec2(39.,165.);
            d += thumb*(turn(v, .037*contact)-v + vec2(-.5,-6.8)*contact);
            v = p-vec2(174.,68.);
            d += index*(turn(v,-.067*fingers.x)-v);
            d += vec2(1.6,2.6)*zone(p, vec2(11.,87.), vec2(13.,24.))*fingers.x;
            v = p-vec2(131.,71.);
            d += middle*(turn(v,.093*fingers.y)-v);
            v = p-vec2(154.,89.);
            d += ring*(turn(v,.098*fingers.z)-v);
            v = p-vec2(174.,114.);
            d += little*(turn(v,.132*fingers.w)-v);
            return p+d;
        }

        void vertex() {
            vec2 p = VERTEX - vec2(40.4,-68.55);
            rest_xy = p;
            if (p.y < 205. && p.x < 217.) p = flex(p);
            vec2 grip = turn(vec2(80.4,14.45), angles.x);
            vec2 wrist = grip + turn(vec2(248.,259.), angles.y);
            vec2 v = p - vec2(288.,342.);
            float weight = smoothstep(-85.,85.,v.y+.46*v.x);
            VERTEX = wrist + mix(turn(v,angles.y), turn(v,angles.z), weight);
            at_pen = turn(VERTEX,-angles.x);
        }

        // Pen-space alpha with a soft penumbra. Only covered skin pixels receive
        // shadow, including through the individual openings in the gears.
        float coverage(vec2 p, float radius) {
            vec2 pixel = 1.0 / vec2(textureSize(silhouette,0));
            vec2 uv = (p + vec2(7.6,16.55)) * pixel;
            vec2 step_uv = pixel * radius;
            float sum = 0.;
            vec2 ray = vec2(.83, .558);
            for(int i=0; i<16; ++i) {
                float t = (float(i)+.5)/16.;
                sum += texture(silhouette,uv+ray*step_uv*sqrt(t)*1.45).a*(1.0-t);
                ray = mat2(vec2(-.73737,.67549),vec2(-.67549,-.73737))*ray;
            }
            return sum/8.;
        }
        void fragment() {
            if (!foreground && COLOR.a > .001) {
                if (rest_xy.y < 235. && rest_xy.x < 355.) {
                    // Fixed world light. Separation grows towards the feather,
                    // then narrows as the grip tightens.
                    float h = smoothstep(76.,348.,at_pen.x);
                    float gap = (4.5+15.*h-angles.x*14.*h)*(1.-.27*angles.w);
                    vec2 light = turn(vec2(.46,1.),-angles.x);
                    float cast = coverage(at_pen-light*gap,1.1+gap*.15);
                    float near_tip = coverage(at_pen-light*(gap*.43), 1.25+gap*.095);
                    float front = (1.-smoothstep(61.,73.,rest_xy.x))*(1.-smoothstep(115.,147.,rest_xy.y));
                    float opacity = (.42*cast + .09*near_tip)*(1.-front);
                    COLOR.rgb *= mix(vec3(1.),vec3(.51,.25,.44),opacity);
                }
                if (rest_xy.y > 923.) {
                    // Delicate fold where the forearm meets the upper arm.
                    vec2 q = rest_xy - vec2(455.,985.);
                    float line = q.y + .65*q.x - .0035*q.x*q.x;
                    float edge = (1.-smoothstep(0.,82.,q.x))*smoothstep(-18.,2.,q.x);
                    float fold = (1.-smoothstep(.2,2.2,abs(line)))*.45
                               + (1.-smoothstep(0.,20.,abs(line-5.)))*.23;
                    COLOR.rgb *= mix(vec3(1.),vec3(.59,.29,.44),edge*fold);
                }
            }
        }
        """;
}
