using Godot;

namespace OppressiveCombatUI.Modules.RelicGrid;

/// <summary>Local display coordinates. Zero is always the bag. Keys are holder instance IDs.</summary>
internal sealed class Grid
{
    public readonly Dictionary<ulong, Vector2I> Cells = new() { [0] = Vector2I.Zero };
    public Vector2 Origin { get; private set; }
    public Vector2 Screen { get; private set; }
    public float Step { get; private set; }
    public const float NormalSize = 68;
    private static readonly Vector2I[] Directions =
        [new(1,0), new(0,1), new(-1,0), new(0,-1), new(1,1), new(-1,1), new(1,-1), new(-1,-1)];

    private (Vector2I Min, Vector2I Max) Limits()
    {
        var lo = -Origin / Step;
        var hi = (Screen - Origin) / Step - Vector2.One;
        return (new(Mathf.CeilToInt(lo.X - .0001f), Mathf.CeilToInt(lo.Y - .0001f)),
                new(Mathf.FloorToInt(hi.X + .0001f), Mathf.FloorToInt(hi.Y + .0001f)));
    }

    public void Resize(Vector2 screen, int count)
    {
        bool first = Step == 0;
        var target = first ? new Vector2(14, screen.Y * .60f) : screen == Screen ? Origin : Origin / Screen * screen;
        Screen = screen;
        Step = Math.Min(NormalSize, Math.Min(screen.X, screen.Y));
        // Allow a partial cell of unused space on either side of a freely placed bag.
        while (Math.Max(1, (int)(screen.X / Step) - 1) * Math.Max(1, (int)(screen.Y / Step) - 1) < count)
            Step *= .9f;
        Origin = target.Clamp(Vector2.Zero, screen - Vector2.One * Step);
        var limits = Motion(Cells.Keys);
        if (limits.Min.X > limits.Max.X || limits.Min.Y > limits.Max.Y)
            Reflow();
        else Origin += Vector2.Zero.Clamp(limits.Min, limits.Max);
    }

    // Row-major inside each of the six regions. The column directly below/above
    // the bag belongs to the right-hand region, even when the bag hugs the wall.
    private IEnumerable<Vector2I> Order()
    {
        var (min,max) = Limits();
        foreach (int dx in new[] {1,-1})
        {
            int end = dx > 0 ? max.X : -min.X;
            for (int x=1; x<=end; ++x) yield return new(dx*x,0);
            foreach (int dy in new[] {1,-1})
                for (int y=1; y<=(dy > 0 ? max.Y : -min.Y); ++y)
                    for (int x=dx > 0 ? 0 : 1; x<=end; ++x)
                        yield return new(dx*x,dy*y);
        }
    }

    public void Add(ulong id)
    {
        var occupied = Cells.Values.ToHashSet();
        foreach (var cell in Order())
            if (!occupied.Contains(cell) && Touches(occupied,cell))
            {
                Cells.Add(id,cell);
                return;
            }
        throw new InvalidOperationException("No connected relic slot available");
    }

    // A restored layout starts with temporary IDs. Drop absent relics with the
    // same reconnection rules as a live removal, then bind the new UI objects.
    public static Grid Restore(Vector2 screen, Vector2 previousScreen, Vector2 origin,
        IReadOnlyList<(ulong? Holder, Vector2I Cell)> slots, int count)
    {
        var grid = new Grid();
        if (!previousScreen.IsFinite() || !origin.IsFinite() ||
            previousScreen.X < 1 || previousScreen.Y < 1 || origin.X < -.01f || origin.Y < -.01f ||
            origin.X > previousScreen.X || origin.Y > previousScreen.Y)
            throw new InvalidDataException("Invalid bag position");
        grid.Screen = previousScreen;
        grid.Origin = origin;
        grid.Step = NormalSize;
        for (int i = 0; i < slots.Count; ++i)
            grid.Cells.Add((ulong)i + 1, slots[i].Cell);
        if (grid.Cells.Values.Distinct().Count() != grid.Cells.Count || grid.Flood(0).Count != grid.Cells.Count)
            throw new InvalidDataException("Invalid relic grid");
        grid.Resize(previousScreen,grid.Cells.Count);
        for (int i = 0; i < slots.Count; ++i)
            if (!slots[i].Holder.HasValue) grid.Remove((ulong)i + 1);
        var rebound = grid.Cells.Where(pair => pair.Key != 0)
            .Select(pair => (Id: slots[(int)pair.Key - 1].Holder!.Value, Cell: pair.Value)).ToArray();
        grid.Cells.Clear();
        grid.Cells.Add(0,Vector2I.Zero);
        foreach (var (id,cell) in rebound) grid.Cells.Add(id,cell);
        grid.Resize(screen,count + 1);
        return grid;
    }

    private void Reflow()
    {
        var ids = Cells.Keys.Where(id => id != 0).ToArray();
        Cells.Clear();
        Cells.Add(0, Vector2I.Zero);
        foreach (var id in ids) Add(id);
    }

    private static bool Touches(HashSet<Vector2I> occupied, Vector2I point)
    {
        foreach (var delta in Directions)
            if (occupied.Contains(point + delta)) return true;
        return false;
    }

