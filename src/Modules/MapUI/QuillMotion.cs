using Godot;
using System;

namespace OppressiveCombatUI.Modules.MapUI;

// Angles are absolute deltas from the v6 pose, in screen coordinates.
internal readonly record struct Pose(float Pen, float Hand, float Arm, float Pressure, Vector4 Fingers);

internal sealed class QuillMotion(bool mirrored = false)
{
    private struct Spring
    {
        private float value, rate;

        // Exact critically damped step, stable even on a slow frame.
        public float Follow(float target, float frequency, float dt)
        {
            float x = value - target, k = rate + frequency * x;
            float falloff = MathF.Exp(-frequency * dt);
            rate = (rate - frequency * k * dt) * falloff;
            return value = target + (x + k * dt) * falloff;
        }
    }

    private Spring lift, wrist, tail, palm, arm, pressure;
    private Spring index;
    private float hold;
    private Vector2 previous, speed;
    internal static bool Pressing(bool left, bool right) => left || right;
    private float phase;
    private bool started;

    private Rect2 lastBounds;
    // Project each axis independently onto the visible pixel range. Keep
    // fractional in-window coordinates exact, including on scaled displays.
    internal (Vector2 Tip, Pose Pose) Track(Rect2 bounds, Vector2 raw, float scale, double delta,
        bool down, float? previewLift = null)
    {
        if (bounds != lastBounds) started = false;
        lastBounds = bounds;
        bool inside = bounds.HasPoint(raw);
        Vector2 tip = raw;
        if (!inside)
        {
            for (int axis = 0; axis < 2; axis++)
            {
                float min = bounds.Position[axis], end = bounds.End[axis];
                if (raw[axis] < min) tip[axis] = min;
                else if (raw[axis] >= end) tip[axis] = Math.Max(min, end - 1);
            }
        }
        // Motion along the edge drives the wrist. Moving farther away from
        // the same edge adds no velocity, and desktop clicks never grip.
        return (tip, Step(tip, scale, delta, inside && down, inside ? previewLift : null));
    }

    public Pose Step(Vector2 pointer, float scale, double delta, bool down, float? previewLift = null)
    {
        float dt = Math.Clamp((float)delta, .001f, .08f);
        Vector2 travel = (pointer - previous) / scale;
        previous = pointer;
        if (!started || delta > .15 || travel.LengthSquared() > 640 * 640)
        {
            speed = Vector2.Zero;
            travel = Vector2.Zero;
            started = true;
        }
        speed = speed.Lerp((travel / dt).LimitLength(3200), 1 - MathF.Exp(-25 * dt));
        Vector2 v = speed / (1050 + speed.Length());
        if (mirrored) v.X = -v.X;
        float moving = Mathf.SmoothStep(12, 380, speed.Length());
        float target = previewLift ?? (down ? 0 : moving);
        float raised = lift.Follow(target, 18, dt);
        float follow = wrist.Follow(target, 12, dt);
        // Keep the pinch visible for very short taps.
        hold = down ? .095f : Math.Max(0, hold - dt);
        float press = hold > 0 ? 1 : 0;
        float touch = pressure.Follow(press, press > 0 ? 44 : 25, dt);
        float pinch = index.Follow(press, 35, dt);
        float sway = tail.Follow(2.6f * v.X - 6.2f * v.Y, 21, dt);
        float roll = palm.Follow(4.5f * v.X - 3.5f * v.Y, 17, dt);
        float drag = arm.Follow(8.4f * v.X - 3.2f * v.Y, 13, dt);
        phase = (phase + dt * Mathf.Tau / 4) % Mathf.Tau;
        float breath = MathF.Sin(phase) * (1 - .75f * raised);
        float harmonic = MathF.Sin(phase * 2);
        return new Pose(
            Mathf.DegToRad(-11.8f * raised + sway + .82f * touch - .72f * breath - .11f * harmonic),
            Mathf.DegToRad(-7.2f * raised + roll + .15f * touch - .44f * breath),
            Mathf.DegToRad(4.1f * follow + drag - .25f * breath + .09f * harmonic), touch,
            // The three supporting fingers run on the clock alone, even during a long press.
            new Vector4(pinch,
                .19f * MathF.Sin(phase - .45f),
                .22f * MathF.Sin(phase - .92f),
                .24f * MathF.Sin(phase - 1.41f)));
    }
}
