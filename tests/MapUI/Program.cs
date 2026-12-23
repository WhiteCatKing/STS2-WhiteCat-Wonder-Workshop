using Godot;
using OppressiveCombatUI.Modules.MapUI;

static void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
}

foreach (int fps in new[] { 30, 60, 144, 240 })
foreach (float scale in new[] { 720 / 1080f, 1f, 1440 / 1080f, 2f })
{
    double dt = 1d / fps;
    var motion = new QuillMotion();
    Pose pose = default;
    Vector2 mouse = new(800, 350);
    for (int i = 0; i < fps * 4; ++i)
    {
        pose = motion.Step(mouse, scale, dt, false);
        Check(Math.Abs(pose.Pen) < .016f, "idle amplitude");
    }
    Check(Math.Abs(pose.Pen) < .0001f, "idle cycle");
    for (int i = 0; i < fps; ++i)
    {
        mouse += new Vector2(620, 0) * scale / fps;
        pose = motion.Step(mouse, scale, dt, false);
    }
    Check(Mathf.RadToDeg(pose.Pen) is > -12 and < -10 && pose.Hand < 0 && pose.Arm > 0, "lift and follow");
    var release = motion.Step(mouse, scale, dt, false);
    Check(Math.Abs(release.Arm - pose.Arm) < .03f, "no abrupt stop");
    for (int i = 0; i < fps; ++i) pose = motion.Step(mouse, scale, dt, false);
    Check(Math.Abs(pose.Pen) < .016f && Math.Abs(pose.Arm) < .007f, "settle");
    for (int i = 0; i < fps; ++i) pose = motion.Step(mouse, scale, dt, true);
    Check(pose.Pen > 0, "pressure");
    pose = motion.Step(new Vector2(3000, 0), scale, 2, false);
    Check(float.IsFinite(pose.Hand) && Math.Abs(pose.Pen) < .05f, "re-entry");
}
Console.WriteLine("Quill motion OK: 4 frame rates x 4 scales.");
// A single sampled press should complete the pinch even at 240 Hz.
foreach (int fps in new[] { 30, 60, 144, 240 })
{
    var left = new QuillMotion();
    var right = new QuillMotion();
    var max = 0f;
    for (int frame = 0; frame < fps; ++frame)
    {
        Pose a = left.Step(Vector2.Zero, 1, 1d / fps, QuillMotion.Pressing(frame == 0, false));
        Pose b = right.Step(Vector2.Zero, 1, 1d / fps, QuillMotion.Pressing(false, frame == 0));
        Check(a == b, "left and right diverged");
        max = Math.Max(max, a.Pressure);
        if (frame == fps - 1) Check(a.Pressure < .001f, "tap stuck");
    }
    Check(max > .84f, "tap too short");
}

// Finger offsets are relative to the palm. Motion, tapping and holding must
// all keep the same three supporting-finger tracks as an idle hand.
foreach (int fps in new[] { 30, 60, 144, 240 })
{
    var idle = new QuillMotion();
    var busy = new QuillMotion();
    var cycle = new Vector3[4 * fps];
    var peak = Vector3.Zero;
    for (int i = 0; i < cycle.Length * 2; i++)
    {
        var t = (float)i / fps;
        Pose a = idle.Step(Vector2.Zero, 1, 1d / fps, false);
        Pose b = busy.Step(new Vector2(Mathf.Sin(t * 9) * 140, t * 35), 1, 1d / fps,
            i % 7 == 0 || t is >= 1 and < 5);
        Vector3 rest = new(a.Fingers.Y, a.Fingers.Z, a.Fingers.W);
        Check(rest == new Vector3(b.Fingers.Y, b.Fingers.Z, b.Fingers.W), "pinch leaked into idle");
        if (i < cycle.Length) cycle[i] = rest;
        else Check((cycle[i - cycle.Length] - rest).Length() < .0002f, "idle discontinuity");
        peak = peak.Max(rest.Abs());
    }
    Check(peak[(int)peak.MinAxisIndex()] > .1f && peak[(int)peak.MaxAxisIndex()] < .25f, "idle amplitude");
}
Console.WriteLine("Three independent idle tracks OK.");

