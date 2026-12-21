namespace OppressiveCombatUI.Modules.MapUI;

// One unit of travel is a tooth passing the pitch point. All wheel counts
// divide 720, so wrapping the clock also preserves asymmetric spoke details.
internal sealed class QuillGears
{
    private double travel;
    internal float Advance(double seconds)
    {
        travel = (travel + 3.6 * seconds) % 720;
        return (float)travel;
    }

    internal const string Code = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform float travel;

        const vec3 ink = vec3(.102, .055, .121);
        const vec3 gold = vec3(.985, .748, .302);
        const vec3 steel = vec3(.855, .847, .955);

        // Distance in the pen's own 632 x 154 pixel coordinates.
        float cover(float d, float aa) {
            return 1.0 - smoothstep(-aa, aa, d);
        }
        vec4 plate(vec4 base, float d, vec3 metal, float light, float aa) {
            vec3 face = metal * (.88 + .21 * light);
            face += vec3(.17,.17,.18) * cover(abs(d+.49)-.22, aa) * max(light,0.);
            float opacity = cover(d-.54, aa);
            vec3 rgb = mix(ink, face, cover(d+.04, aa));
            return vec4(mix(base.rgb, rgb, opacity), opacity + base.a * (1.-opacity));
        }
        vec2 local(vec2 p, float x, float y, float aspect) {
            return (p-vec2(x,y))*vec2(1.,aspect);
        }

        // Fold into a single tooth sector. Open wheels reveal the feather
        // and its fixed gold shaft. The bearings sit on top of the spokes.
        vec4 wheel(vec4 base, vec2 q, float radius, float depth, float rim,
                   float teeth, float phase, vec3 metal, float hub, float aa) {
            float r = length(q);
            if (r > radius+1.5) return base;
            float theta = atan(q.y,q.x+.00001);
            float angle = theta - TAU * phase/teeth;
            float pitch = TAU/teeth;
            float arc = abs(mod(angle + .5*pitch, pitch) - .5*pitch);
            float root = radius - depth;
            float side = r*sin(arc) - pitch*root*.228 + .065*(r-root);
            float d = max(root-rim-r, min(r-root,max(r-radius,side)));
            float light = dot(q,vec2(-.42,-.88))/max(r,.01);
            if (hub > 0.) {
                base = mix(base,vec4(.068,.057,.126,1.),cover(r-root+rim*.5,aa));
                float spoke = abs(sin(4.*angle)) * r * .25 - .67;
                float spoke_d = max(spoke,max(hub-r,r-root+.35));
                base = plate(base,spoke_d,gold*.87,light,aa);
            }
            return plate(base,d,metal,light,aa);
        }

