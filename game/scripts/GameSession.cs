using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Smorpg.Core;
using Smorpg.Core.Net;
using Smorpg.Core.Progression;
using Smorpg.Core.Rules;
using Smorpg.Core.Sim;
using Smorpg.Game.Controls;
using Smorpg.Game.Presentation;

namespace Smorpg.Game;

/// <summary>
/// One running game, on host and clients alike.
///
/// Host (peer 1): owns the authoritative WorldSim, applies everyone's intents,
/// and broadcasts snapshots 20 times a second plus a reliable event per hit,
/// per projectile fired, per ability and per character sheet change. Arrows
/// and fireballs fly on the host; clients fly a copy for show and remove it
/// when the host reports where it landed.
///
/// Client: moves its own character locally (trusted among friends), sends the
/// position to the host, sends intents (attack, ability, spend a point), and
/// draws whatever the host says.
///
/// Characters: each player brings their saved character when they join. The
/// host validates it, owns it from then on (XP, levels, spending points), and
/// sends the updated sheet back to everyone. The owner saves it to disk.
///
/// This node must exist at the same path (/root/Main/Session) on every peer,
/// because Godot matches RPCs by node path and method name.
/// </summary>
public partial class GameSession : Node
{
    /// <summary>The character this player brought. Replaced by the host's copy once it arrives.</summary>
    public Character LocalCharacter { get; set; } = Character.Create("Hero", CharacterClass.Guardian);

    /// <summary>False for throwaway quick-start characters.</summary>
    public bool SaveProgress { get; set; } = true;

    public event Action? LeaveRequested;

    private WorldSim? _sim; // host only
    private WorldView _view = null!;
    private Hud _hud = null!;
    private CharacterPanel _panel = null!;
    private readonly Dictionary<long, Character> _sheets = new();
    private readonly double[] _nextAbilityRequest = new double[ProgressionRules.AbilitySlots];
    private double _clock;
    private double _sendTimer;
    private double _nextAttackRequest;
    private bool _localMoveDirty;

    /// <summary>Fixed when the session starts. (Checking Multiplayer.IsServer() live is wrong
    /// after a client loses the host: the closed peer then reports itself as a server.)</summary>
    private bool IsHost { get; set; }
    private long LocalPeer => Multiplayer.GetUniqueId();

    public override void _Ready()
    {
        IsHost = Multiplayer.IsServer();
        _view = new WorldView { Name = "World" };
        AddChild(_view);
        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);
        _panel = new CharacterPanel { Name = "CharacterPanel" };
        AddChild(_panel);
        WirePanel();

        _view.SetLocalPeer(LocalPeer);
        _hud.SetCharacter(LocalCharacter);
        _panel.SetCharacter(LocalCharacter);

