using System.Collections;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Transport.Steam;
using MegaCrit.Sts2.Core.Multiplayer.Transport.ENet;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using SteamMatchmaking = Steamworks.SteamMatchmaking;
using CSteamID = Steamworks.CSteamID;

namespace OppressiveCombatUI.Modules.StarBrush;

internal sealed class DrawingOwners
{
    private const string Key = "OppressiveCombatUI.StarBrush.v1";
    private readonly BrushPresence presence = new(
        (room, value) => SteamMatchmaking.SetLobbyMemberData(new CSteamID(room), Key, value),
        (room, id) => SteamMatchmaking.GetLobbyMemberData(new CSteamID(room), new CSteamID(id), Key));
    private readonly Dictionary<TextureRect, ulong> owners = [];
    private NMapDrawings? drawings;
    private INetGameService? service;
    private IList? states;
    private LocalBrushFlags? flags;
    private bool local, unavailable;

    public void Update(NMapDrawings source, bool enabled)
    {
        if (source != drawings)
        {
            if (drawings != null) Clear();
            unavailable = false;
            drawings = source;
            states = (IList?)AccessTools.Field(typeof(NMapDrawings), "_drawingStates").GetValue(source);
            service = (INetGameService?)AccessTools.Field(typeof(NMapDrawings), "_netService").GetValue(source);
        }
        local = enabled;
        if (unavailable || states == null) return;
        try
        {
            if (service == null) service = (INetGameService?)AccessTools.Field(typeof(NMapDrawings), "_netService").GetValue(source);
            ulong room = service switch
            {
                NetHostGameService { IsConnected: true, NetHost: SteamHost host } => host.LobbyId?.m_SteamID ?? 0,
                NetClientGameService { IsConnected: true, NetClient: SteamClient client } => client.LobbyId?.m_SteamID ?? 0,
                _ => 0
            };
            ulong now = Time.GetTicksMsec();
            presence.Update(room, enabled, now);
            if (OperatingSystem.IsWindows() && service is
                (NetHostGameService { IsConnected: true, NetHost: ENetHost } or
                 NetClientGameService { IsConnected: true, NetClient: ENetClient }))
            {
                flags ??= CreateLocalFlags(service);
                flags?.Update(enabled, now);
            }
            else ClearFlags();
        }
        catch (Exception error) { LocalOnly(error); }
    }

    private static LocalBrushFlags? CreateLocalFlags(INetGameService net)
    {
        var run = RunManager.Instance.DebugOnlyGetState();
        if (run == null) return null;
        // Pair only local windows connecting to this host port in this run.
        int port = net switch
        {
            NetHostGameService { NetHost: ENetHost host } when
                AccessTools.Field(typeof(ENetHost), "_connection").GetValue(host) is ENetConnection connection
                => connection.GetLocalPort(),
            NetClientGameService { NetClient: ENetClient client } when
                AccessTools.Field(typeof(ENetClient), "_peer").GetValue(client) is ENetPacketPeer peer &&
                System.Net.IPAddress.TryParse(peer.GetRemoteAddress(), out var ip) && System.Net.IPAddress.IsLoopback(ip)
                => peer.GetRemotePort(),
            _ => 0
        };
        if (port > 0)
            return new LocalBrushFlags(port + "/" + run.Rng.StringSeed, run.Players.Select(p => p.NetId), net.NetId);
        throw new InvalidOperationException("No local ENet room");
    }

    private void ClearFlags()
    {
        flags?.Dispose();
        flags = null;
    }

    public bool Enabled(TextureRect texture)
    {
        if (!owners.TryGetValue(texture, out ulong author))
        {
            if (states == null) return false;
            owners.Clear();
            foreach (var state in states)
            {
                var type = state.GetType();
                if (AccessTools.Field(type, "drawingTexture").GetValue(state) is TextureRect t)
                    owners[t] = (ulong)AccessTools.Field(type, "playerId").GetValue(state)!;
            }
            if (!owners.TryGetValue(texture, out author)) return false;
        }
        if (author == LocalContext.NetId) return local;
        if (unavailable) return false;
        try { return flags?.RemoteEnabled(author) ?? presence.RemoteEnabled(author); }
        catch (Exception error) { LocalOnly(error); return false; }
    }

    public bool IsRemote(TextureRect texture) =>
        owners.TryGetValue(texture, out var id) && id != LocalContext.NetId;

    private void LocalOnly(Exception error)
    {
        unavailable = true;
        ClearFlags();
        GD.Print($"[OppressiveCombatUI] Remote brush status unavailable ({error.GetType().Name}), local only.");
    }

    public void Clear()
    {
        if (GodotObject.IsInstanceValid(drawings) && !unavailable) Update(drawings!, false);
        presence.Update(0, false, 0);
        ClearFlags();
        owners.Clear();
        drawings = null;
        states = null;
        service = null;
    }
}
