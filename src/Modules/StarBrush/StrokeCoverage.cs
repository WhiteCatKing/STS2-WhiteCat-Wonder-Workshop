using Godot;
using OppressiveCombatUI.Core;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.StarBrush;

// One local, transparent drawing surface per player. Native lines only supply
// coordinates and order. Skin shaders, gradients, particles and widths never
// enter this surface. Erasers replay in order, so later ink can fill a gap.
internal sealed class StrokeCoverage(SubViewport ink, PackedScene pen, PackedScene rubber, BrushPresentation brush) : IDisposable
{
    private readonly SubViewport surface = new()
    {
        Name = "OCU_StrokeCoverage", Disable3D = true, TransparentBg = true, GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
    };
    private sealed record Stroke(Line2D Source, Line2D Copy, bool Eraser)
    {
        public int Count { get; private set; }
        private int tip = -1;

        public void Update(RiftEffects effects, bool live)
        {
            var points = Source.Points;
            Count = points.Length;
            // The game seeds each line with an artificial half-texel vertical
            // segment. Drop it only from the local outline, including on replay.
            if (!Eraser && points.Length > 1)
            {
                int next = 1;
                for (int i = 1; i < points.Length; i++)
                {
                    if (i == 1 && (points[1] - points[0]).DistanceSquaredTo(new Vector2(0, .5f)) < .00001f)
                        continue;
                    if (points[next - 1].DistanceSquaredTo(points[i]) > .00001f)
                        points[next++] = points[i];
                }
                Array.Resize(ref points, next);
            }
            if (Eraser) effects.Reset();
            else if (!live || points.Length <= tip) tip = points.Length - 1;
            else tip = effects.Stroke(points, tip);
            Copy.Points = points;
            Copy.QueueRedraw();
        }

        public void DrawDot()
        {
            if (Copy.GetPointCount() == 1)
                Copy.DrawCircle(Copy.GetPointPosition(0), Copy.Width / 2, Colors.White);
        }
    }
    private readonly List<Stroke> strokes = [];
    private bool subscribed;
    private bool changed = true;
    private bool redrawPending;

    public Texture2D Mount(Node parent)
    {
        parent.AddChild(surface);
        ink.ChildOrderChanged += Invalidate;
        subscribed = true;
        return surface.GetTexture();
    }

    private void Invalidate() => changed = true;

    private bool first = true;
    private Func<Line2D, float>? factor;

    public void Update(RiftEffects effects)
    {
        if (factor != brush.WidthFactor)
        {
            factor = brush.WidthFactor;
            Trim(0);
            first = changed = true;
        }
        // One coverage texel per map pixel, independent of map rotation and zoom.
        var size = ink.Size * 2;
        bool dirty = surface.Size != size;
        bool replay = first || dirty;
        first = false;
        if (dirty)
        {
            surface.Size = size;
            surface.CanvasTransform = Transform2D.Identity.Scaled(Vector2.One * 2);
        }
        if (changed)
        {
            changed = false;
            dirty = true;
            int index = 0;
            for (int i = 0; i < ink.GetChildCount(); i++)
            {
                if (ink.GetChild(i) is not Line2D line || line.IsQueuedForDeletion()) continue;
                if (index >= strokes.Count || strokes[index].Source != line)
                {
                    replay |= index < strokes.Count;
                    Trim(index);
                    var scene = line.SceneFilePath == rubber.ResourcePath ? rubber : pen;
                    var copy = scene.Instantiate<Line2D>();
                    copy.Position = Vector2.Zero;
                    copy.DefaultColor = Colors.White;
                    var stroke = new Stroke(line, copy, scene == rubber);
                    if (!stroke.Eraser)
                    {
                        copy.Texture = null;
                        copy.Material = null;
                        copy.Gradient = null;
                        copy.WidthCurve = null;
                        copy.Width *= BrushPresentation.SolidWidth * (factor?.Invoke(line) ?? 1);
                        copy.BeginCapMode = copy.EndCapMode = Line2D.LineCapMode.Round;
                        copy.JointMode = Line2D.LineJointMode.Round;
                        copy.RoundPrecision = 32;
                        copy.Antialiased = false;
                        copy.Draw += stroke.DrawDot;
                    }
                    stroke.Update(effects, !replay);
                    surface.AddChild(copy);
                    strokes.Add(stroke);
                }
                else Sync(index, effects, ref replay);
                index++;
            }
            replay |= index < strokes.Count;
            Trim(index);
        }
        // The game appends points to one active line at the end of each player's list.
        else if (strokes.Count != 0) dirty |= Sync(strokes.Count - 1, effects, ref replay);

        if (replay) effects.Reset();

        // FramePreDraw can run after Godot has submitted this frame's Line2D mesh.
        // Keep the next render too, then reuse the finished mask while idle.
        if (dirty || redrawPending) surface.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        redrawPending = dirty;
    }

    private bool Sync(int index, RiftEffects effects, ref bool replay)
    {
        var stroke = strokes[index];
        int count = stroke.Source.GetPointCount();
        if (count == stroke.Count) return false;
        replay |= count < stroke.Count;
        stroke.Update(effects, !replay);
        return true;
    }

    private void Trim(int count)
    {
        for (int i = strokes.Count - 1; i >= count; i--)
        {
            if (!strokes[i].Eraser) strokes[i].Copy.Draw -= strokes[i].DrawDot;
            strokes[i].Copy.Hide();
            strokes[i].Copy.QueueFree();
            strokes.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        if (subscribed && IsInstanceValid(ink)) ink.ChildOrderChanged -= Invalidate;
        subscribed = false;
        if (IsInstanceValid(surface)) surface.QueueFree();
        strokes.Clear();
    }
}
