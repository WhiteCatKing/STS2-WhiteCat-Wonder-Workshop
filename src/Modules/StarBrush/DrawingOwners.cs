using System.Collections;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Transport.Steam;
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
    private bool local, unavailable;

    public void Update(NMapDrawings source, bool enabled)
    {
        local = enabled;
        if (source != drawings)
        {
            owners.Clear();
            unavailable = false;
            drawings = source;
            states = (IList?)AccessTools.Field(typeof(NMapDrawings), "_drawingStates").GetValue(source);
            service = (INetGameService?)AccessTools.Field(typeof(NMapDrawings), "_netService").GetValue(source);
        }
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
            presence.Update(room, enabled, Time.GetTicksMsec());
        }
        catch (Exception error) { LocalOnly(error); }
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
        try { return presence.RemoteEnabled(author); }
        catch (Exception error) { LocalOnly(error); return false; }
    }

    private void LocalOnly(Exception error)
    {
        unavailable = true;
        GD.Print($"[OppressiveCombatUI] Steam brush status unavailable ({error.GetType().Name}), local only.");
    }

    public void Clear()
    {
        if (GodotObject.IsInstanceValid(drawings) && !unavailable) Update(drawings!, false);
        presence.Update(0, false, 0);
        owners.Clear();
        drawings = null;
        states = null;
        service = null;
    }
}
