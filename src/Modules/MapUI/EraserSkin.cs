namespace OppressiveCombatUI.Modules.MapUI;

internal static class EraserSkin
{
    internal const string Code = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform bool foreground = false;
        uniform vec2 hull[6];
        uniform vec2 thumb_mask[23];
        uniform vec4 angles;
        uniform vec4 fingers;
        varying vec2 at_block;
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
            // thumb pad on the eraser and curl the base back towards the palm.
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
            vec2 p = VERTEX - vec2(33.,-132.);
            rest_xy = p;
            if (p.y < 243. && p.x < 217.) p = flex(p);
            vec2 grip = turn(vec2(73.,-49.), angles.x);
            vec2 wrist = grip + turn(vec2(248.,259.), angles.y);
            vec2 v = p - vec2(288.,342.);
            float weight = smoothstep(-85.,85.,v.y+.46*v.x);
            VERTEX = wrist + mix(turn(v,angles.y), turn(v,angles.z), weight);
            // The node mirrors geometry. Only the shadow lookup needs block space here.
            at_block = turn(vec2(-VERTEX.x, VERTEX.y),angles.x);
        }

        // Keep the same thumb boundary as the approved static render. Classify
        // in rest space so the front and rear layers share every displacement.
        bool above_block(vec2 p) {
            bool inside = false;
            for (int i=0; i<23; i++) {
                vec2 a=thumb_mask[i], b=thumb_mask[(i+1)%23];
                if ((a.y>p.y)!=(b.y>p.y)) {
                    if (p.x < a.x+(p.y-a.y)*(b.x-a.x)/(b.y-a.y)) inside=!inside;
                }
            }
            return inside;
        }
        void fragment() {
            if (foreground && !above_block(rest_xy)) discard;
            if (!foreground && COLOR.a > .001) {
                if (rest_xy.y < 233. && rest_xy.x < 180.) {
                    // Project the rigid silhouette along the same light direction
                    // as the static grip. The lift opens the penumbra.
                    float gap = (1.-.32*angles.w)*(1.-1.1*angles.x);
                    vec2 p=at_block + turn(vec2(4.,-5.)*gap,angles.x);
                    float d=-100.;
                    for(int i=0;i<6;++i) {
                        vec2 side=normalize(hull[(i+1)%6]-hull[i]);
                        d=max(d,dot(p-hull[i],vec2(side.y,-side.x)));
                    }
                    COLOR.rgb*=mix(vec3(1.),vec3(.85,.74,.83),1.-smoothstep(-3.*gap,4.*gap,d));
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

    // Map a point on the block back through the palm and thumb transforms.
    // This shader only shades the faces. All vertices stay rigid.
    internal const string Contact = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec4 angles;
        varying vec2 local;
        vec2 spin(vec2 v, float a) {
            float c=cos(a), s=sin(a);
            return vec2(c*v.x-s*v.y,s*v.x+c*v.y);
        }
        void vertex(){local=VERTEX;}
        void fragment(){
            vec2 q=spin(vec2(-local.x,local.y)-vec2(73.,-49.),angles.x-angles.y)+vec2(40.,83.);
            vec2 pivot=vec2(43.,148.);
            q=spin(q-pivot-vec2(4.,-3.)*angles.w,-.044*angles.w)+pivot;
            vec2 p=vec2(677.-q.x,44.+q.y);
            float l=607.+max(0.,141.-p.y)*.78;
            float r=657.+smoothstep(129.,203.,p.y)*5.6;
            float dist=mix(length(p-vec2(639.,130.))-20.,max(l-p.x,p.x-r),smoothstep(115.,144.,p.y));
            float weight=1.-smoothstep(0.,10.-2.*angles.w,dist);
            if(min(COLOR.r,min(COLOR.g,COLOR.b))>.967) COLOR.rgb=vec3(1.);
            COLOR.rgb*=mix(vec3(1.),vec3(.85,.79,.84),weight);
            COLOR.a=1.;
        }
        """;
}
