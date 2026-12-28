namespace OppressiveCombatUI.Modules.BossHealthBar;

// Positions are relative to the middle of this enemy's segment, in HUD units.
internal readonly record struct ValueLayout(float LabelX, float LabelScale, float ShieldX, float ShieldHeight)
{
    internal static ValueLayout Measure(float width, float height, float text, float aspect)
    {
        float usable = width * .96f;
        float target = height * 1.46f;
        float shield = target * aspect;
        float gap = text > 0 ? height * .18f : 0;
        float scale = Math.Min(1, usable / Math.Max(.001f, text + gap + shield));
        float labelX = text > 0 ? Math.Max(0, (shield + gap + text * .5f) * scale - usable * .5f) : 0;
        float shieldX = text > 0 ? labelX - (text * .5f + gap + shield * .5f) * scale : 0;
        return new(labelX, scale, shieldX, target * scale);
    }
}
