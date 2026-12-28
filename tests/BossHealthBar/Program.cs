using OppressiveCombatUI.Modules.BossHealthBar;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

static void Expect(int max, int hp, int poison, int doom, HealthSegments expected)
{
    var actual = HealthSegments.Measure(2022, max, hp, poison, doom);
    Check(actual == expected, $"Expected {expected}, got {actual}");
}

Expect(66, 62, 2, 0, new(0, 1838, 1899));
Expect(66, 2, 27, 0, new(0, 0, 61));
Expect(66, 58, 0, 0, new(0, 1777, 1777));
Expect(240, 62, 0, 61, new(514, 522, 522));
Expect(240, 3, 1, 1, new(8, 17, 25));
Expect(240, 3, 1, 2, new(17, 17, 25));
Expect(240, 3, 1, int.MaxValue, new(17, 17, 25));
Expect(240, 1, 1, 1, new(0, 0, 8));
Expect(240, 0, 1, 1, default);
Expect(0, 100, 1, 1, default);
Expect(int.MaxValue, int.MaxValue, 0, int.MaxValue - 1, new(2021, 2022, 2022));

// Waterfall Giant's final phase still uses a finite HP pool.
Expect(999_999_999, 999_999_999, 0, 0, new(0, 2022, 2022));
Expect(999_999_999, 999_999_922, 0, 0, new(0, 2022, 2022));
Expect(999_999_999, 500_000_000, 0, 0, new(0, 1011, 1011));

int count = 0;
foreach (int width in new[] { 1, 2, 3, 37, 379, 1009, 1514, 2022, 3028 })
foreach (int max in new[] { 3, 66, 240, 999 })
for (int hp = 1; hp <= max; hp++)
foreach (int poison in new[] { 0, 1, hp / 3, hp - 1, hp, hp + 1 })
foreach (int doom in new[] { 0, 1, hp / 4, hp - poison - 1, hp - poison, hp + 1 })
{
    int safe = hp - Math.Min(hp, poison);
    int purple = Math.Clamp(doom, 0, safe);
    var (a, b, end) = HealthSegments.Measure(width, max, hp, poison, doom);
    Check(0 <= a && a <= b && b <= end && end <= width, "unbounded or inverted");
    Check((b > a) == (safe > purple), "wrong surviving HP");
    Check(poison != 0 || b == end, "unexpected poison");
    Check(purple != 0 || a == 0, "unexpected doom");
    Check(end == Math.Max(1, (int)Math.Round(width * (double)hp / max, MidpointRounding.AwayFromZero)), "wrong end");
    if (width >= max)
    {
        Check(Math.Abs(a - width * (double)purple / max) <= .500001, "wrong doom boundary");
        Check(Math.Abs(b - width * (double)safe / max) <= .500001, "wrong poison boundary");
    }
    count++;
}
Console.WriteLine($"BossHealthBar OK: 14 targeted cases and {count} boundary checks");

foreach (float width in new float[] { 18, 70, 124, 170, 220, 980, 1040 })
foreach (float height in new float[] { 21, 31.5f, 42 })
foreach (float text in new float[] { 0, 48, 113, 250 })
foreach (float aspect in new float[] { .8f, 1, 1.5f })
{
    var value = ValueLayout.Measure(width, height, text, aspect);
    float left = value.ShieldX - aspect * value.ShieldHeight / 2;
    float right = value.ShieldX + aspect * value.ShieldHeight / 2;
    Check(left >= -width / 2 && right <= width / 2, "shield crossed segment");
    Check(value.LabelX + text * value.LabelScale / 2 <= width / 2, "health crossed segment");
    if (text > 0) Check(right < value.LabelX - text * value.LabelScale / 2, "shield covered health");
    else Check(value.ShieldX == 0, "hidden health left a gap");
    if (width >= 980) Check(value.ShieldHeight > height * 1.4f && value.LabelX == 0, "normal shield size");
}
Console.WriteLine("Shield layout OK: 252 cases");
