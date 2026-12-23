using Godot;
using System;

namespace OppressiveCombatUI.Modules.MapUI;

internal readonly record struct HandPositions(Vector2? Quill, Vector2? Eraser);

// The source determines the two paths for the entire trip, including reversals.
// Only time is retained. Re-project on the live pointer and viewport every frame.
internal sealed class HandSwitch(bool initiallyErasing = false)
{
    internal const double Handoff = .2;
    internal const double Clearance = .04;
    private bool sourceIsLeft = initiallyErasing;
    private double elapsed;
    private bool previousErasing = initiallyErasing;

    internal HandPositions Sample(Rect2 bounds, Vector2 tip, bool erasing, double delta)
    {
        // The interval just measured belongs to the last observed tool.
        // A stall before a tool change must not advance the new animation.
        var points = Advance(bounds, tip, previousErasing, delta);
        previousErasing = erasing;
        return points;
    }

    internal HandPositions Advance(Rect2 bounds, Vector2 tip, bool erasing, double delta)
    {
        double dt = Math.Max(0, delta);
        elapsed += erasing == sourceIsLeft ? -dt : dt;
        if (elapsed >= Handoff + Clearance - 1e-9)
        {
            sourceIsLeft = erasing;
            elapsed = 0;
        }
        if (elapsed <= 1e-9)
        {
            elapsed = 0;
            return sourceIsLeft ? new(null, tip) : new(tip, null);
        }

        float scale = bounds.Size.Y / 1080f;
        float p = (float)Math.Min(1, elapsed / Handoff);
        float edge = sourceIsLeft ? bounds.End.X + 16 * scale : bounds.Position.X - 16 * scale;
        // Start down at full speed. Only ease the incoming hand as it lands.
        var entering = new Vector2(tip.X + (edge - tip.X) * (1 - p) * (1 - p), tip.Y);
        float distance = bounds.End.Y - tip.Y;
        float y = bounds.End.Y - distance * (1 - p);
        if (elapsed > Handoff)
        {
            // Match the speed at the bottom, then clear even the raised feather.
            float t = (float)((elapsed - Handoff) / Clearance);
            float initial = (float)(Clearance / Handoff) * distance;
            y = bounds.End.Y + t * (initial + (Math.Max(initial, 320 * scale) - initial) * t);
        }
        var leaving = new Vector2(tip.X, y);
        return sourceIsLeft ? new(entering, leaving) : new(leaving, entering);
    }
}
