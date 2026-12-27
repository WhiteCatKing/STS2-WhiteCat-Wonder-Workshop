using Godot;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace OppressiveCombatUI.Modules.RelicGrid;

internal sealed class GridView(NRelicInventory inventory, Action<Exception> fail) : IDisposable
{
    public NRelicInventory Inventory => inventory;
    private Grid grid = new();
    private readonly LayoutHistory? history = RunLayout.Open();
    private Dictionary<string,ulong>? identities;
    private readonly Dictionary<ulong,Tile> tiles = [];
    private readonly Control bag = new() { Name = "OcuRelicBag", MouseFilter = Control.MouseFilterEnum.Stop,
        MouseDefaultCursorShape = Control.CursorShape.Drag, Size = Vector2.One * Grid.NormalSize,
        PivotOffset = Vector2.One * (Grid.NormalSize / 2) };
    private const float DragThresholdSquared = 25;
    private readonly HashSet<ulong> selected = [], preview = [];
    private readonly Panel marquee = new() { Name = "OcuRelicSelection", Visible = false,
        MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Window window = inventory.GetWindow();
    private bool boxing, clearPending;
    private Tile? boxSource;
    private Tile? pressed;
    private HashSet<ulong>? moving;
    private List<Vector2I>? targets;
    private (Vector2 Min,Vector2 Max) limits;
    private Vector2 down, delta;
    private Vector2I snap;
    private float stripY;
    private float settling, open = 1;
    private bool folded, dirty = true, sorted = true, visible, disposed;

    public void Start()
    {
        var parent = inventory.GetParent<Control>();
        if (inventory.ClipContents || parent.HasNode(bag.Name.ToString()))
            throw new InvalidOperationException("Relic inventory layout unavailable");
        parent.AddChild(bag);
        parent.MoveChild(bag,inventory.GetIndex()+1);
        var title = new Label { Text = "背包", MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = bag.Size, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size",21);
        title.AddThemeConstantOverride("outline_size",4);
        title.AddThemeColorOverride("font_outline_color",new Color("071522"));
        bag.AddChild(title);
        tiles.Add(0,new Tile(bag,Input,fail));
        var style = new StyleBoxFlat { BgColor = new Color(1,.78f,.28f,.14f),
            BorderColor = new Color(1,.87f,.51f,.96f) };
        style.SetBorderWidthAll(1);
        marquee.AddThemeStyleboxOverride("panel",style);
        parent.AddChild(marquee);
        parent.MoveChild(marquee,bag.GetIndex()+1);
        window.WindowInput += Observe;
        window.FocusExited += ResetInput;
        inventory.RelicsChanged += Changed;
        inventory.SortChildren += Sorted;
        inventory.ItemRectChanged += StripMoved;
        inventory.Draw += Preview;
    }

    private void StripMoved()
    {
        // Native tweens run after ProcessFrame. Keep open relics aligned with the
        // stationary bag without changing the inventory's own animation or focus.
        if (disposed || dirty || open == 0 || !inventory.IsInsideTree() ||
            inventory.IsQueuedForDeletion() || inventory.Position.Y == stripY) return;
        try { Layout(0); }
        catch (Exception ex) { fail(ex); }
    }

    private void Sorted()
    {
        if (disposed || !inventory.IsInsideTree()) return;
        sorted = true;
        // Apply the grid before rendering. A native sort must not flash a row over the HUD.
        try { Layout(0); }
        catch (Exception ex) { fail(ex); }
    }
    private void Changed() => dirty = true;

    private void Sync(Vector2 screen)
    {
        Cancel();
        var holders = inventory.RelicNodes;
        var next = LayoutHistory.Index(holders.Select(h =>
            (h.GetInstanceId(), h.Relic.Model.Id.ToString(), h.Relic.Model.FloorAddedToDeck)));
        if (identities == null && history != null)
        {
            grid = history.Load(screen,next,out folded) ?? grid;
            open = folded ? 0 : 1;
        }
        identities = next;
        var live = holders.Select(h => h.GetInstanceId()).ToHashSet();
        foreach (var id in tiles.Keys.Where(id => id != 0 && !live.Contains(id)).ToArray())
        {
            selected.Remove(id);
            tiles[id].Dispose();
            tiles.Remove(id);
            grid.Remove(id);
        }
        grid.Resize(screen,holders.Count + 1);
        foreach (var h in holders)
        {
            var id = h.GetInstanceId();
            if (tiles.ContainsKey(id)) continue;
            if (h.GetParent() != inventory || h.GetChildCount() == 0 ||
                !Tile.StandardSize(h) || !h.Scale.IsEqualApprox(Vector2.One) ||
                !Mathf.IsZeroApprox(h.Rotation) || h.HasNode("OcuSilver"))
                throw new InvalidOperationException("Relic holder layout already customized");
            if (!grid.Cells.ContainsKey(id)) grid.Add(id);
            var tile = new Tile(h,Input,fail);
            tiles.Add(id,tile);
            tile.Flash();
        }
        dirty = false;
        Remember();
    }

    private void Remember()
    {
        if (identities != null && !MegaCrit.Sts2.Core.Runs.RunManager.Instance.IsCleaningUp)
            history?.Remember(grid,identities,folded);
    }

    public void Tick()
    {
        if (clearPending)
        {
            selected.Clear();
            clearPending = false;
        }
        Layout(Math.Min(.05f,(float)inventory.GetProcessDeltaTime()));
    }

    private void Layout(float dt)
    {
        var screen = inventory.GetViewportRect().Size;
        if (screen.X <= 0 || screen.Y <= 0) return;
        if (dirty || screen != grid.Screen || inventory.RelicNodes.Count+1 != tiles.Count)
            Sync(screen);
        if (inventory.ClipContents || inventory.GetParent() != bag.GetParent() ||
            !inventory.GetGlobalTransform().Scale.IsEqualApprox(Vector2.One) ||
            !Mathf.IsEqualApprox(inventory.Position.X,inventory.GetDefaultPosition().X) ||
            inventory.Position.Y > inventory.GetDefaultPosition().Y + .5f)
            throw new InvalidOperationException("Inventory layout replaced");
        // The bag is a sibling of the native strip. Its slide-out animation can
        // leave the strip above the viewport across a reload. Only the HUD owns
        // the bag's visibility. Expanded holders already compensate for that offset.
        stripY = inventory.Position.Y;
        bool now = bag.IsVisibleInTree();
        if (now != visible) ResetInput();
        visible = now;
        foreach (var tile in tiles.Values) tile.CheckLayout(inventory,sorted);
        open = Mathf.MoveToward(open, folded ? 0 : 1, dt * 3.6f);
        settling = Math.Max(0,settling - dt * 6.25f);
        if (settling == 0 && pressed == null) moving = null;
        var offset = pressed != null ? delta : delta * (settling*settling*settling);
        var basePosition = grid.Origin - inventory.GlobalPosition;
        foreach (var (id,tile) in tiles)
        {
            var cell = (Vector2)grid.Cells[id];
            var t = id == 0 ? 1 : Mathf.Clamp(open*1.3f - Math.Min(.30f,cell.Length()*.034f),0,1);
            var ease = 1 - (1-t)*(1-t)*(1-t);
            bool carried = moving?.Contains(id) == true;
            var position = (id == 0 ? grid.Origin - bag.GetParent<Control>().GlobalPosition : basePosition)
                + cell * (grid.Step * ease) + (carried ? offset : Vector2.Zero);
            tile.Place(position,grid.Step,visible ? ease : 0, visible && (id == 0 || open == 1),
                       carried && pressed != null,selected.Contains(id) || preview.Contains(id),dt);
        }
        sorted = false;
    }

    // Window observation never consumes an event. Let the original holder's
    // GuiInput claim a left press before clearing selection on the next tick.
    private void Observe(InputEvent e)
    {
        if (disposed || !visible || dirty || open < 1 || pressed != null) return;
        try
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                clearPending = selected.Count > 0;
                EndBox();
            }
            if (e is not InputEventMouse mouse) return;
            if (boxing && boxSource == null)
            {
                UpdateBox(mouse,window.GetFinalTransform().AffineInverse() * mouse.Position);
                return;
            }
            // Start in an empty margin or hole only if no other control owns it.
            if (boxing || e is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) return;
            var hit = window.GuiGetHoveredControl();
            if (hit != null && hit != inventory && hit != NCombatRoom.Instance?.BackCombatVfxContainer) return;
            // Window events use window pixels. GuiInput uses logical viewport coordinates.
            var point = window.GetFinalTransform().AffineInverse() * mouse.Position;
            foreach (var item in tiles.Values)
                if (item.Node.GetGlobalRect().Grow(grid.Step * .5f).HasPoint(point))
                {
                    BeginBox(null,point);
                    break;
                }
        }
        catch (Exception ex) { fail(ex); }
    }

