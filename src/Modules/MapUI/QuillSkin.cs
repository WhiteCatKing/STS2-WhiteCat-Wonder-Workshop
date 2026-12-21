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
            // Bend the two sides of the pinch towards the opening. Keep the
            // thumb pad on the shaft and curl the base back towards the palm.
            float side = 66. + .86*max(0.,p.y-138.);
            float thumb = (1.-smoothstep(side,side+14.,p.x))*smoothstep(35.,76.,p.y)
                        * (1.-smoothstep(170.,242.,p.y));
            vec2 v = p-vec2(43.,148.);
            vec2 d = thumb*(turn(v,.044*angles.w)-v + vec2(4.,-3.)*angles.w);
            float rim = zone(p,vec2(111.,181.),vec2(81.,51.))*smoothstep(150.,178.,p.y);
            d += vec2(.8,-6.2)*rim*angles.w;

            // Rotate the index from its knuckle and fold the distal joint in.
            float index = smoothstep(36.,94.,p.x)*(1.-smoothstep(146.,207.,p.x))
                        * (1.-smoothstep(67.,86.,p.y));
            v = p-vec2(174.,62.);
            d += index*(turn(v,-.049*fingers.x)-v);
            v = p-vec2(124.,39.);
            d += index*zone(p,vec2(81.,66.),vec2(59.,47.))*(turn(v,-.033*fingers.x)-v);

            float middle = zone(p, vec2(83.,95.), vec2(36.,28.));
            float ring = zone(p, vec2(108.,121.), vec2(42.,41.));
            float little = zone(p, vec2(137.,149.), vec2(41.,39.));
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
            if (p.y < 243. && p.x < 217.) p = flex(p);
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
                if (rest_xy.y > 655.) {
                    // Flatten the repeated shading in the forearm extension to
                    // the original mauve swatch (#af8694). Keep ink and soft edges.
                    vec3 base = texture(TEXTURE, UV).rgb;
                    vec3 mauve = texelFetch(TEXTURE,ivec2(620,855),0).rgb;
                    float band = 1.-smoothstep(.055,.125,distance(base,mauve));
                    float amount = band*smoothstep(655.,760.,rest_xy.y);
                    COLOR.rgb *= mix(vec3(1.),mauve/max(base,vec3(.001)),amount);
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
