namespace OppressiveCombatUI.Modules.BossHealthBar;

// Cumulative boundaries in output pixels, including the two end caps.
// Poison resolves first. Doom can only cover what remains after poison.
internal readonly record struct HealthSegments(int DoomEnd, int PoisonStart, int HpEnd)
{
    public static HealthSegments Measure(int width, int max, int hp, int poison, int doom)
    {
        if (width <= 0 || max <= 0 || hp <= 0) return default;
        hp = Math.Min(hp, max);
        int safeEnd = hp - Math.Clamp(poison, 0, hp);
        doom = Math.Clamp(doom, 0, safeEnd);

        // Round each shared boundary once. Preserve a visible sliver for
        // nonempty runs where the display has enough pixels to separate them.
        int Edge(int amount) => (int)(((long)amount * width + max / 2) / max);
        int end = Math.Max(1, Edge(hp));
        int left = Edge(doom), right = Edge(safeEnd);
        int purple = doom > 0 ? 1 : 0;
        int green = hp > safeEnd ? 1 : 0;
        int middle = safeEnd > doom ? 1 : 0;
        if (end >= purple + middle + green)
        {
            left = Math.Clamp(left, purple, end - green - middle);
            right = middle == 0 ? left : Math.Clamp(right, left + middle, end - green);
        }
        else if (middle != 0)
        {
            // Never turn a surviving target completely purple or green.
            left = Math.Min(left, end - 1);
            right = Math.Max(right, left + 1);
        }
        else if (safeEnd == 0) right = 0;
        else if (safeEnd == hp) left = right = end;
        return new(left, right, end);
    }
}