        if (IsHost)
        {
            _sim = new WorldSim(seed: (int)(Time.GetTicksUsec() & 0x7fffffff));
            var centre = WorldRules.ArenaSize * 0.5f;
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(0, -40));
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(140, 20));
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(-140, 20));
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(-40, 110));
            _sim.SpawnEnemy(EnemyKind.TrainingDummy, centre + new Vec2(60, 120));
            _sim.AddPlayer(1, LocalCharacter.ToData());
            Multiplayer.PeerDisconnected += OnPeerDisconnected;
            FlushCharacterChanges();
            BroadcastSnapshot();
        }
        else
        {
            Multiplayer.ConnectedToServer += OnConnectedToServer;
        }
    }

    public override void _ExitTree()
    {
        if (IsHost) Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        else Multiplayer.ConnectedToServer -= OnConnectedToServer;
    }

    public void ShowToast(string text) => _hud.ShowToast(text);

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel"))
        {
            if (_panel.IsOpen) _panel.IsOpen = false;
            else LeaveRequested?.Invoke();
        }
        else if (e.IsActionPressed(InputActions.CharacterPanel))
        {
            _panel.IsOpen = !_panel.IsOpen;
        }
        else if (e.IsActionPressed(InputActions.DevLevelUp) && OS.IsDebugBuild())
        {
            Intent(p => _sim!.GrantLevels(p, 1), () => RpcId(1, MethodName.RequestDevLevelUp));
        }
    }

    public override void _Process(double delta)
    {
        if (IsQueuedForDeletion()) return; // leaving: the network peer may already be gone
        _clock += delta;

        // Local movement: the client moves its own character immediately.
        if (_view.MoveLocal(InputActions.MoveVector(), (float)delta)) _localMoveDirty = true;

        // Holding Space or the mouse button keeps attacking; the host enforces the cooldown.
        // While the character screen is open, clicks are for its buttons, so only Space attacks.
        bool attackHeld = _panel.IsOpen
            ? Godot.Input.IsPhysicalKeyPressed(Key.Space)
            : Godot.Input.IsActionPressed(InputActions.Attack);
        if (attackHeld && _clock >= _nextAttackRequest && _view.HasLocalPlayer)
        {
            _nextAttackRequest = _clock + 0.1;
            if (IsHost) HandleAttackRequest(1);
            else RpcId(1, MethodName.RequestAttack);
        }

        // Ability keys 1 to 4. Holding a key retries, so it fires as soon as the cooldown ends.
        for (int slot = 0; slot < ProgressionRules.AbilitySlots; slot++)
        {
            if (!Godot.Input.IsActionPressed(InputActions.Skill(slot)) || _clock < _nextAbilityRequest[slot]) continue;
            if (!_view.HasLocalPlayer || _hud.IsCoolingDown(slot)) continue;
            _nextAbilityRequest[slot] = _clock + 0.15;
            if (IsHost) HandleAbilityRequest(1, slot);
            else RpcId(1, MethodName.RequestAbility, slot);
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

        if (IsHost)
        {
            foreach (var landed in _sim!.Tick(_clock)) BroadcastHit(landed);
            FlushCharacterChanges();
        }
        _hud.SetStatus(IsHost, _view.PlayerCount);
    }

    // ---------------- Character screen -> intents ----------------

    private void WirePanel()
    {
        _panel.SpendRequested += a => Intent(p => _sim!.TrySpendAttribute(p, a), () => RpcId(1, MethodName.RequestSpendAttribute, (int)a));
        _panel.RefundRequested += a => Intent(p => _sim!.TryRefundAttribute(p, a), () => RpcId(1, MethodName.RequestRefundAttribute, (int)a));
        _panel.AutoSpendRequested += () => Intent(p => _sim!.AutoSpendAttributes(p), () => RpcId(1, MethodName.RequestAutoSpend));
        _panel.PerkRequested += id => Intent(p => _sim!.TryRankPerk(p, id), () => RpcId(1, MethodName.RequestRankPerk, id));
        _panel.ResetRequested += () => Intent(p => _sim!.ResetPoints(p), () => RpcId(1, MethodName.RequestResetPoints));
        _panel.SlotRequested += (slot, id) => Intent(p => _sim!.TrySetAbilitySlot(p, slot, id), () => RpcId(1, MethodName.RequestSetSlot, slot, id ?? ""));
    }

    /// <summary>The host applies its own intents directly; clients ask the host.</summary>
    private void Intent(Action<long> onHost, Action onClient)
    {
        if (IsHost)
        {
            onHost(1);
            FlushCharacterChanges();
        }
        else
        {
            onClient();
        }
    }

    // ---------------- Host side ----------------

    private void OnPeerDisconnected(long id)
    {
        if (_sim?.RemovePlayer(id) == true) ShowToast($"{SheetName(id)} left.");
        _sheets.Remove(id);
    }

    private void ApplyLocalHostMove()
    {
        if (_view.LocalState is not { } local) return;
        _sim!.ApplyMove(1, local.Position, local.Facing, _clock);
    }

    private void HandleAttackRequest(long peerId)
    {
        if (peerId == 1) ApplyLocalHostMove(); // attack from where the host really is
        var outcome = _sim!.TryAttack(peerId, _clock);
        if (outcome is not { } o) return;
        if (o.Hit is { } hit) BroadcastHit(hit);
        if (o.Projectile is { } proj)
        {
            Rpc(MethodName.ReceiveProjectile, Codec.Encode(proj));
            _view.SpawnProjectile(proj);
        }
    }

    private void BroadcastHit(AttackEvent hit)
    {
        Rpc(MethodName.ReceiveAttack, Codec.Encode(hit));
        _view.ShowAttack(hit);
        FlushCharacterChanges(); // a kill gives XP
    }

    private void HandleAbilityRequest(long peerId, int slot)
    {
        if (peerId == 1) ApplyLocalHostMove();
        var used = _sim!.TryUseAbility(peerId, slot, _clock);
        if (used is null) return;
        Rpc(MethodName.ReceiveAbility, Codec.Encode(used));
        OnAbilityUsed(used);
        FlushCharacterChanges();
    }

    /// <summary>Sends every changed character sheet to all peers, and applies it locally.</summary>
    private void FlushCharacterChanges()
    {
        foreach (long id in _sim!.TakeChangedCharacters())
        {
            var p = _sim.GetPlayer(id);
            if (p is null) continue;
            var sheet = new CharacterSheet(id, p.Character.ToData());
            Rpc(MethodName.ReceiveSheet, Codec.Encode(sheet));
            ApplySheet(sheet);
        }
    }

    private void BroadcastSnapshot()
    {
        var snap = _sim!.CreateSnapshot();
        _view.ApplySnapshot(snap);
        Rpc(MethodName.ReceiveSnapshot, Codec.Encode(snap));
    }

    private bool TrySender(out long sender)
    {
        sender = Multiplayer.GetRemoteSenderId();
        return IsHost && _sim!.GetPlayer(sender) is not null;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RegisterPlayer(byte[] characterData)
    {
        if (!IsHost) return;
        long sender = Multiplayer.GetRemoteSenderId();
        try
        {
            CharacterData data;
            try { data = Codec.DecodeCharacter(characterData); }
            catch (Exception ex)
            {
                GD.PushWarning($"Peer {sender} sent an unreadable character ({ex.Message}); giving them a new one.");
                data = Character.Create(null, CharacterClass.Guardian).ToData();
            }

            // The newcomer needs everyone else's sheet; everyone needs theirs (sent by the flush).
            foreach (var other in _sim!.Players)
                RpcId(sender, MethodName.ReceiveSheet, Codec.Encode(new CharacterSheet(other.PeerId, other.Character.ToData())));

            var p = _sim.AddPlayer(sender, data);
            FlushCharacterChanges();
            ShowToast($"{p.Name} the {p.Character.Def.Name} joined.");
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

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestAbility(int slot)
    {
        if (TrySender(out long s)) HandleAbilityRequest(s, slot);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestSpendAttribute(int attribute)
    {
        if (TrySender(out long s) && Enum.IsDefined((AttributeKind)attribute))
            _sim!.TrySpendAttribute(s, (AttributeKind)attribute);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestRefundAttribute(int attribute)
    {
        if (TrySender(out long s) && Enum.IsDefined((AttributeKind)attribute))
            _sim!.TryRefundAttribute(s, (AttributeKind)attribute);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestAutoSpend()
    {
        if (TrySender(out long s)) _sim!.AutoSpendAttributes(s);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestRankPerk(string perkId)
    {
        if (TrySender(out long s)) _sim!.TryRankPerk(s, perkId);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestResetPoints()
    {
        if (TrySender(out long s)) _sim!.ResetPoints(s);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestSetSlot(int slot, string abilityId)
    {
        if (TrySender(out long s)) _sim!.TrySetAbilitySlot(s, slot, abilityId.Length == 0 ? null : abilityId);
    }

    /// <summary>Developer shortcut (F9): +1 level. Only honoured when the host runs a debug build (e.g. from the editor).</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestDevLevelUp()
    {
        if (TrySender(out long s) && OS.IsDebugBuild()) _sim!.GrantLevels(s, 1);
    }

    // ---------------- Client side (the host runs these too) ----------------

    private void OnConnectedToServer()
    {
        _view.SetLocalPeer(LocalPeer);
        RpcId(1, MethodName.RegisterPlayer, Codec.Encode(LocalCharacter.ToData()));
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

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveProjectile(byte[] data)
    {
        try { _view.SpawnProjectile(Codec.DecodeProjectile(data)); }
        catch (Exception ex) { GD.PushWarning($"Bad projectile: {ex.Message}"); }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveAbility(byte[] data)
    {
        try { OnAbilityUsed(Codec.DecodeAbility(data)); }
        catch (Exception ex) { GD.PushWarning($"Bad ability event: {ex.Message}"); }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveSheet(byte[] data)
    {
        try { ApplySheet(Codec.DecodeSheet(data)); }
        catch (Exception ex) { GD.PushWarning($"Bad character sheet: {ex.Message}"); }
    }

    private void OnAbilityUsed(AbilityEvent e)
    {
        _view.ShowAbility(e);
        if (e.CasterPeerId == LocalPeer)
            _hud.StartCooldown(e.AbilityId, e.Cooldown);
    }

    /// <summary>
    /// A character changed on the host. Update name tags and, for our own
    /// character, the HUD, the character screen and the save file.
    /// </summary>
    private void ApplySheet(CharacterSheet sheet)
    {
        var updated = Character.FromData(sheet.Data);
        _sheets.TryGetValue(sheet.PeerId, out var previous);
        _sheets[sheet.PeerId] = updated;
        _view.SetCharacterInfo(sheet.PeerId, updated.Level, updated.Def.Name);

        if (previous is not null && updated.Level > previous.Level)
            _view.ShowLevelUp(sheet.PeerId);

        if (sheet.PeerId != LocalPeer) return;

        if (previous is not null)
        {
            if (updated.Level > previous.Level)
            {
                var unlocked = updated.UnlockedAbilities.Select(a => a.Name)
                    .Except(previous.UnlockedAbilities.Select(a => a.Name)).ToList();
                int perks = updated.PerkPointsEarned - previous.PerkPointsEarned;
                string msg = $"Level {updated.Level}! +{ProgressionRules.AttributePointsPerLevel * (updated.Level - previous.Level)} attribute points";
                if (perks > 0) msg += $", +{perks} perk point{(perks > 1 ? "s" : "")}";
                if (unlocked.Count > 0) msg += $". New skill: {string.Join(", ", unlocked)}";
                ShowToast(msg + ". Press C.");
            }
            else if (updated.Xp > previous.Xp)
            {
                _view.ShowFloatingText(sheet.PeerId, $"+{updated.Xp - previous.Xp} XP", new Color("9bd4ff"));
            }
        }

        LocalCharacter = updated;
        _hud.SetCharacter(updated);
        _panel.SetCharacter(updated);
        if (SaveProgress) CharacterStore.Save(updated);
    }

    private string SheetName(long peerId) =>
        _sheets.TryGetValue(peerId, out var c) ? c.Name : "A player";
}
