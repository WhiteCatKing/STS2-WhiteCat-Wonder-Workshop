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
