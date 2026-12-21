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
