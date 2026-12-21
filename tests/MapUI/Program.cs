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
