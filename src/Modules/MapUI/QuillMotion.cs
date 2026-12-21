using Godot;
using System;

namespace OppressiveCombatUI.Modules.MapUI;

// Angles are absolute deltas from the v6 pose, in screen coordinates.
internal readonly record struct Pose(float Pen, float Hand, float Arm, float Pressure, Vector4 Fingers);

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
    private Spring index, middle, ring, little;
    private float hold;
    private Vector2 previous, speed;
    internal static bool Pressing(bool left, bool right) => left || right;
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
        // A brief tap must still read as a squeeze. Stagger the supporting fingers.
        hold = down ? .095f : Math.Max(0, hold - dt);
        float press = hold > 0 ? 1 : 0;
        float touch = pressure.Follow(press, press > 0 ? 44 : 25, dt);
        float pinch = index.Follow(press, 35, dt);
        float brace = middle.Follow(press, 28, dt);
        float curl = ring.Follow(press, 22, dt);
        float tuck = little.Follow(press, 17, dt);
        float sway = tail.Follow(2.6f * v.X - 6.2f * v.Y, 21, dt);
        float roll = palm.Follow(4.5f * v.X - 3.5f * v.Y, 17, dt);
        float drag = arm.Follow(8.4f * v.X - 3.2f * v.Y, 13, dt);
        phase = (phase + dt * Mathf.Tau / 4) % Mathf.Tau;
        float breath = MathF.Sin(phase) * (1 - .75f * raised);
        float harmonic = MathF.Sin(phase * 2);
        return new Pose(
            Mathf.DegToRad(-11.8f * raised + sway + 1.9f * touch - .72f * breath - .11f * harmonic),
            Mathf.DegToRad(-7.2f * raised + roll + .47f * touch - .44f * breath),
            Mathf.DegToRad(4.1f * follow + drag - .25f * breath + .09f * harmonic), touch,
            new Vector4(pinch + .075f * breath,
                brace + .13f * MathF.Sin(phase - .45f) - .12f * raised - .06f * roll,
                curl + .18f * MathF.Sin(phase - .92f) - .19f * raised - .07f * drag,
                tuck + .23f * MathF.Sin(phase - 1.41f) - .21f * follow - .08f * drag));
    }
}