// A single trip around the window tests sliding, corners, returning to
// the viewport, and the wrist's response to projected (not desktop) motion.
foreach (var size in new[] { new Vector2(320, 180), new Vector2(640, 360), new Vector2(1280, 720) })
{
    var rect = new Rect2(new Vector2(7, 13), size);
    var tracked = new QuillMotion();
    var reference = new QuillMotion();
    float right = size.X - 1, bottom = size.Y - 1;
    void At(float x, float y, float tx, float ty, bool outside = true)
    {
        var target = rect.Position + new Vector2(tx, ty);
        var frame = tracked.Track(rect, rect.Position + new Vector2(x, y), 1, 1d / 60, outside);
        Check(frame.Tip == target && rect.HasPoint(frame.Tip), "nearest edge or corner");
        Check(frame.Pose == reference.Step(target, 1, 1d / 60, false), "desktop click or excess velocity");
    }
    At(120, 90, 120, 90, false);
    At(20, -300, 20, 0);
    At(210, -30, 210, 0);
    At(210, -4000, 210, 0);
    At(right + 1, -22, right, 0);
    At(right + 90, 12, right, 12);
    At(right + 10, bottom - 1, right, bottom - 1);
    At(right + 20, bottom + 1, right, bottom);
    At(226, bottom + 140, 226, bottom);
    At(49, bottom + 10, 49, bottom);
    At(-40, bottom + 55, 0, bottom);
    At(-8, bottom + .5f, 0, bottom + .5f);
    At(-500, 22, 0, 22);
    At(-1, -1, 0, 0);
    At(13.5f, 71.25f, 13.5f, 71.25f, false);
    At(right + .5f, bottom + .5f, right + .5f, bottom + .5f, false);
    var small = new Rect2(0, 0, 201, 101);
    Check(tracked.Track(small, new Vector2(138, -40), 1, .04, false).Tip == new Vector2(138, 0), "resize");
}
var outside = new QuillMotion();
var one = new Rect2(0, 0, 1, 1);
Check(outside.Track(one, new Vector2(23, -5), 1, .02, true).Tip == Vector2.Zero, "outside on launch");
Check(outside.Track(one, new Vector2(-42, 1), 1, .02, true).Tip == Vector2.Zero, "tiny window");
Console.WriteLine("Nearest edges, corners, resize and re-entry OK.");

// Sample a wider range than the live springs allow. Pointer Y=0 is the worst case.
float clearance = float.PositiveInfinity;
var end = QuillArm.Sections[^1];
foreach (float x in new[] { end.Left, end.Right })
for (int pen = -20; pen <= 10; ++pen)
for (int hand = -15; hand <= 10; ++hand)
for (int arm = -14; arm <= 16; ++arm)
{
    var grip = new Vector2(80.4f,14.45f).Rotated(Mathf.DegToRad(pen));
    var wrist = grip + new Vector2(248,259).Rotated(Mathf.DegToRad(hand));
    var edge = wrist + new Vector2(x - 288, end.Y - 342).Rotated(Mathf.DegToRad(arm));
    clearance = Math.Min(clearance, edge.Y - 1080);
}
Check(clearance > 200, "arm end in frame");
Console.WriteLine($"Tap parity OK. Minimum offscreen margin {clearance:F1} at 1080p.");

// A single continuous clock runs both directions, including the offscreen tail.
foreach (int fps in new[] { 30, 60, 144, 240 })
foreach (var rect in new[] { new Rect2(0,0,320,180), new Rect2(13,22,1024,768),
    new Rect2(0,0,3440,1440), new Rect2(-7,0,2160,3840) })
{
    var swap = new HandSwitch();
    double step = 1d / fps;
    foreach (bool press in new[] { true, false })
    {
        Vector2 point = rect.Position + rect.Size * .38f;
        var start = swap.Advance(rect, point, press, 0);
        Check((press ? start.Quill : start.Eraser) == point &&
              (press ? start.Eraser : start.Quill) == null, "initial hand");
        // At 144 Hz the 200 ms boundary falls between two frames.
        int frames = (int)Math.Ceiling(.2 * fps);
        for (int i = 1; i <= frames; ++i)
        {
            point = rect.Position + rect.Size * new Vector2(.1f + 1.6f * i / fps, .89f - i / (float)fps);
            double time = Math.Min(.2, i * step);
            var pair = swap.Advance(rect, point, press, time - (i - 1) * step);
            var arriving = (press ? pair.Eraser : pair.Quill)!.Value;
            var exiting = (press ? pair.Quill : pair.Eraser)!.Value;
            Check(arriving.Y == point.Y && exiting.X == point.X, "axis lock");
            float expectedY = point.Y + (rect.End.Y - point.Y) * (float)(time / .2);
            Check(Math.Abs(exiting.Y - expectedY) < .001f, "no slow start");
            if (i == frames)
                Check(arriving == point && exiting.Y == rect.End.Y, "simultaneous handoff");
            else
                Check(exiting.Y > point.Y && exiting.Y < rect.End.Y &&
                      (press ? arriving.X < point.X : arriving.X > point.X), "side and bottom");
        }
        var tail = swap.Advance(rect, point, press, .02);
        Check((press ? tail.Quill : tail.Eraser)!.Value.Y > rect.End.Y, "clearance");
        var reverse = swap.Advance(rect, point, !press, .02);
        Check((press ? reverse.Quill : reverse.Eraser)!.Value.Y == rect.End.Y, "reverse tail");
        swap.Advance(rect, point, press, .075);
    }
}

