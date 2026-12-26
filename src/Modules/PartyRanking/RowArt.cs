using Godot;

namespace OppressiveCombatUI.Modules.PartyRanking;

// Local coordinates are shared by both the solo row and the live multiplayer node.
internal sealed class RowArt
{
    internal static readonly Vector2 Center = new(42, 58);
    private static readonly Color Ink = new("08121c"), Pale = new("ffedb0"), Gold = new("f3b649"),
        Bronze = new("885025"), Ice = new("a6e4ed"), Blue = new("478da5");
    private readonly Control plate, lights;
    private int health = -1, maximum, armor;
    private float lift, elapsed, clock, shownHealth, shownShare;
    private bool leader;
    private ulong previous, nextFrame;

    internal RowArt(Control plate, Action<Exception> fail)
    {
        this.plate = plate;
        lights = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddChild(lights);
        plate.Draw += () => { try { Paint(); } catch (Exception e) { fail(e); } };
        lights.Draw += () => { try { Light(); } catch (Exception e) { fail(e); } };
    }

    internal bool HealthChanged(int hp, int max, int block) => health != hp || maximum != max || armor != block;

    internal void Update(ulong now, int hp, int max, int block, float fraction, bool first, float height, float age)
    {
        float hpRatio = Mathf.Clamp((float)hp / Math.Max(1, max), 0, 1);
        float delta = (now - previous) * .001f;
        float nextHp = previous == 0 ? hpRatio : Mathf.MoveToward(shownHealth, hpRatio, 1.55f * delta);
        float nextShare = previous == 0 ? fraction : Mathf.MoveToward(shownShare, fraction, 3.4f * delta);
        bool changed = previous == 0 || HealthChanged(hp, max, block) || leader != first || lift != height
            || nextHp != shownHealth || nextShare != shownShare;
        (health, maximum, armor) = (hp, max, block);
        (shownHealth, shownShare) = (nextHp, nextShare);
        bool animate = first || age < 1.04f || elapsed < 1.04f;
        (leader, lift, elapsed, previous) = (first, height, age, now);
        if (changed) plate.QueueRedraw();
        if (changed || (animate && now >= nextFrame))
        {
            nextFrame = now + 24;
            clock = now * .001f;
            lights.QueueRedraw();
        }
    }

    private static Color Alpha(Color color, float a) => new(color.R, color.G, color.B, Mathf.Clamp(a, 0, 1));

    private static Vector2[] Cut(float x, float y, float w, float h, float b) =>
        [new(x+b,y), new(x+w-b,y), new(x+w,y+b), new(x+w,y+h-b),
         new(x+w-b,y+h), new(x+b,y+h), new(x,y+h-b), new(x,y+b)];

    private void Facet(Vector2[] points, Color top, Color bottom) =>
        plate.DrawPolygon(points, [top, top, top, bottom, bottom, bottom, bottom, top]);

