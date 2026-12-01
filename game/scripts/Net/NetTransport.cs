using Godot;
using Smorpg.Core.Rules;

namespace Smorpg.Game.Net;

/// <summary>
/// The one place that creates the network peer. Today it is Godot's ENet
/// (direct IP, LAN or Tailscale). Swapping to Steam or EOS relay later should
/// only change this class.
/// </summary>
public static class NetTransport
{
    public static Error Host(MultiplayerApi api, int port)
    {
        var peer = new ENetMultiplayerPeer();
        // MaxPlayers includes the host, so the host accepts MaxPlayers - 1 clients.
        var err = peer.CreateServer(port, WorldRules.MaxPlayers - 1);
        if (err != Error.Ok) return err;
        api.MultiplayerPeer = peer;
        return Error.Ok;
    }

    public static Error Join(MultiplayerApi api, string address, int port)
    {
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateClient(address, port);
        if (err != Error.Ok) return err;
        api.MultiplayerPeer = peer;
        return Error.Ok;
    }

    public static void Close(MultiplayerApi api)
    {
        api.MultiplayerPeer?.Close();
        api.MultiplayerPeer = new OfflineMultiplayerPeer();
    }
}