var switching = new HandSwitch();
var wide = new Rect2(0, 0, 1920, 1080);
var narrow = new Rect2(7, 4, 640, 480);
var at = new Vector2(322.25f, 177.5f);
var sample = switching.Advance(wide, at, true, .09);
var resized = switching.Advance(narrow, at, true, .08);
Check(resized == new HandSwitch().Advance(narrow, at, true, .17), "resize during transition");
Check(sample == switching.Advance(wide, at, false, .08), "reverse after resize");
for (int i = 0; i < 10000; ++i)
{
    switching.Advance(wide, at, true, .01);
    Check(switching.Advance(wide, at, false, .01) == sample, "repeat without drift");
}
Check(switching.Advance(wide, at, false, .09) == new HandPositions(at, null), "reverse to quill");
switching.Advance(wide, at, true, 1);
switching.Advance(wide, at, false, .175);
Check(switching.Advance(wide, at, true, .175) == new HandPositions(null, at), "reverse to eraser");
Console.WriteLine("Both directions, moving axes, 200 ms handoff, tail, resize and 10000 reversals OK.");

// Irregular wall-clock samples around the exact docking boundary, with
// the pointer on each corner and an in-flight change in viewport size.
foreach (var position in new[] { Vector2.Zero, new Vector2(1919, 0), new Vector2(0, 1079),
    new Vector2(1919, 1079), new Vector2(1520.25f, 871.5f) })
{
    var trip = new HandSwitch();
    foreach (bool press in new[] { true, false })
    {
        trip.Advance(narrow, at, press, .037);
        trip.Advance(wide, position, press, .096);
        var landed = trip.Advance(wide, position, press, .067);
        Vector2 bottomEdge = new(position.X, wide.End.Y);
        Check(landed == (press ? new HandPositions(bottomEdge, position)
                              : new HandPositions(position, bottomEdge)), "corner handoff");
        var lastFrame = trip.Advance(wide, position, press, .039);
        Check((press ? lastFrame.Quill : lastFrame.Eraser)!.Value.Y > wide.End.Y + 300,
            "exit margin");
        var finished = trip.Advance(wide, position, press, .001);
        Check(finished == (press ? new HandPositions(null, position)
                                : new HandPositions(position, null)), "fully hidden");
    }
}
Console.WriteLine("Irregular time steps and four viewport corners OK.");

// Sampling after a slow frame must not charge that frame to the new gesture.
var sampled = new HandSwitch();
HandPositions penOnly = new(at, null), eraserOnly = new(null, at);
Check(sampled.Sample(wide, at, true, .33) == penOnly, "pre-press stall");
var going = sampled.Sample(wide, at, false, .12);
Check(going == new HandSwitch().Advance(wide, at, true, .12), "short hold");
Check(sampled.Sample(wide, at, true, .12) == penOnly, "short reversal");
Check(sampled.Sample(wide, at, true, .2) == new HandPositions(new(at.X, wide.End.Y), at),
    "timed handoff after reversal");
Check(sampled.Sample(wide, at, false, .72) == eraserOnly, "pre-release stall");
Check(sampled.Sample(wide, at, false, .2) == new HandPositions(at, new(at.X, wide.End.Y)),
    "timed return");
Console.WriteLine("Frame stalls before presses and releases OK.");

// Re-entering the map with a latched eraser must not flash the quill.
var resumed = new HandSwitch(initiallyErasing: true);
Check(resumed.Sample(wide, at, true, 0) == eraserOnly, "resume with selected eraser");
Check(resumed.Sample(wide, at, true, 2) == eraserOnly, "idle eraser stays selected");
Check(resumed.Sample(wide, at, false, .4) == eraserOnly, "switch from selected eraser");
var midway = resumed.Sample(wide, at, true, .08);
Check(midway.Quill.HasValue && midway.Eraser.HasValue, "reverse during tool change");
Check(resumed.Sample(wide, at, true, .08) == eraserOnly, "back to selected eraser");
resumed.Sample(wide, at, false, .1);
Check(resumed.Sample(wide, at, false, .24) == penOnly, "cancel to default pen");
Console.WriteLine("Latched tool, resume and rapid toolbar reversal OK.");

// The train runs independently of the hand switch and can repeat indefinitely.
foreach (var fps in new[] { 30, 60, 144, 240 })
{
    var gears = new QuillGears();
    for (int frame = 1; frame <= fps * 401; ++frame)
    {
        double expected = (frame * 3.6 / fps) % 720;
        double difference = Math.Abs(gears.Advance(1d / fps) - expected);
        Check(Math.Min(difference, Math.Abs(720 - difference)) < .0001, "continuous gear drive");
    }
    Check(Math.Abs(gears.Advance(0) - 3.6) < .0001, "gear clock after two wraps");
}
Console.WriteLine("Continuous gear motion across two full clock cycles OK.");