    private void Paint()
    {
        var rim = leader ? Gold : Blue;
        var shine = leader ? Pale : Ice;
        if (lift > 0)
        {
            for (int i = 4; i > 0; --i)
                plate.DrawColoredPolygon(Cut(-2-i*2, 6+i, 348+i*4, 94+i*2, 20), Alpha(Colors.Black, lift*.15f));
            plate.DrawColoredPolygon(Cut(-5, -2, 354, 101, 18), Alpha(rim, lift*.85f));
            plate.DrawColoredPolygon(Cut(-3, 0, 350, 97, 17), Alpha(Ink, lift*.97f));
        }
        // A short translucent name shadow fades out before the combat badges.
        plate.DrawPolygon([new(74,7),new(303,7),new(327,34),new(74,34)],
            [Alpha(Ink,.58f),Alpha(Ink,0),Alpha(Ink,0),Alpha(Ink,.76f)]);
        plate.DrawColoredPolygon(Cut(74,30,263,65,9), Alpha(Ink,.84f));
        float ratio = Mathf.Clamp((float)health / Math.Max(1, maximum), 0, 1);
        Track(32, ratio, shownHealth, armor > 0 ? new Color("7fddff") : new Color("b56d6b"),
            new Color("ff6467"), new Color("bb1735"));
        Track(64, shownShare, shownShare, rim, leader ? new Color("ffcb62") : new Color("5ed9e6"),
            leader ? new Color("b76616") : new Color("137096"));
        DrawIcons();
        if (armor > 0)
        {
            plate.DrawColoredPolygon(Cut(278,34,46,24,6), new Color("9ceafd"));
            Facet(Cut(280,36,42,20,5), new Color("287ca8"), new Color("113552"));
        }
        // Faceted portrait surround. The original character artwork sits above it.
        Facet(Cut(5,21,74,74,20), Ink, new Color("060d14"));
        Facet(Cut(7,23,70,70,19), shine, leader ? Bronze : Blue.Darkened(.4f));
        Facet(Cut(10,26,64,64,17), leader ? new Color("563418") : new Color("274752"), Ink);
        plate.DrawPolyline([new(12,44),new(29,27),new(55,27),new(72,44)], Alpha(shine,.58f),1.3f,true);
        plate.DrawPolyline([new(13,73),new(30,90),new(54,90),new(71,73)], rim,2,true);
        Gem(plate, new(42,91), 6, shine, rim);
        if (leader) Crown();
    }

    private void Track(float y, float ratio, float trail, Color edge, Color top, Color bottom)
    {
        Facet(Cut(79,y,256,29,7), edge, edge.Darkened(.48f));
        Facet(Cut(81,y+2,252,25,6), new Color("101c29"), new Color("213641"));
        float width = 218 * ratio;
        if (trail > ratio)
            plate.DrawRect(new Rect2(114,y+3,218 * trail,23),new Color("ffdfce"));
        if (width > .75f)
        {
            Facet(Cut(114,y+3,width,23,Math.Min(4,width*.42f)),top,bottom);
            if (width > 10)
            {
                plate.DrawLine(new(116,y+5), new(110+width,y+5), Alpha(Colors.White,.43f),1.2f,true);
                plate.DrawLine(new(116,y+24), new(110+width,y+24), Alpha(Ink,.23f),1.7f,true);
            }
        }
        for (int i = 1; i < 4; i++)
        {
            float x = 114 + 218 * i / 4f;
            plate.DrawLine(new(x,y+3), new(x,y+7), Alpha(Ink,.6f),1.5f);
            plate.DrawLine(new(x,y+22), new(x,y+26), Alpha(Ink,.6f),1.5f);
        }
        plate.DrawColoredPolygon([new(82,y+8),new(87,y+3),new(121,y+3),new(112,y+26),new(87,y+26),new(82,y+21)],Ink);
        plate.DrawLine(new(121,y+3), new(112,y+26), edge,1.6f,true);
    }

    internal static void Bars(Control c, Vector2 p, Color color)
    {
        for (int i = 0; i < 3; i++)
        {
            float x = p.X + i*6, y = p.Y - i*4;
            c.DrawColoredPolygon([new(x,y),new(x+4,y-1),new(x+4,p.Y+7),new(x,p.Y+7)],color);
        }
    }

    private void DrawIcons()
    {
        var rose = new Color("ff727c");
        plate.DrawCircle(new(96,44),5.1f,rose,true,-1,true);
        plate.DrawCircle(new(104,44),5.1f,rose,true,-1,true);
        plate.DrawColoredPolygon([new(91,46),new(109,46),new(100,55)],rose);
        Bars(plate, new(92,79), leader ? Pale : Ice);
    }

