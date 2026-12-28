namespace OppressiveCombatUI.Core;

// One lifetime per enabled interval. A deferred failure from an old instance
// must never dispose a replacement installed by a later click.
internal sealed class ModuleSwitch(string id, string title, Func<IUiModule> create,
    Func<bool, bool> save, Action<string> log)
{
    internal string Id => id;
    internal string Title => title;
    internal bool Running => active != null;
    internal bool Locked { get; private set; }
    internal bool Failed { get; private set; }
    internal bool Unsaved { get; private set; }
    private IUiModule? active;

    internal void Start(bool enabled, bool locked)
    {
        Locked = locked;
        if (enabled && !locked) Enable();
    }

    internal void Toggle()
    {
        if (Locked || Failed) return;
        if (Running) Release();
        else Enable();
        if (!Failed) Unsaved = !save(Running);
    }

    private void Enable()
    {
        if (Running || Failed || Locked) return;
        try
        {
            var instance = create();
            active = instance;
            instance.Attach(reason =>
            {
                if (ReferenceEquals(instance, active)) Fault(reason);
            });
        }
        catch (Exception error) { Fault(error.ToString()); }
    }

    private void Fault(string reason)
    {
        Failed = true;
        log($"{id} disabled for this session: {reason}");
        Release();
    }

    private void Release()
    {
        var old = active;
        active = null;
        try { old?.Dispose(); }
        catch (Exception error)
        {
            Failed = true;
            log($"{id} cleanup: {error}");
        }
    }
}