    private void BeginBox(Tile? tile, Vector2 point)
    {
        boxing = true;
        boxSource = tile;
        down = point;
    }

    private void UpdateBox(InputEventMouse mouse, Vector2 point)
    {
        bool release = mouse is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false };
        if (!release && mouse is not InputEventMouseMotion) return;
        if (marquee.Visible || down.DistanceSquaredTo(point) >= DragThresholdSquared)
        {
            if (!marquee.Visible && boxSource is { Id: not 0 }) NHoverTipSet.Remove(boxSource.Node);
            var rect = new Rect2(down,point - down).Abs();
            rect.Size = rect.Size.Max(Vector2.One);
            marquee.GlobalPosition = rect.Position;
            marquee.Size = rect.Size;
            marquee.Visible = true;
            preview.Clear();
            foreach (var (id,item) in tiles)
                if (id != 0 && rect.Intersects(item.Node.GetGlobalRect())) preview.Add(id);
        }
        if (!release) return;
        if (marquee.Visible) selected.UnionWith(preview);
        else if (boxSource is { Id: not 0 } source && !selected.Remove(source.Id))
            selected.Add(source.Id);
        EndBox();
    }

    private void EndBox()
    {
        boxing = false;
        boxSource = null;
        preview.Clear();
        marquee.Visible = false;
    }

    private void ResetInput()
    {
        if (disposed) return;
        try
        {
            Cancel();
            selected.Clear();
            clearPending = false;
        }
        catch (Exception ex) { fail(ex); }
    }

    private void Input(Tile tile, InputEvent e)
    {
        if (disposed || !visible || dirty) return;
        if (open == 1 && pressed == null && e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right)
        {
            BeginBox(tile,right.GlobalPosition);
            tile.Node.AcceptEvent();
            return;
        }
        if (boxing && tile == boxSource && e is InputEventMouse drag &&
            (drag is InputEventMouseMotion or InputEventMouseButton { ButtonIndex: MouseButton.Right }))
        {
            UpdateBox(drag,drag.GlobalPosition);
            tile.Node.AcceptEvent();
            return;
        }
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button)
        {
            if (pressed != null || tile.Id != 0 && open < 1) return;
            Cancel();
            clearPending = false;
            if (!selected.Contains(tile.Id)) selected.Clear();
            pressed = tile;
            down = button.GlobalPosition;
            tile.Flash();
            if (tile.Id == 0) bag.AcceptEvent();
            return;
        }
        if (tile != pressed || e is not InputEventMouse mouse) return;
        bool released = e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false };
        if (e is not InputEventMouseMotion && !released) return;
        var displacement = mouse.GlobalPosition - down;
        if (moving == null && displacement.LengthSquared() >= DragThresholdSquared)
        {
            moving = grid.Lift(tile.Id,selected);
            limits = grid.Motion(moving);
            if (tile.Id != 0)
            {
                // Cancel only this button's pending inspection after crossing the drag threshold.
                tile.Node.Set(NClickableControl.PropertyName._isPressed,false);
                NHoverTipSet.Remove(tile.Node);
                targets = grid.Targets(moving);
            }
        }
        if (moving != null)
        {
            delta = displacement.Clamp(limits.Min,limits.Max);
            if (targets != null)
            {
                snap = grid.Nearest(targets,delta);
                inventory.QueueRedraw();
            }
            tile.Node.AcceptEvent();
        }
        if (!released) return;
        if (moving == null)
        {
            if (tile.Id == 0)
            {
                folded = !folded;
                bag.AcceptEvent();
                tile.Flash();
            }
        }
        else
        {
            if (tile.Id == 0) { grid.MoveBag(delta); delta = Vector2.Zero; }
            else
            {
                grid.Translate(moving,snap);
                delta -= (Vector2)snap * grid.Step;
                settling = 1;
            }
            foreach (var id in moving) tiles[id].Flash();
        }
        if (moving != null || tile.Id == 0) Remember();
        pressed = null;
        targets = null;
        inventory.QueueRedraw();
    }

    private void Cancel()
    {
        EndBox();
        if (targets != null) inventory.QueueRedraw();
        pressed = null;
        moving = null;
        targets = null;
        delta = Vector2.Zero;
        settling = 0;
    }

    private void Preview()
    {
        if (targets == null || moving == null || disposed) return;
        try
        {
            foreach (var id in moving)
            {
                var p = grid.Origin - inventory.GlobalPosition + (Vector2)(grid.Cells[id]+snap)*grid.Step;
                var r = new Rect2(p,Vector2.One*grid.Step).Grow(-1);
                inventory.DrawRect(r,new Color(.4f,.85f,1,.2f));
                inventory.DrawRect(r,new Color(.6f,.94f,1,.95f),false,2);
            }
        }
        catch (Exception ex) { fail(ex); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (GodotObject.IsInstanceValid(window))
        {
            window.WindowInput -= Observe;
            window.FocusExited -= ResetInput;
        }
        if (GodotObject.IsInstanceValid(marquee)) marquee.QueueFree();
        var live = GodotObject.IsInstanceValid(inventory);
        if (live)
        {
            inventory.RelicsChanged -= Changed;
            inventory.SortChildren -= Sorted;
            inventory.ItemRectChanged -= StripMoved;
            inventory.Draw -= Preview;
            inventory.QueueRedraw();
        }
        foreach (var tile in tiles.Values) tile.Dispose();
        tiles.Clear();
        if (GodotObject.IsInstanceValid(bag)) bag.QueueFree();
    }
}