    private void Crown()
    {
        // A three-point crown with a warm inner face and polished edges.
        Vector2[] shape = [new(19,11),new(33,19),new(42,4),new(51,19),new(65,11),new(59,30),new(25,30)];
        plate.DrawPolyline([..shape,shape[0]], Ink,5,true);
        plate.DrawColoredPolygon(shape, Gold);
        plate.DrawColoredPolygon([new(19,11),new(33,19),new(42,27),new(25,27)],new Color("cf7619"));
        plate.DrawColoredPolygon([new(65,11),new(51,19),new(42,27),new(59,27)],new Color("c56514"));
        plate.DrawColoredPolygon([new(33,19),new(42,4),new(42,27)],Pale);
        plate.DrawPolyline(shape[..5],Pale,1.8f,true);
        Facet(Cut(23,26,38,6,2),Pale,new Color("d88721"));
        Gem(plate,new(42,24),5.5f,new Color("ffeed1"),new Color("ee472e"));
        foreach (var p in new[] {shape[0],shape[2],shape[4]}) plate.DrawCircle(p,2.3f,Pale,true,-1,true);
    }

    private static void Gem(Control c, Vector2 p, float r, Color outer, Color core)
    {
        c.DrawColoredPolygon([p+Vector2.Up*r,p+Vector2.Right*r,p+Vector2.Down*r,p+Vector2.Left*r],outer);
        r *= .62f;
        c.DrawColoredPolygon([p+Vector2.Up*r,p+Vector2.Right*r,p+Vector2.Down*r,p+Vector2.Left*r],core);
    }

    private void Star(Vector2 p, float r, float alpha)
    {
        if (r < .9f || alpha < .025f) return;
        for (int i = 3; i > 0; --i) lights.DrawCircle(p, i*r*.84f, Alpha(Gold,alpha*.09f));
        var color = Alpha(Pale, alpha);
        lights.DrawColoredPolygon([p+new Vector2(0,-1.3f*r),p+new Vector2(.24f*r,-.22f*r),
            p+new Vector2(r,0),p+new Vector2(.24f*r,.22f*r),p+new Vector2(0,1.3f*r),
            p+new Vector2(-.24f*r,.22f*r),p+new Vector2(-r,0),p+new Vector2(-.24f*r,-.22f*r)],color);
        lights.DrawCircle(p,r*.22f,Alpha(Colors.White,alpha),true,-1,true);
    }

    private void Light()
    {
        if (leader)
        {
            float pulse = .5f + .5f * Mathf.Sin(clock*3.1f);
            for (int i=1; i<=5; i++)
                lights.DrawArc(Center,35+i,0,Mathf.Tau,48,Alpha(Gold,(6-i)*(.02f+.016f*pulse)),2.5f,true);
            Star(new(42,5),4+3*pulse,.9f);
            for (int i=0;i<8;i++)
            {
                float t = (clock*.53f + i*.38197f) % 1;
                float side = i%2==0 ? -1 : 1;
                float x = 42+side*(39+4*Mathf.Sin(i+clock*2)-t*8);
                Star(new(x,88-86*t),2+i%3,Mathf.Sin(t*Mathf.Pi)*.92f);
            }
            float f = clock/2.35f % 1;
            float x0 = 87+240*f;
            float strength = Mathf.Sin(f*Mathf.Pi);
            for (int i=1;i<8 && x0 > 87;i++)
                lights.DrawLine(new(Math.Max(87,x0-i*5),92),new(x0,92),Alpha(Pale,.12f*strength),1.9f,true);
            Star(new(x0,92),5,strength);
            if (shownShare > .08f && f < .68f)
            {
                float x = 120 + (218*shownShare - 10) * f/.68f;
                float a = .24f * Mathf.Sin(f/.68f*Mathf.Pi);
                lights.DrawPolygon([new(x,68),new(x+5,68),new(x-2,89),new(x-7,89)],
                    [Alpha(Pale,0),Alpha(Pale,a),Alpha(Pale,a),Alpha(Pale,0)]);
            }
        }
        if (elapsed is >= .55f and < 1.02f)
        {
            float t = (elapsed-.55f)/.49f;
            float radius = 33+20*t;
            lights.DrawArc(Center,radius,0,Mathf.Tau,64,Alpha(Pale,.7f*(1-t)),2.6f*(1-t),true);
            for (int i=0;i<10;i++)
            {
                var axis = Vector2.FromAngle(Mathf.Tau*i/10);
                Star(Center+axis*(radius+8*t),5*(1-t),1-t);
            }
        }
    }
}
