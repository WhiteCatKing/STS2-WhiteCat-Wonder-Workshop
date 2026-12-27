using Godot;
using MegaCrit.Sts2.Core.Nodes.Relics;

namespace OppressiveCombatUI.Modules.RelicGrid;

// Decorations are children of the original holders. Never change inventory order or ownership.
internal sealed class Tile : IDisposable
{
    public readonly Control Node;
    public readonly ulong Id;
    private readonly Control frame;
    private readonly Action<Tile,InputEvent> input;
    private readonly Action<Exception> fail;
    private readonly Vector2 scale;
    private readonly Color tint;
    private readonly Control.MouseBehaviorRecursiveEnum mouse;
    private readonly Control.FocusBehaviorRecursiveEnum focus;
    private Vector2 lastScale;
    private Color lastTint;
    private bool blocked, hover, held, marked;
    private float pulse;
    private Vector2 lastPosition, nativePosition;
    private readonly Node? parent;
    private bool placed;
    // Control stores margins in floats. Moving across the viewport can change a
    // 68 px size to 68.00008, even though no other script touched the holder.
    public static bool StandardSize(Control node) =>
        node.Size.DistanceSquaredTo(Vector2.One * Grid.NormalSize) < .25f * .25f;
    private bool Owned => placed && Node.Position.DistanceSquaredTo(lastPosition) < .01f * .01f;

    public Tile(Control node, Action<Tile,InputEvent> onInput, Action<Exception> onFail)
    {
        Node = node;
        parent = node.GetParent();
        nativePosition = node.Position;
        Id = node is NRelicInventoryHolder ? node.GetInstanceId() : 0;
        input = onInput;
        fail = onFail;
        scale = lastScale = node.Scale;
        tint = lastTint = node.Modulate;
        mouse = node.MouseBehaviorRecursive;
        focus = node.FocusBehaviorRecursive;
        frame = new Control { Name = "OcuSilver", MouseFilter = Control.MouseFilterEnum.Ignore,
            ShowBehindParent = true, Size = node.Size };
        node.AddChild(frame);
        frame.Draw += Paint;
        node.GuiInput += Handle;
        node.MouseEntered += Enter;
        node.MouseExited += Leave;
    }

    private void Handle(InputEvent e)
    {
        try { input(this,e); }
        catch (Exception ex) { fail(ex); }
    }

    private void Enter() { hover = true; frame.QueueRedraw(); }
    private void Leave() { hover = false; frame.QueueRedraw(); }
    public void Flash() => pulse = 1;

    // FlowContainer also sorts on resize and after relic acquisition. Remember its
    // real positions for a partial handoff, without queueing a sort over a foreign layout.
    public void CheckLayout(Control inventory, bool sorted)
    {
        if (Id == 0) return;
        if (Node.GetParent() != inventory || !StandardSize(Node) ||
            !Mathf.IsZeroApprox(Node.Rotation) ||
            !Node.Scale.IsEqualApprox(lastScale) && !Node.Scale.IsEqualApprox(Vector2.One))
            throw new InvalidOperationException($"Relic holder transform changed: {Node.Name} size {Node.Size}, scale {Node.Scale} (expected {lastScale}), rotation {Node.Rotation}");
        if (Owned) return;
        var p = Node.Position;
        if (placed && !sorted || p.X < 0 || p.Y < 0 ||
            p.DistanceSquaredTo((p / Grid.NormalSize).Round() * Grid.NormalSize) > .01f)
            throw new InvalidOperationException("Another mod is positioning relics");
        nativePosition = p;
    }

    public void Place(Vector2 position, float size, float openness, bool active, bool dragging, bool chosen, float dt)
    {
        var pos = position + Vector2.One * ((size - Grid.NormalSize) / 2);
        if (Node.Position.DistanceSquaredTo(pos) >= .000001f) Node.Position = pos;
        lastPosition = pos;
        placed = true;
        var target = scale * (size / Grid.NormalSize * (.32f + .68f * openness));
        if (lastScale != target)
        {
            Node.Scale = lastScale = target;
        }
        else if (target != Vector2.One && Node.Scale == Vector2.One) Node.Scale = target;
        if (lastTint.A != tint.A * openness)
        {
            if (Node.Modulate != lastTint) throw new InvalidOperationException("Relic opacity already controlled");
            Node.Modulate = lastTint = new Color(tint, tint.A * openness);
        }
        if (blocked == active)
        {
            blocked = !active;
            Node.MouseBehaviorRecursive = blocked ? Control.MouseBehaviorRecursiveEnum.Disabled : mouse;
            Node.FocusBehaviorRecursive = blocked ? Control.FocusBehaviorRecursiveEnum.Disabled : focus;
        }
        if (held != dragging || marked != chosen || pulse > 0)
        {
            held = dragging;
            marked = chosen;
            pulse = Math.Max(0,pulse - dt * 3.6f);
            frame.QueueRedraw();
        }
    }

    private void Paint()
    {
        try
        {
            var r = new Rect2(Vector2.Zero,frame.Size);
            float lit = held ? 1 : Math.Max(hover ? .55f : 0, pulse);
            frame.DrawRect(r,new Color(.035f,.074f,.105f, Id == 0 ? .89f : .56f));
            if (lit > 0)
            {
                frame.DrawRect(r,new Color(.52f,.9f,1,.22f*lit));
                frame.DrawRect(r.Grow(-3),new Color(.50f,.88f,1,.26f*lit),false,4);
            }
            var silver = new Color(.75f,.81f,.87f,.86f).Lerp(Colors.White,lit);
            frame.DrawRect(r.Grow(-.5f),silver,false,1);
            if (marked)
            {
                frame.DrawRect(r.Grow(-2),new Color(1,.70f,.15f,.19f));
                frame.DrawRect(r.Grow(-2),new Color(1,.83f,.38f),false,3);
            }
            if (pulse > 0)
            {
                var sweep = r.Grow(-1 - 11 * (1 - pulse));
                frame.DrawRect(sweep,new Color(.74f,.95f,1,.85f*pulse),false,1.5f);
            }
            if (Id == 0 || lit > 0)
            {
                float len = 6 + 6 * lit;
                foreach (var d in new Vector2[]{new(1,1),new(-1,1),new(1,-1),new(-1,-1)})
                {
                    var p = r.GetCenter() - d*(r.Size/2 - Vector2.One * 3);
                    frame.DrawLine(p,p + new Vector2(len*d.X,0),silver,1);
                    frame.DrawLine(p,p + new Vector2(0,len*d.Y),silver,1);
                }
            }
        }
        catch (Exception ex) { fail(ex); }
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(Node)) return;
        Node.GuiInput -= Handle;
        Node.MouseEntered -= Enter;
        Node.MouseExited -= Leave;
        if (GodotObject.IsInstanceValid(frame))
        {
            frame.Draw -= Paint;
            frame.QueueFree();
        }
        if (Id == 0) return;
        if (Node.GetParent() == parent && Owned) Node.Position = nativePosition;
        if (Node.Scale.IsEqualApprox(lastScale)) Node.Scale = scale;
        if (Node.Modulate == lastTint) Node.Modulate = tint;
        if (!blocked) return;
        if (Node.MouseBehaviorRecursive == Control.MouseBehaviorRecursiveEnum.Disabled) Node.MouseBehaviorRecursive = mouse;
        if (Node.FocusBehaviorRecursive == Control.FocusBehaviorRecursiveEnum.Disabled) Node.FocusBehaviorRecursive = focus;
    }
}
