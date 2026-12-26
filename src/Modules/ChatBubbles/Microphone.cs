using MegaCrit.Sts2.Core.Platform.Steam;
using Steamworks;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// Use the game's Steam voice interface only. Never pass voice data to networking.
internal sealed class Microphone : IDisposable
{
    private readonly byte[] compressed = new byte[32768], pcm = new byte[64000];
    private readonly List<short> samples = [];
    private CancellationTokenSource? cancellation;
    private Task<string>? transcription;
    private ulong started, stopped;
    private string language = "";
    private bool held;
    internal bool Listening => started != 0 && stopped == 0;
    internal bool Busy => transcription != null || stopped != 0;
    internal bool Error { get; private set; }

    internal void Press(ulong now, string lang)
    {
        if (Busy) return;
        Error = false;
        if (Listening) { Stop(now); return; }
        if (!SteamInitializer.Initialized) { Error = true; return; }
        try
        {
            SteamUser.StartVoiceRecording();
            held = true;
            started = now;
            language = lang;
        }
        catch { Error = true; }
    }

    internal void Release(ulong now)
    {
        if (held && Listening && now - started >= 320) Stop(now);
        held = false;
    }

    private void Stop(ulong now)
    {
        if (!Listening) return;
        stopped = now;
        try { SteamUser.StopVoiceRecording(); }
        catch { Error = true; }
    }

    internal string? Tick(ulong now)
    {
        if (transcription is { IsCompleted: true } result)
        {
            transcription = null;
            cancellation?.Dispose();
            cancellation = null;
            try
            {
                string text = result.GetAwaiter().GetResult();
                Error = text.Length == 0;
                return text;
            }
            catch { Error = true; }
        }
        if (started == 0) return null;
        try
        {
            var status = SteamUser.GetVoice(true, compressed, (uint)compressed.Length, out uint size);
            if (status == EVoiceResult.k_EVoiceResultOK && size > 0 &&
                SteamUser.DecompressVoice(compressed, size, pcm, (uint)pcm.Length, out uint count, 16000) == EVoiceResult.k_EVoiceResultOK)
            {
                for (int i = 0; i + 1 < count && samples.Count < 464000; i += 2)
                    samples.Add((short)(pcm[i] | pcm[i + 1] << 8));
                Array.Clear(pcm);
                Array.Clear(compressed);
            }
            if (Listening && (now - started >= 29000 || (now - started >= 2200 && samples.Count == 0))) Stop(now);
            if (stopped == 0 || (now - stopped < 400 && status != EVoiceResult.k_EVoiceResultNotRecording)) return null;
            started = stopped = 0;
            if (samples.Count < 3200) { samples.Clear(); Error = true; return null; }
            var data = samples.ToArray();
            samples.Clear();
            cancellation = new();
            var token = cancellation.Token;
            var lang = language;
            transcription = Task.Run(() =>
            {
                try { return Dictation.Decode(data, lang, token); }
                finally { Array.Clear(data); }
            });
        }
        catch { Dispose(); Error = true; }
        return null;
    }

    public void Dispose()
    {
        Stop(1);
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;
        transcription = null;
        samples.Clear();
        Array.Clear(pcm);
        Array.Clear(compressed);
        started = stopped = 0;
        Error = held = false;
    }
}
