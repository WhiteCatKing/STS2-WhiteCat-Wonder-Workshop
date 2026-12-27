using Godot;
using OppressiveCombatUI.Modules.ChatBubbles;

void Require(bool ok, string reason)
{
    if (!ok) throw new Exception(reason);
}

var host = new Journal(1, 20, "seed", "1,1000", false);
var peer = new Journal(1000, 21, "seed", "1,1000", true);
Require(host.FileFor("1") != peer.FileFor("1") && host.FileFor("1") != host.FileFor("2"), "separate local files");
Require(host.Matches(host.Header) && !peer.Matches(host.Header), "run identity");
var reloaded = peer with { Start = 20, ClientClock = false };
Require(reloaded.Matches(peer.Header) && reloaded.Matches(reloaded.Header), "first client SL uses host clock");
Require(!reloaded.Matches((reloaded with { Start = 19 }).Header), "same seed new game");
Require(!reloaded.Matches((peer with { Party = "1,2,1000" }).Header), "different party");
Require(!host.Matches((host with { Seed = "other" }).Header), "different seed");
Require(host.Matches("""["1","20","seed"]""") && !peer.Matches("""["1","20","seed"]"""), "only migrate own legacy log");
Require(!host.Matches("{") && !host.Matches(null), "empty or invalid header");
var pin = await Lexicon.For("pin");
Require(pin.Find("nihao",true)[0]=="你好", "pinyin");
Require(pin.Find("woye",true)[0]=="我也", "phrase");
Require(pin.Find("nihaowoye",true).Contains("你好我也"), "segmentation");
Require(pin.Find("shi",true).Length>12,"pagination");
Require(Lexicon.Keypad == "789456123", "numpad rows");
var nine = await Lexicon.For("nine");
Require(nine.Find("54922", true).Contains("截图"), "nine");
Require(new string("abcdefghijklmnopqrstuvwxyz".Select(Lexicon.Digit).ToArray()) == "88899944455566611112223333", "key groups");
Require(nine.Find("349349", true)[0] == "谢谢", "keypad phrase");
Require(nine.Find("349349349349349349", true).Length > 0, "rapid keypad entry");
Require((await Lexicon.For("wubi")).Find("trnt",false)[0]=="我","wubi");
Require((await Lexicon.For("stroke")).Find("hszh",false).Contains("五"),"stroke");
Require(Lexicon.ConvertText("简体",true)=="簡體","traditional");
Require(Lexicon.SpeechText("我給你加格檔","zhs")=="我给你加格挡","simplified voice");
Require(Layout.Korean("ㅎㅏㄴㄱㅡㄹ")=="한글","hangul");
Require(Layout.Roman("nihon",false,true)=="にほん","kana");
Require(Layout.Physical('q',"ru",false)=="й" && Layout.Physical('y',"qwertz",false)=="z","layouts");
var ink=await Handwriting.Match([[new(0,60),new(120,60)],[new(60,0),new(60,120)]]);
Require(ink.Take(6).Contains("十"), "handwriting");
Require(Dictation.Decode(new short[32000],"zhs",default)=="","silence");
Console.WriteLine("Chat input checks passed");
var screen = new Vector2(1280, 720);
var layout = new Typeset(s => s.Length * 23, 32);
var board = new Board(layout, screen, (_, _) => { });
var center = screen / 2;
Require(BubbleStyle.Shapes.Length == Enum.GetValues<Silhouette>().Length, "shape labels");
foreach (var shape in Enum.GetValues<Silhouette>())
for (byte i = 0; i < BubbleStyle.Themes.Length; i++)
{
    var style = new BubbleStyle(shape,i);
    const string message = "你好！\nOCU.Bubble.2 🌟";
    var data = BubblePacket.Encode(message,style);
    Require(BubblePacket.Decode(data,out var received,out var look) && message==received && look==style,"style roundtrip");
    Require(layout.Options(message,screen,style).First().Style == style,"layout kept style");
}
Require(BubblePacket.Decode("OCU.Bubble.1 hello"u8,out var old,out var plain) && old=="hello" && plain==default,"legacy");
Require(!BubblePacket.Decode("unrelated"u8,out _,out _) && !BubblePacket.Decode("OCU.Bubble.2 x"u8,out _,out _),"reject foreign");
Require(BubbleStyle.Read(255,-1)==default,"invalid style fallback");
var capacity = BubblePacket.Capacity - BubblePacket.Encode("",default).Length;
Require(BubblePacket.Fits(new string('x',capacity)) && !BubblePacket.Fits(new string('x',capacity-1)+"字"),"UTF8 limit");
var mixed = new Board(layout,screen,(_,_)=>{});
var cloud = BubbleStyle.Read(4,1);
var bolt = BubbleStyle.Read(7,2);
Require(mixed.Offer(1,"甲",center,style:cloud) && mixed.Offer(2,"乙",center,style:bolt),"mixed");
mixed.Step(.4f);
Require(mixed.Offer(1,"丙",center,style:bolt) && mixed.Active[0].Art.Style == cloud &&
    mixed.Active[0].Next?.Style == bolt && mixed.Active[1].Art.Style == bolt,"independent queue");
