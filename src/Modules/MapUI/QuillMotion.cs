using Godot;
using System;

namespace OppressiveCombatUI.Modules.MapUI;

// Angles are absolute deltas from the v6 pose, in screen coordinates.
internal readonly record struct Pose(float Pen, float Hand, float Arm);

internal sealed class QuillMotion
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
    private Vector2 previous, speed;
    private float phase;
    private bool started;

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
        float moving = Mathf.SmoothStep(12, 380, speed.Length());
        float target = previewLift ?? (down ? 0 : moving);
        float raised = lift.Follow(target, 18, dt);
        float follow = wrist.Follow(target, 12, dt);
        float touch = pressure.Follow(down ? 1 : 0, 28, dt);
        float sway = tail.Follow(2.6f * v.X - 6.2f * v.Y, 21, dt);
        float roll = palm.Follow(4.5f * v.X - 3.5f * v.Y, 17, dt);
        float drag = arm.Follow(8.4f * v.X - 3.2f * v.Y, 13, dt);
        phase = (phase + dt * Mathf.Tau / 4) % Mathf.Tau;
        float breath = MathF.Sin(phase) * (1 - .75f * raised);
        float harmonic = MathF.Sin(phase * 2);
        return new Pose(
            Mathf.DegToRad(-11.8f * raised + sway + 1.9f * touch - .72f * breath - .11f * harmonic),
            Mathf.DegToRad(-7.2f * raised + roll + 1.2f * touch - .44f * breath),
            Mathf.DegToRad(4.1f * follow + drag - .25f * breath + .09f * harmonic));
    }
}
