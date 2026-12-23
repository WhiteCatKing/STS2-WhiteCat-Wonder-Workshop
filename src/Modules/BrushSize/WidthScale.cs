namespace OppressiveCombatUI.Modules.BrushSize;

internal static class WidthScale
{
    public static float At(float position)
    {
        float x = Math.Clamp(position, 0f, 1f);
        return 1 + x * (1.875f + 3.125f * x);
    }
}
