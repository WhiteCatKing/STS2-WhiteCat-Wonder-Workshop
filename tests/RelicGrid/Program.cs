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

// Either bridge keeps the branch connected alone, but removing both cuts it off.
var bridges = new Grid();
bridges.Resize(new(960,540),6);
bridges.MoveBag(new Vector2(340,204) - bridges.Origin);
bridges.Cells[1] = new(1,1);
bridges.Cells[2] = new(1,-1);
bridges.Cells[3] = new(2,0);
bridges.Cells[4] = new(3,0);
bridges.Cells[5] = new(-1,0);
HashSet<ulong> picked = [1,2];
Check(bridges.Lift(1).SetEquals([1]) && bridges.Lift(2).SetEquals([2]), "independent bridges");
Check(bridges.Lift(1,picked).SetEquals([1,2,3,4]) && bridges.Lift(2,picked).SetEquals([1,2,3,4]), "joint cut");
Check(bridges.Lift(5,picked).SetEquals([5]), "outside selection");
Check(bridges.Lift(0,picked).Count == 6 && picked.SetEquals([1,2]), "bag or automatic followers changed selection");

// The outer pair can move up together. Moving right would reconnect just the left part.
var separate = new Grid();
separate.Resize(new(960,540),4);
separate.MoveBag(new Vector2(340,204) - separate.Origin);
separate.Cells[1] = Vector2I.Left;
separate.Cells[2] = new(2,0);
separate.Cells[3] = Vector2I.Right;
var pair = separate.Lift(2,picked);
var shifts = separate.Targets(pair);
Check(pair.SetEquals(picked) && shifts.Contains(Vector2I.Up) && shifts.Contains(Vector2I.Zero)
    && !shifts.Contains(new Vector2I(1,1)), "each island must reconnect");
foreach (var shift in shifts)
{
    separate.Translate(pair,shift);
    Verify(separate);
    separate.Translate(pair,-shift);
}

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
        var selection = i%3 == 0 ? grid.Cells.Keys.Where(k => k != 0 && (k == id || rng.Next(4) == 0)).ToHashSet() : null;
        var set = grid.Lift(i%7==0 ? 0 : id,selection);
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
Console.WriteLine("Passed joint cuts, multi-selection, layout, connectivity, region order, nearest snap and 1600 operations.");


// Recreate the journal and every node on each load, as happens after SL.
string folder = Path.Combine(Path.GetTempPath(),"OCU-layout-" + Guid.NewGuid().ToString("N"));
string file = Path.Combine(folder,"ui.json");
List<string> warnings = [];
LayoutHistory Open() => new(file,warnings.Add);
try
{
    var viewport = new Vector2(1920,1080);
    Dictionary<string,ulong> Items(ulong id,int count) => LayoutHistory.Index(
        Enumerable.Range(0,count).Select(i => (id + (ulong)i,i == 0 ? "A" : "B",i < 3 ? 2 : 4)));
    var first = new Grid();
    first.Resize(viewport,4);
    first.MoveBag(new(150,-90));
    for (ulong i=1;i<=3;i++) first.Add(i);
    first.Translate(first.Lift(2),Vector2I.Up);
    var original = first.Origin;
    var history = Open();
    history.Remember(first,Items(1,3),false);
    first.Add(4);
    history.Remember(first,Items(1,4),false);
    first.MoveBag(new(180,-60));
    first.Translate(first.Lift(4),new(0,1));
    history.Remember(first,Items(1,4),true);
    var latest = Open().Load(viewport,Items(101,4),out bool collapsed)!;
    Check(collapsed && latest.Origin == first.Origin,"SL latest anchor");
    for (ulong i=1;i<=4;i++) Check(first.Cells[i] == latest.Cells[100+i],"SL distinct copies");
    Verify(latest);
    var reopened = Open();
    var old = reopened.Load(viewport,Items(201,3),out collapsed)!;
    Check(collapsed && old.Origin == original && old.Cells[202]==new Vector2I(2,-1)
        && old.Cells[203]==new Vector2I(3,-1),"SL rollback shape");
    old.MoveBag(new(-60,90));
    reopened.Remember(old,Items(201,3),false);
    var again = Open().Load(viewport,Items(301,3),out collapsed)!;
    Check(!collapsed && again.Origin==old.Origin,"SL after rollback");
    var moved = Open().Load(viewport/2,Items(401,3),out _)!;
    Verify(moved);
    Check(moved.Origin==old.Origin/2,"smaller window");
    var partial = Open().Load(viewport,Items(501,2),out _)!;
    Check(partial.Origin==old.Origin && partial.Cells.Count==3,"missing snapshot");
    Verify(partial);
    Check(warnings.Count==0,"unexpected storage error");
    File.WriteAllText(file,"{");
    Check(Open().Load(viewport,Items(1,3),out _) == null && warnings.Count == 1,"bad cache fallback");
    Console.WriteLine("Passed SL layout, rollback, duplicates, resize and corrupt cache.");
}
finally
{
    File.Delete(file);
    if (Directory.Exists(folder)) Directory.Delete(folder);
}