mixed.Step(.25f);
Require(mixed.Active[0].Art.Style == bolt,"apply on next message");
Console.WriteLine("Bubble style and transport checks passed");
Require(layout.Options("甲\n乙", screen).First().Lines.Length == 2, "manual breaks");
Require(layout.Options(new string('中', 33), screen).First().Lines.Length > 1, "wide");
Require(layout.Options(string.Join("\n", Enumerable.Repeat("字", 15)), screen).First().Lines.Length < 15, "tall");
Require(board.Offer(1, "第一句", center), "offer");
var first = board.Active.Single();
first.Origin = new(262, 133);
board.Step(.12f);
Require(first.Scale is > 0 and < 1 && first.Center.X < center.X, "grow from anchor");
board.Step(.2f);
first.Origin = new(314, 290);
board.Step(4.99f);
Require(first.Center == center && first.Scale == 1, "fixed center and five seconds");
board.Step(.05f);
Require(first.Returning, "expiry");
board.Step(.25f);
Require(board.Active.Count == 0, "dismiss");
Require(board.Offer(1, "拖动", new(250, 270)), "drag source");
Require(board.Offer(2, "队友", new(700, 270)), "drag target");
board.Step(1);
board.Active[0].Origin = new(690, 270);
board.Grab(board.Active[0], 0);
board.Drag(new(970, 270), 40000);
board.Step(.05f);
Require(board.Active[1].Target.X > 970, "fast drag cannot tunnel");
board.Drag(new(2000, 270), 60000);
board.Step(.05f);
Require(board.Held!.Center.X == screen.X - board.Held.Art.Radius.X, "held at wall");
var wall = board.Held.Center;
Require(board.Offer(3, "生长碰撞", wall), "grow near held");
board.Step(.5f);
Require(board.Held.Center == wall, "rigid priority");
board.Held = null;
Require(board.Offer(2, "下一句", center), "replacement");
board.Step(.08f);
Require(board.Active[1].Returning && board.Active[1].Scale < 1, "retract first");
board.Step(.2f);
board.Step(.35f);
Require(board.Active[1].Art.Lines.Single() == "下一句" && board.Active.Count == 3, "replace");
board = new Board(layout, screen, (_, _) => { });
for (ulong i = 1; i <= 4; i++)
    Require(board.Offer(i, "同一个位置", center), "make room");
Require(!board.Offer(1, new string('字', 3000), center, () => throw new Exception("published oversized")), "reject");
Require(!board.Offer(1, "未发送", center, () => false) && !board.Active[0].Returning, "failed transport");
int frames = 0;
void Check()
{
    foreach (var a in board.Active)
    {
        var ar = a.Art.Radius * a.Scale;
        Require(a.Center.X >= ar.X - .001f && a.Center.Y >= ar.Y - .001f &&
                a.Center.X + ar.X <= screen.X + .001f && a.Center.Y + ar.Y <= screen.Y + .001f, "bounds");
        foreach (var b in board.Active.Where(b => b.Author < a.Author && b.Scale > 0 && a.Scale > 0))
        {
            bool apart = false;
            for (int k = 0; k < 128; k++)
            {
                var n = Vector2.FromAngle(Mathf.Pi * k / 128);
                if (Math.Abs((a.Center - b.Center).Dot(n)) >= a.Art.Bounds(a.Scale).Support(n) + b.Art.Bounds(b.Scale).Support(n))
                { apart = true; break; }
            }
            Require(apart, "overlap");
        }
    }
    frames++;
}

