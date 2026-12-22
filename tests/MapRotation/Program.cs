using Godot;
using OppressiveCombatUI.Modules.MapRotation;

static void Check(bool pass, string name)
{
    if (!pass) throw new InvalidOperationException(name);
}

var file = Path.Combine(Path.GetTempPath(), $"OCU-{Guid.NewGuid():N}.txt");
try
{
    Check(Preference.Read(file), "first open");
    Check(Preference.ReadZoom(file) == 1, "full size by default");
    Preference.WriteZoom(file, .7654321f);
    Check(Preference.ReadZoom(file) == .7654321f, "zoom round trip");
    File.WriteAllText(file, "NaN");
    Check(Preference.ReadZoom(file) == 1, "invalid zoom");
    foreach (bool choice in new[] { false, true, false })
    {
        Preference.Write(file, choice);
        Check(Preference.Read(file) == choice, "persisted orientation");
    }
}
finally { File.Delete(file); }

foreach (int fps in new[] { 30, 60, 144, 240 })
foreach (float width in new[] { 1440f, 1728f, 1920f, 2560f, 3840f })
{
    var frame = MapTurn.Frame(new Vector2(width, 1080));
    var paper = new Rect2(0, width == 1440 ? -1540 : -1620, width, 3240);
    var c = frame.GetCenter();
    float dt = 1f / fps;
    var sheet = paper.GrowIndividual(0, -80, 0, -80);
    float minimum = MapTurn.Minimum(new(width, 1080), sheet.Size.Y);
    float fit = MapTurn.FitScroll(frame, sheet, width, minimum);
    float fitLeft = c.X + minimum * (c.Y - fit - sheet.End.Y);
    float fitRight = c.X + minimum * (c.Y - fit - sheet.Position.Y);
    Check(Math.Abs(fitLeft - Math.Max(0, width / 2 - 960)) < .001f, "fit left edge");
    Check(Math.Abs(fitRight - width + fitLeft) < .001f, "fit right edge");
    foreach (float zoom in new[] { minimum, (minimum + 1) / 2, .99f, 1f })
    {
        var local = new Vector2(701, 916);
        Vector2? previous = null;
        for (int i = 0; i <= fps; ++i)
        {
            float angle = Mathf.Pi / 2 * i / fps;
            Vector2 scroll = new(0, 1445 - 2073f * i / fps);
            var anchor = MapTurn.Pivot(c, scroll, angle, 27, zoom);
            var tx = new Transform2D(angle, Vector2.One * zoom, 0, Vector2.Zero);
            tx.Origin = scroll + anchor - tx.BasisXform(anchor);
            var dot = tx * local;
            Check((tx.AffineInverse() * dot).DistanceTo(local) < .002f, "scaled pen and eraser");
            Check(Math.Abs(tx.BasisXform(new(0, 8)).Length() - 8 * zoom) < .0001f, "stroke thickness");
            var desired = c + zoom * ((local + scroll - c).Rotated(angle)
                + Vector2.Down * 27 * (1 - MathF.Cos(angle)));
            Check(desired.DistanceTo(dot) < .002f, "fixed zoom centre");
            float right = Mathf.Pi / 2;
            var fixedPivot = MapTurn.Pivot(c, scroll, right, 27, zoom);
            var movedDot = scroll + fixedPivot + zoom * (local - fixedPivot).Rotated(right);
            if (previous != null) Check(Math.Abs(previous.Value.Y - movedDot.Y) < .001f, "wheel Y drift");
            previous = movedDot;
        }
        foreach (bool start in new[] { true, false })
        {
            float y = start ? -4000 : 5000;
            for (int i = 0; i < fps * 2; i++) y = MapTurn.Rebound(y, frame, sheet, dt, zoom);
            float x = c.X + zoom * (c.Y - y - (start ? sheet.End.Y : sheet.Position.Y));
            Check(Math.Abs(x - (start ? frame.Position.X : frame.End.X)) < .005f, "scaled rebound");
        }
    }
    var turn = new MapTurn(false);
    Check(turn.Project(new(72, 38)) == 38, "vertical drag");
    turn.Toggle();
    for (int i = 0; i < fps; ++i)
    {
        turn.Step(dt);
        var pos = new Vector2(0, i * 33 - 600);
        var joined = new Vector2(460, 1125);
        var localPivot = MapTurn.Pivot(c, pos, turn.Angle, 0);
        Vector2 ToScreen(Vector2 q) => pos + localPivot + (q - localPivot).Rotated(turn.Angle);
        var centre = ToScreen(joined);
        var top = ToScreen(joined + (Vector2.Up * 47).Rotated(-turn.Angle));
        Check((top - centre).DistanceTo(Vector2.Up * 47) < .002f, "portrait above node");
        Check(ToScreen(localPivot).DistanceTo(c) < .001f, "stationary centre");
        var ink = new Vector2(210, 402);
        Check(((ToScreen(ink) - c).Rotated(-turn.Angle) + localPivot).DistanceTo(ink) < .003f, "ink");
    }
    float shift = MapTurn.Clearance(frame, c.X - 525, c.X + 458);
    var pivot = MapTurn.Pivot(c, Vector2.Zero, turn.Angle, shift);
    var moved = pivot + (c - pivot).Rotated(turn.Angle);
    Check(moved.DistanceTo(c + Vector2.Down * 27) < .001, "toolbar clearance without lateral drift");
    Check(turn.AtRest && Mathf.IsEqualApprox(turn.Project(new(72, 38)), -72), "horizontal drag");
    foreach (bool left in new[] { true, false })
    {
        float y = left ? -4000 : 5000;
        for (int i = 0; i < 2 * fps; ++i) y = MapTurn.Rebound(y, frame, paper, dt);
        var edge = c.X + c.Y - y - (left ? paper.End.Y : paper.Position.Y);
        Check(Math.Abs(edge - (left ? frame.Position.X : frame.End.X)) < .005, "return to frame");
    }
    for (int i = 0; i < 500; ++i)
    {
        float angle = turn.Angle;
        turn.Toggle();
        Check(turn.Angle == angle, "reversal jump");
        turn.Step(dt);
    }
    turn.Toggle();
    turn.Finish();
    Check(turn.Angle == 0, "restore");
}
Console.WriteLine("MapRotation OK: zoom, fit, scaled ink and axis lock, preferences, 5 widths x 4 frame rates, rotation, drag, ink, both limits, 10000 reversals.");
