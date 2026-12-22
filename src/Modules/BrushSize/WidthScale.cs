namespace OppressiveCombatUI.Modules.BrushSize;

internal static class WidthScale
{
    public static float Position(float t) => Math.Abs(t - .25f) < .015f ? .25f : Math.Clamp(t, 0, 1);

    public static float At(float t)
    {
        if (t <= .25f) return .375f + 2.5f * t;
        float x = (t - .25f) / .75f;
        return 1 + x * (1.875f + 3.125f * x);
    }
}