var crowd = board;
board = new Board(layout, screen, (_, _) => { });
Require(board.Offer(1, "好", new(455, 300)), "elastic");
var small = board.Active[0];
small.Origin = new(250, 300);
board.Step(.4f);
var large = new Balloon(2, layout.Options("下一回合出牌\n就靠你了", screen).First(), center);
Require(large.Mass > small.Mass && large.Reach(screen) > small.Reach(screen), "mass and reach");
board.Grab(small, 0);
board.Drag(new(1150, 300), 60000);
float stretched = small.Target.X;
Require(stretched < 1150 && stretched > small.Origin.X + small.Reach(screen), "elastic resistance");
board.Release(300000);
Require(small.Velocity == Vector2.Zero, "pause cancels throw");
board.Step(.05f);
Require(small.Target.X < stretched, "spring pull");
for (int i = 0; i < 240; i++) {board.Step(1/60f); Check();}
Require(!small.Moving && small.Velocity == Vector2.Zero, "spring settles");
Require(small.Center.X > small.Origin.X + small.Reach(screen) * .55f &&
        small.Center.X < small.Origin.X + small.Reach(screen) + 10, "gentle release stops before the anchor");

foreach (int hz in new[] { 20, 60, 144 })
{
    board = new Board(layout, screen, (_, _) => { });
    board.Offer(1, "甲", new(320, 300));
    board.Offer(2, "乙", new(860, 300));
    var a = board.Active[0]; var b = board.Active[1];
    a.Origin = b.Origin = new(610, 300);
    board.Step(.4f);
    board.Grab(a, 0);
    board.Drag(new(410, 300), 20000);
    board.Drag(new(520, 300), 40000);
    board.Release(41000);
    Require(a.Velocity.X > 3000, "fast release");
    bool transfer = false, wallBounce = false;
    for (int i = 0; i < hz * 4; i++)
    {
        board.Step(1f / hz);
        Check();
        if (b.Velocity.X > 900) transfer = true;
        if (b.Center.X > 950 && b.Velocity.X < 0) wallBounce = true;
    }
    Require(transfer && wallBounce, "collision transfer and wall reflection");
    Require(!a.Moving && !b.Moving, "eventual rest at " + hz);
}
// Change direction every few frames, pushing two neighbours against the walls.
board = new Board(layout, screen, (_, _) => { });
for (ulong id = 1; id <= 3; id++) Require(board.Offer(id, "拖动测试", center), "drag setup");
board.Step(.35f);
var dragged = board.Active[0];
dragged.Origin = center;
board.Grab(dragged, 0);
for (int i = 1; i <= 1000; i++)
{
    board.Drag(center + new Vector2(700 * MathF.Sin(i * .087f), 380 * MathF.Cos(i * .119f)), (ulong)i * 4000);
    board.Step(.004f);
    Require(dragged.Scale == 1 && dragged.Center == dragged.Target && board.Held == dragged, "stable drag");
    Check();
}
board = crowd;
var random = new Random(42);
for (int i = 0; i < 2000; i++)
{
    foreach (var b in board.Active) b.Origin = new(355, 95 * b.Author);
    if (i % 31 == 0 && i > 0)
        board.Offer((ulong)random.Next(1, 5), new string('字', random.Next(1, 45)), center, style: BubbleStyle.Read(frames%10,frames%6));
    if (i > 28 && i % 17 == 0)
    {
        board.Grab(board.Active[0], 0);
        board.Drag(new(random.Next(-200, 1480), random.Next(-200, 920)), 30000);
        board.Release(32000);
    }
    board.Step(.016f);
    Check();
    board.Held = null;
}
Console.WriteLine($"ChatBubbles OK, {frames} collision frames.");
