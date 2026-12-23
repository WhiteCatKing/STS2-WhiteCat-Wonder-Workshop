using System.Security.Cryptography;
using System.Text;

namespace OppressiveCombatUI.Modules.StarBrush;

// Windows fastmp uses loopback ENet without Steam lobby data. Only the author
// keeps a named event open, so leaving also removes their flag.
internal sealed class LocalBrushFlags : IDisposable
{
    private readonly string prefix;
    private readonly EventWaitHandle mine;
    private readonly Dictionary<ulong, bool> cache = [];
    private ulong nextRead;
    private bool enabled;

    public LocalBrushFlags(string session, IEnumerable<ulong> players, ulong author)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var room = session + "/" + string.Join(",", players.Order());
        prefix = @"Local\OppressiveCombatUI.StarBrush.v1." +
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(room))) + ".";
        mine = new EventWaitHandle(false, EventResetMode.ManualReset, prefix + author, out bool created);
        if (!created)
        {
            mine.Dispose();
            throw new InvalidOperationException("Duplicate local brush author");
        }
    }

    public void Update(bool on, ulong now)
    {
        if (on != enabled)
        {
            if (on) mine.Set(); else mine.Reset();
            enabled = on;
        }
        if (now < nextRead) return;
        cache.Clear();
        nextRead = now + 200;
    }

    public bool RemoteEnabled(ulong owner)
    {
        if (cache.TryGetValue(owner, out bool on)) return on;
        if (OperatingSystem.IsWindows() && EventWaitHandle.TryOpenExisting(prefix + owner, out var remote))
        {
            using (remote) on = remote.WaitOne(0);
        }
        return cache[owner] = on;
    }

    public void Dispose() => mine.Dispose();
}