    private Dictionary<Vector2I,ulong> Lookup() => Cells.ToDictionary(pair => pair.Value, pair => pair.Key);

    private HashSet<ulong> Flood(ulong seed, Dictionary<Vector2I,ulong>? lookup = null)
    {
        lookup ??= Lookup();
        HashSet<ulong> reached = [seed];
        Queue<ulong> pending = new();
        pending.Enqueue(seed);
        while (pending.TryDequeue(out var id))
            foreach (var delta in Directions)
                if (lookup.TryGetValue(Cells[id]+delta,out var next) && reached.Add(next))
                    pending.Enqueue(next);
        return reached;
    }

    public HashSet<ulong> Lift(ulong id, IReadOnlySet<ulong>? selected = null)
    {
        var carried = Cells.Keys.ToHashSet();
        if (id == 0) return carried;

        // Remove all picked cells at once. Two bridges can each provide a
        // route around the other until both are lifted.
        var remaining = Lookup();
        if (selected?.Contains(id) == true)
        {
            foreach (var key in selected) remaining.Remove(Cells[key]);
        }
        else remaining.Remove(Cells[id]);
        carried.ExceptWith(Flood(0,remaining));
        return carried;
    }

    private IEnumerable<Vector2I[]> Components(HashSet<ulong> group)
    {
        var remaining = group.ToDictionary(id => Cells[id]);
        foreach (var id in group)
        {
            if (!remaining.ContainsKey(Cells[id])) continue;
            var component = Flood(id,remaining).Select(key => Cells[key]).ToArray();
            foreach (var cell in component) remaining.Remove(cell);
            yield return component;
        }
    }

    public (Vector2 Min, Vector2 Max) Motion(IEnumerable<ulong> group)
    {
        var min = Vector2.Inf;
        var max = -Vector2.Inf;
        foreach (var id in group)
        {
            var pos = Origin + (Vector2)Cells[id] * Step;
            min = min.Min(pos);
            max = max.Max(pos);
        }
        return (-min, Screen - max - Vector2.One * Step);
    }

    // Enumerate legal rigid translations only once per pickup. Every separate
    // component must touch the stationary network. Their relative gaps cannot change.
    public List<Vector2I> Targets(HashSet<ulong> group)
    {
        var fixedCells = Cells.Where(e => !group.Contains(e.Key)).Select(e => e.Value).ToHashSet();
        var parts = Components(group).OrderBy(part => part.Length).ToArray();
        var (lo,hi) = Limits();
        var a = new Vector2I(int.MaxValue,int.MaxValue);
        var b = new Vector2I(int.MinValue,int.MinValue);
        foreach (var id in group) { a = a.Min(Cells[id]); b = b.Max(Cells[id]); }
        List<Vector2I> result = [];
        for (int y=lo.Y-a.Y; y<=hi.Y-b.Y; y++)
        for (int x=lo.X-a.X; x<=hi.X-b.X; x++)
        {
            Vector2I shift = new(x,y);
            if (Fits(shift)) result.Add(shift);
        }
        return result;

        bool Fits(Vector2I shift)
        {
            foreach (var part in parts)
            {
                bool connected = false;
                foreach (var cell in part)
                {
                    if (fixedCells.Contains(cell + shift)) return false;
                    if (!connected) connected = Touches(fixedCells,cell + shift);
                }
                if (!connected) return false;
            }
            return true;
        }
    }

    public Vector2I Nearest(List<Vector2I> candidates, Vector2 displacement)
    {
        float best = float.PositiveInfinity;
        Vector2I chosen = default;
        foreach (var shift in candidates)
        {
            float distance = displacement.DistanceSquaredTo((Vector2)shift * Step);
            if (distance < best) { best = distance; chosen = shift; }
        }
        return chosen;
    }

    public void Translate(HashSet<ulong> group, Vector2I shift)
    {
        foreach (var id in group) Cells[id] += shift;
    }

    public void MoveBag(Vector2 delta) => Origin += delta;

    public void Remove(ulong id)
    {
        if (id == 0 || !Cells.Remove(id)) return;
        var reached = Flood(0);
        if (reached.Count == Cells.Count) return;
        // Reconnect the orphaned components without moving the bag or its neighbours.
        List<Dictionary<ulong,Vector2I>> islands = [];
        while (reached.Count < Cells.Count)
        {
            var island = Flood(Cells.Keys.First(k => !reached.Contains(k)));
            islands.Add(island.ToDictionary(k => k,k => Cells[k]));
            foreach (var key in island) Cells.Remove(key);
        }
        foreach (var island in islands)
        {
            foreach (var pair in island) Cells.Add(pair.Key,pair.Value);
            var group = island.Keys.ToHashSet();
            var targets = Targets(group);
            if (targets.Count > 0) Translate(group,Nearest(targets,Vector2.Zero));
            else
            {
                foreach (var rest in islands.SkipWhile(i => i != island).Skip(1))
                    foreach (var entry in rest) Cells.Add(entry.Key,entry.Value);
                Reflow();
                return;
            }
        }
    }
}
