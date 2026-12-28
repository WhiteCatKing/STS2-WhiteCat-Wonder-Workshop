using OppressiveCombatUI.Core;

static void Check(bool test)
{
    if (!test) throw new Exception("switch invariant failed");
}
foreach (bool first in new[] { false, true })
{
    var saved = new Dictionary<string, bool>();
    var instances = new Dictionary<string, Probe>();
    ModuleSwitch Create(string key) => new(key, key, () => instances[key] = new Probe(),
        value => { saved[key] = value; return true; }, _ => { });
    var a = Create("A");
    var b = Create("B");
    a.Start(true, false);
    b.Start(true, false);
    var bad = first ? a : b;
    var other = first ? b : a;
    var old = instances[bad.Id];
    bad.Toggle();
    bad.Toggle();
    old.Fail!();
    Check(old.Disposed && bad.Running && other.Running);
    instances[bad.Id].Fail!();
    Check(!bad.Running && bad.Failed && saved[bad.Id] && other.Running);
    for (int j = 0; j < 20; j++) other.Toggle();
    Check(other.Running && !other.Failed && !bad.Running);
    other.Toggle();
    var next = Create(other.Id);
    next.Start(saved[other.Id], false);
    Check(!next.Running);
    next.Toggle();
    Check(next.Running);
    var locked = Create("C");
    locked.Start(true, true);
    locked.Toggle();
    Check(!locked.Running && !instances.ContainsKey("C"));
    var broken = new ModuleSwitch("D","D", () => throw new Exception(), _ => throw new Exception(), _ => {});
    broken.Start(true, false);
    Check(broken.Failed && next.Running);
}
Console.WriteLine("WorkshopSettings OK: isolated failure, callbacks, restart and locks");

sealed class Probe : IUiModule
{
    public Action? Fail;
    public bool Disposed;
    public void Attach(Action<string> disable) => Fail = () => disable("test");
    public void Dispose()
    {
        if (Disposed) throw new Exception("double disposal");
        Disposed = true;
    }
}
