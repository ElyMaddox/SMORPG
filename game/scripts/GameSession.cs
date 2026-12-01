using System;
using Godot;
using Smorpg.Core;
using Smorpg.Core.Net;
using Smorpg.Core.Rules;
using Smorpg.Core.Sim;
using Smorpg.Game.Controls;
using Smorpg.Game.Presentation;

namespace Smorpg.Game;

/// <summary>
/// One running game, on host and clients alike.
///
/// Host (peer 1): owns the authoritative WorldSim, applies everyone's intents,
/// and broadcasts snapshots 20 times a second plus a reliable event per hit.
///
/// Client: moves its own character locally (trusted among friends), sends the
/// position to the host, sends attack intents, and draws whatever the host says.
///
/// This node must exist at the same path (/root/Main/Session) on every peer,
/// because Godot matches RPCs by node path and method name.
/// </summary>
public partial class GameSession : Node
{
    public string LocalPlayerName { get; set; } = "";
    public event Action? LeaveRequested;

    private WorldSim? _sim; // host only
    private WorldView _view = null!;
    private Hud _hud = null!;
    private double _clock;
    private double _sendTimer;
    private double _nextAttackRequest;
    private bool _localMoveDirty;

    private bool IsHost => Multiplayer.IsServer();

    public override void _Ready()
    {
        _view = new WorldView { Name = "World" };
        AddChild(_view);
        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);

        _view.SetLocalPeer(Multiplayer.GetUniqueId());

        if (IsHost)
        {
            _sim = new WorldSim(seed: (int)(Time.GetTicksUsec() & 0x7fffffff));
            var centre = WorldRules.ArenaSize * 0.5f;
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(0, -40));
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(140, 20));
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(-140, 20));
            _sim.AddPlayer(1, LocalPlayerName);
            Multiplayer.PeerDisconnected += OnPeerDisconnected;
            BroadcastSnapshot();
        }
        else
        {
            Multiplayer.ConnectedToServer += OnConnectedToServer;
        }
    }

    public override void _ExitTree()
    {
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;
    }

    public void ShowToast(string text) => _hud.ShowToast(text);

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel")) LeaveRequested?.Invoke();
    }

    public override void _Process(double delta)
    {
        _clock += delta;

        // Local movement: the client moves its own character immediately.
        if (_view.MoveLocal(InputActions.MoveVector(), (float)delta)) _localMoveDirty = true;

        // Holding Space or the mouse button keeps attacking; the host enforces the cooldown.
        if (Godot.Input.IsActionPressed(InputActions.Attack) && _clock >= _nextAttackRequest && _view.HasLocalPlayer)
        {
            _nextAttackRequest = _clock + 0.1;
            if (IsHost) HandleAttackRequest(1);
            else RpcId(1, MethodName.RequestAttack);
        }

        _sendTimer += delta;
        if (_sendTimer >= WorldRules.NetSendInterval)
        {
            _sendTimer = 0;
            if (IsHost)
            {
                if (_localMoveDirty) ApplyLocalHostMove();
                BroadcastSnapshot();
            }
            else if (_localMoveDirty && _view.LocalState is { } local)
            {
                RpcId(1, MethodName.SubmitMove, local.Position.X, local.Position.Y, (int)local.Facing);
            }
            _localMoveDirty = false;
        }

        if (IsHost) _sim!.Tick(_clock);
        _hud.SetStatus(IsHost, _view.PlayerCount);
    }

    // ---------- Host side ----------

    private void OnPeerDisconnected(long id)
    {
        if (_sim?.RemovePlayer(id) == true) ShowToast("A player left.");
    }

    private void ApplyLocalHostMove()
    {
        if (_view.LocalState is not { } local) return;
        _sim!.ApplyMove(1, local.Position, local.Facing, _clock);
    }

    private void HandleAttackRequest(long peerId)
    {
        if (peerId == 1) ApplyLocalHostMove(); // attack from where the host really is
        var hit = _sim!.TryBasicAttack(peerId, _clock);
        if (hit is null) return;
        var bytes = Codec.Encode(hit.Value);
        Rpc(MethodName.ReceiveAttack, bytes);
        _view.ShowAttack(hit.Value);
    }

    private void BroadcastSnapshot()
    {
        var snap = _sim!.CreateSnapshot();
        _view.ApplySnapshot(snap);
        Rpc(MethodName.ReceiveSnapshot, Codec.Encode(snap));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RegisterPlayer(string name)
    {
        if (!IsHost) return;
        long sender = Multiplayer.GetRemoteSenderId();
        try
        {
            var p = _sim!.AddPlayer(sender, name);
            ShowToast($"{p.Name} joined.");
        }
        catch (InvalidOperationException)
        {
            (Multiplayer.MultiplayerPeer as ENetMultiplayerPeer)?.DisconnectPeer((int)sender);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void SubmitMove(float x, float y, int facing)
    {
        if (!IsHost) return;
        _sim!.ApplyMove(Multiplayer.GetRemoteSenderId(), new Vec2(x, y), (Facing)facing, _clock);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestAttack()
    {
        if (!IsHost) return;
        HandleAttackRequest(Multiplayer.GetRemoteSenderId());
    }

    // ---------- Client side ----------

    private void OnConnectedToServer()
    {
        _view.SetLocalPeer(Multiplayer.GetUniqueId());
        RpcId(1, MethodName.RegisterPlayer, LocalPlayerName);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void ReceiveSnapshot(byte[] data)
    {
        try { _view.ApplySnapshot(Codec.DecodeSnapshot(data)); }
        catch (Exception ex) { GD.PushWarning($"Bad snapshot: {ex.Message}"); }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveAttack(byte[] data)
    {
        try { _view.ShowAttack(Codec.DecodeAttack(data)); }
        catch (Exception ex) { GD.PushWarning($"Bad attack event: {ex.Message}"); }
    }
}
