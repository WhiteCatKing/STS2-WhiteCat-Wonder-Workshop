namespace OppressiveCombatUI.Modules.EncounterIntro;

internal readonly record struct Motion(float Scale, float Opacity, bool Finished)
{
    internal const ulong DelayMs = 2400, LimitMs = 5400;

    // Real time, independent of game speed, transitions and the action queue.
    internal static Motion At(float t)
    {
        const float hold = 1.62f, fade = .48f;
        if (t < 0) return new(1, 0, false);
        if (t >= hold + fade) return new(1, 0, true);
        float kick = MathF.Pow(Math.Max(0, 1 - t / .18f), 4);
        float exit = Math.Clamp((t - hold) / fade, 0, 1);
        float alpha = 1 - exit * exit * (3 - 2 * exit);
        return new(1 + .075f * kick + .016f * t + .04f * exit * exit, alpha, false);
    }
}