        vec4 gears(vec2 p, vec4 art, float aa) {
            vec2 rear = local(p,236.6,44.4,1.08);
            vec2 small = local(p,262.8,47.5,1.10);
            vec2 blue = local(p,227.0,65.0,1.09);
            vec2 jewel = local(p,247.6,58.7,1.08);
            vec2 sun = local(p,293.1,58.0,1.13);
            vec2 silver = local(p,323.3,59.8,1.10);
            vec2 sector = local(p,336.6,64.2,1.02);
            vec2 pinion = local(p,358.3,66.6,1.08);
            vec2 large = local(p,375.1,62.0,1.12);
            vec2 tail = local(p,406.2,68.9,1.08);
            vec4 col = art;
            // Fixed quill beneath the openwork. Cover the printed teeth,
            // preserving the original gem centres, ferrule and feather edge.
            float wing = 57.2 + 30.*smoothstep(265.,320.,p.x);
            float shaft = 65.0 + (p.x-372.)*.076;
            bool lower = sector.y > 0. && length(sector) < 26.2;
            bool on_blue = lower || length(large)<22.5 || length(tail)<14. ||
                length(pinion)<13.4 || length(silver)<17.6 || (p.x>333. && p.x<350. && abs(p.y-shaft)<4.3) ||
                (length(sun)<20.2 && p.y<wing);
            if (on_blue) {
                // Keep blue vane detail in the openings. Recess the metal over
                // the feather and continue the spine through both hollow rims.
                vec3 ground = mix(vec3(.164,.254,.61),vec3(.055,.091,.25),
                    smoothstep(40.,87.,p.y));
                float edge = min(length(large)-19.6,length(tail)-11.3);
                if (lower) edge=min(edge,length(sector)-24.);
                float blue_ink = smoothstep(.08,.25,art.b-art.r) *
                    mix(.11,1.,smoothstep(-.15,2.5,edge));
                col = vec4(mix(ground,art.rgb,blue_ink),1.);
                if (p.x>329.) {
                    vec4 spine = plate(col,abs(p.y-shaft)-1.25,gold,.32,aa);
                    col = mix(spine,art,smoothstep(417.3,420.0,p.x));
                }
            }
            bool behind = length(rear)<17.5 || length(blue)<13.7 ||
                length(small)<11.9 || length(jewel)<16.5;
            if (behind) {
                if (p.x < 221. && p.y>46. && p.y<64. && length(blue)>9.) col = art;
                else if (p.x<226. && abs(p.y-55.4)<2.7) col=vec4(.46,.25,.09,1.);
                else if ((p.x>239. && p.y>65.) || (p.x>258. && p.y>57.)) col = art;
                else if (p.x>257. && p.y>46.-.7*(p.x-265.)) col=vec4(.083,.137,.35,1.);
                else col=vec4(ink,0.);
                if (length(jewel)<15.8 && p.y>62.) col=vec4(.135,.069,.09,1.);
                if (length(small)<7.2) col=vec4(.063,.09,.225,1.);
            }

            if (lower) col = wheel(col,sector,23.9,4.55,3.1,24.,travel+.3,gold,0.,aa);
            col = wheel(col,large,19.4,4.7,3.0,15.,travel+.6,gold,0.,aa);
            col = wheel(col,tail,11.0,2.9,2.1,10.,-travel+.35,gold,0.,aa);
            if (length(sun)<20.3) {
                float r = length(sun);
                float light = -sun.y/19.;
                float a = atan(sun.y,sun.x+.00001)-TAU*travel/10.+r*.113;
                float blade = abs(sin(a*5.))*r*.2 - .84;
                float d = min(min(abs(r-17.55)-1.15,abs(r-3.05)-1.2), max(blade,max(3.-r,r-17.)));
                col = plate(col,d,gold,light,aa);
                col=mix(col,art,smoothstep(wing-.5,wing+.5,p.y));
            }
            col = wheel(col,silver,16.1,2.55,2.45,20.,-travel+.07,steel,6.,aa);
            col = plate(col,abs(length(silver)-7.05)-1.1,steel,-silver.y/9.,aa);
            if (length(silver)<5.4) col=art;
            col = wheel(col,pinion,11.8,2.2,1.8,18.,-travel+.21,gold,2.8,aa);
            col = plate(col,abs(length(pinion)-2.17)-1.37,gold,-pinion.y/4.,aa);

            col = wheel(col,small,9.9,2.7,1.85,16.,travel+.2,gold,0.,aa);
            col = wheel(col,rear,14.5,2.2,1.95,24.,travel,steel,6.5,aa);
            col = plate(col,abs(length(rear)-7.33)-1.05,steel,-rear.y/9.,aa);
            if (length(rear)<5.8) col=art;
            col = wheel(col,blue,10.5,2.2,1.65,20.,travel+.5,steel,3.,aa);
            col = plate(col,abs(length(blue)-4.43)-.65,gold,-blue.y/5.,aa);
            if (length(blue)<3.6) col=art;
            col = wheel(col,jewel,15.15,2.65,2.15,20.,-travel+.45,steel,8.1,aa);
            col = plate(col,abs(length(jewel)-8.59)-.5,gold,-jewel.y/9.,aa);
            if (length(jewel)<7.86) col=art;
            return col;
        }

        void fragment() {
            vec2 p = UV / TEXTURE_PIXEL_SIZE;
            float aa = clamp(.62*length(dFdx(p)),.5,1.35);
            if (p.x>211. && p.x<421. && p.y>26. && p.y<93.) {
                COLOR = gears(p,COLOR,aa);
            }
        }
        """;
}
