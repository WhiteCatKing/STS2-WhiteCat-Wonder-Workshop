using Godot;
using OppressiveCombatUI.Modules.RelicGrid;

static void Check(bool ok,string message)
{
    if (!ok) throw new Exception(message);
}

static void Verify(Grid g)
{
    var cells = g.Cells.Values.ToHashSet();
    Check(cells.Count == g.Cells.Count, "overlap");
    var connected = new HashSet<Vector2I> { Vector2I.Zero };
    while (true)
    {
        var n = connected.Count;
        foreach (var p in cells)
        {
            var corner = g.Origin + (Vector2)p * g.Step;
            var end = corner + Vector2.One*g.Step;
            Check(corner.X >= -.001f && corner.Y >= -.001f && end.X <= g.Screen.X+.001f
                && end.Y <= g.Screen.Y+.001f, "off screen");
            if (connected.Any(q => p.DistanceSquaredTo(q) <= 2)) connected.Add(p);
        }
        if (connected.Count == n) break;
    }
    Check(cells.SetEquals(connected), "disconnected");
}

var grid = new Grid();
grid.Resize(new(1920,1080),8);
for (ulong i=1; i<=7; i++) grid.Add(i);
Check(grid.Cells[7] == new Vector2I(7,0), "initial row");
var branch = grid.Lift(3);
Check(branch.SetEquals([3,4,5,6,7]), "branch");
var destinations = grid.Targets(branch);
Check(grid.Nearest(destinations,new(0,168)) == Vector2I.Down, "diagonal snap");
Check(!destinations.Contains(Vector2I.Left), "occupied");
grid.Translate(branch,Vector2I.Down);
grid.Cells[7] = new(2,1);
Check(grid.Lift(2).SetEquals([2]), "alternate diagonal route");
grid.Remove(7);
grid.Remove(2);
Verify(grid);

var order = new Grid();
order.Resize(new(350,350),9);
order.MoveBag(new Vector2(136,136) - order.Origin);
Vector2I[] expected = [new(1,0),new(2,0),new(0,1),new(1,1),new(2,1),new(0,2),new(1,2),new(2,2),
    new(0,-1),new(1,-1),new(2,-1),new(0,-2),new(1,-2),new(2,-2),
    new(-1,0),new(-2,0),new(-1,1),new(-2,1),new(-1,2),new(-2,2),
    new(-1,-1),new(-2,-1),new(-1,-2),new(-2,-2)];
for (int i=0;i<expected.Length;i++)
{
    order.Add((ulong)i+1);
    Check(order.Cells[(ulong)i+1] == expected[i], "region order " + i);
}
Verify(order);

// Removing a junction detaches two islands, including a diagonal pair.
var fork = new Grid();
fork.Resize(new(960,540),8);
fork.MoveBag(new Vector2(340,204) - fork.Origin);
fork.Cells[1] = new(1,0);
fork.Cells[2] = new(2,-1);
fork.Cells[3] = new(2,1);
fork.Cells[4] = new(3,2);
Check(fork.Lift(1).SetEquals([1,2,3,4]), "multiple branches");
fork.Remove(1);
Verify(fork);
Check(fork.Cells[4]-fork.Cells[3] == new Vector2I(1,1), "preserve island shape");

// Filling a viewport after moving flush against its bottom-right corner.
var wall = new Grid();
wall.Resize(new(1920,1080),1);
wall.MoveBag(wall.Motion(wall.Cells.Keys).Max);
wall.Add(1);
Check(wall.Cells[1] == Vector2I.Up, "right wall exhausted");
for (ulong id=2; id<=47; id++) wall.Add(id);
Verify(wall);
wall.Resize(new(300,220),wall.Cells.Count);
Check(wall.Step < Grid.NormalSize, "dense viewport");
Verify(wall);
wall.Resize(new(1920,1080),wall.Cells.Count);
Verify(wall);

var rng = new System.Random(91);
ulong next = 8;
for (var i=0; i<1600; ++i)
{
    if (i%37 == 0) grid.Resize(new(rng.Next(380,1600),rng.Next(320,1080)),grid.Cells.Count);
    var id = grid.Cells.Keys.ElementAt(rng.Next(grid.Cells.Count));
    if (i%5 == 0 || grid.Cells.Count == 1)
    {
        grid.Resize(grid.Screen,grid.Cells.Count+1);
        grid.Add(next++);
    }
    else if (i%4 == 0 && id != 0) grid.Remove(id);
    else
    {
        var set = grid.Lift(i%7==0 ? 0 : id);
        var (min,max) = grid.Motion(set);
        var offset = new Vector2(rng.Next(-1800,1800),rng.Next(-1200,1200)).Clamp(min,max);
        if (set.Contains(0)) grid.MoveBag(offset);
        else
        {
            var candidates = grid.Targets(set);
            Check(candidates.Contains(Vector2I.Zero),"missing return");
            var delta = grid.Nearest(candidates,offset);
            Check(candidates.All(d => offset.DistanceSquaredTo((Vector2)d*grid.Step)
                >= offset.DistanceSquaredTo((Vector2)delta*grid.Step)),"nearest");
            grid.Translate(set,delta);
        }
    }
    Verify(grid);
}
Console.WriteLine("Passed layout, connectivity, region order, nearest snap and 1600 operations.");
