using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Transport.ENet;
using MegaCrit.Sts2.Core.Multiplayer.Transport.Steam;
using Steamworks;
using SteamClient = MegaCrit.Sts2.Core.Multiplayer.Transport.Steam.SteamClient;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// Outside the game's action stream. Author identity comes from the lobby or
// the owner of a local test window. Positions never leave this viewport.
internal sealed class Messages : IDisposable
{
    private const int Capacity = 4096;
    private static readonly byte[] Header = "OCU.Bubble.1 "u8.ToArray();
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly ulong self;
    private readonly ulong[] members;
    private readonly ulong lobby;
    private readonly Callback<LobbyChatMsg_t>? callback;
    private readonly Action<ulong, string> receive;
    // Keep named handles open as well as mapped views so the next local
    // process opens the same named object.
    private readonly List<MemoryMappedFile> files = [];
    private readonly Dictionary<ulong, MemoryMappedViewAccessor> slots = [];
    private readonly Dictionary<ulong, long> seen = [];
    private readonly byte[] buffer = new byte[Capacity];
    private ulong next;

    internal static bool Fits(string text) => text.Length <= Capacity && Utf8.GetByteCount(text) <= Capacity - Header.Length;
    internal Messages(INetGameService net, ulong[] players, string seed, Action<ulong, string> receive)
    {
        self = net.NetId;
        members = players;
        this.receive = receive;
        lobby = net switch
        {
            NetHostGameService { NetHost: SteamHost h } => h.LobbyId?.m_SteamID ?? 0,
            NetClientGameService { NetClient: SteamClient c } => c.LobbyId?.m_SteamID ?? 0,
            _ => 0
        };
        if (lobby != 0)
        {
            callback = Callback<LobbyChatMsg_t>.Create(ReadLobby);
            return;
        }
        if (!OperatingSystem.IsWindows()) return;
        int port = net switch
        {
            NetHostGameService { NetHost: ENetHost h } when
                AccessTools.Field(typeof(ENetHost), "_connection")?.GetValue(h) is ENetConnection room => room.GetLocalPort(),
            NetClientGameService { NetClient: ENetClient c } when
                AccessTools.Field(typeof(ENetClient), "_peer")?.GetValue(c) is ENetPacketPeer peer &&
                System.Net.IPAddress.TryParse(peer.GetRemoteAddress(), out var ip) && System.Net.IPAddress.IsLoopback(ip)
                => peer.GetRemotePort(),
            _ => 0
        };
        if (port <= 0) return;
        string key = port + "/" + seed + "/" + string.Join(",", players.Order());
        string prefix = @"Local\OCU.Bubbles." + Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(key))) + ".";
        try
        {
            foreach (var id in players)
            {
                var file = MemoryMappedFile.CreateOrOpen(prefix + id, Capacity + 12);
                files.Add(file);
                var slot = file.CreateViewAccessor();
                slots.Add(id, slot);
                seen[id] = slot.ReadInt64(0);
            }
        }
        catch { Dispose(); throw; }
    }

    internal bool Send(string text)
    {
        var bytes = Utf8.GetBytes(text);
        if (lobby != 0)
        {
            var data = Header.Concat(bytes).ToArray();
            return SteamMatchmaking.SendLobbyChatMsg(new CSteamID(lobby), data, data.Length);
        }
        if (!slots.TryGetValue(self, out var slot)) return false;
        long seq = (slot.ReadInt64(0) & ~1L) + 2;
        slot.Write(0, seq - 1);
        Thread.MemoryBarrier();
        slot.Write(8, bytes.Length);
        slot.WriteArray(12, bytes, 0, bytes.Length);
        Thread.MemoryBarrier();
        slot.Write(0, seq);
        return true;
    }

    private void ReadLobby(LobbyChatMsg_t e)
    {
        if (e.m_ulSteamIDLobby != lobby || e.m_ulSteamIDUser == self || !members.Contains(e.m_ulSteamIDUser)) return;
        try
        {
            int n = SteamMatchmaking.GetLobbyChatEntry(new CSteamID(lobby), (int)e.m_iChatID, out var from,
                buffer, Capacity, out var kind);
            if (kind != EChatEntryType.k_EChatEntryTypeChatMsg || from.m_SteamID != e.m_ulSteamIDUser ||
                n <= Header.Length || n > Capacity || !buffer.AsSpan(0, Header.Length).SequenceEqual(Header)) return;
            receive(from.m_SteamID, Utf8.GetString(buffer, Header.Length, n - Header.Length));
        }
        catch (Exception ex) { GD.PrintErr("[OppressiveCombatUI] Invalid lobby bubble: " + ex.GetType().Name); }
    }

    internal void Poll(ulong now)
    {
        if (now < next || slots.Count == 0) return;
        next = now + 40;
        foreach (var (id, slot) in slots)
        {
            if (id == self) continue;
            long seq = slot.ReadInt64(0);
            if ((seq & 1) != 0 || seq == seen[id]) continue;
            Thread.MemoryBarrier();
            int count = slot.ReadInt32(8);
            if (count <= 0 || count > Capacity) continue;
            slot.ReadArray(12, buffer, 0, count);
            Thread.MemoryBarrier();
            if (seq != slot.ReadInt64(0)) continue;
            seen[id] = seq;
            try { receive(id, Utf8.GetString(buffer, 0, count)); }
            catch (DecoderFallbackException) { }
        }
    }

    public void Dispose()
    {
        callback?.Dispose();
        foreach (var slot in slots.Values) slot.Dispose();
        slots.Clear();
        foreach (var file in files) file.Dispose();
        files.Clear();
    }
}
