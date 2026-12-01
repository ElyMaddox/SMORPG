using System.Collections.Generic;
using System.Linq;
using Godot;
using Smorpg.Core;
using Smorpg.Core.Net;
using Smorpg.Core.Progression;
using Smorpg.Core.Rules;
using Smorpg.Core.Sim;

namespace Smorpg.Game.Presentation;

/// <summary>
/// Draws the world from host snapshots. Holds no game rules: it only turns
/// snapshots and events into sprites, animations and numbers. The one thing it
/// simulates is the local player's own walking, so movement feels instant.
/// </summary>
public partial class WorldView : Node2D
{
    /// <summary>If the host disagrees with our position by more than this, snap to the host.</summary>
    private const float CorrectionThreshold = 48f;

    private readonly Dictionary<long, PlayerView> _players = new();
    private readonly Dictionary<int, EnemyView> _enemies = new();
    private readonly Dictionary<long, (int Level, string ClassName)> _info = new();
    private readonly Dictionary<int, ProjectileView> _projectiles = new();
    private Node2D _entities = null!;
    private Node2D _effects = null!;
    private Camera2D _camera = null!;
    private long _localPeer;

    public int PlayerCount => _players.Count;
    public bool HasLocalPlayer => _players.ContainsKey(_localPeer);

    public (Vec2 Position, Facing Facing)? LocalState =>
        _players.TryGetValue(_localPeer, out var v) ? (v.Position.ToVec2(), v.Facing) : null;

    public override void _Ready()
    {
        var floor = new Sprite2D
        {
            Texture = Sprites.FloorTile,
            Centered = false,
            RegionEnabled = true,
            RegionRect = new Rect2(0, 0, WorldRules.ArenaSize.ToGodot()),
            TextureRepeat = TextureRepeatEnum.Enabled,
            ZIndex = -10,
        };
        AddChild(floor);

        // Y-sort: whoever stands lower on screen is drawn in front.
        _entities = new Node2D { Name = "Entities", YSortEnabled = true };
        AddChild(_entities);
        _effects = new Node2D { Name = "Effects", ZIndex = 10 };
        AddChild(_effects);

        _camera = new Camera2D
        {
            LimitLeft = 0,
            LimitTop = 0,
            LimitRight = (int)WorldRules.ArenaSize.X,
            LimitBottom = (int)WorldRules.ArenaSize.Y,
            PositionSmoothingEnabled = true,
            PositionSmoothingSpeed = 8f,
            Position = WorldRules.ArenaSize.ToGodot() * 0.5f,
        };
        AddChild(_camera);
        _camera.MakeCurrent();
    }

    public override void _Draw()
    {
        // A simple border so the arena edge is visible.
        DrawRect(new Rect2(Vector2.Zero, WorldRules.ArenaSize.ToGodot()), new Color("2b1d14"), filled: false, width: 4f);
    }

    public void SetLocalPeer(long peerId) => _localPeer = peerId;

    /// <summary>Walks the local player. Returns true if it moved this frame.</summary>
    public bool MoveLocal(Vector2 direction, float delta)
    {
        if (!_players.TryGetValue(_localPeer, out var view)) return false;
        bool moving = direction.LengthSquared() > 0.01f;
        view.SetLocalWalking(moving);
        if (!moving) return false;

        var dir = direction.ToVec2().ClampLength(1f);
        var next = WorldRules.ClampToArena(view.Position.ToVec2() + dir * (WorldRules.WalkSpeed * delta));
        view.Position = next.ToGodot();
        view.Facing = FacingExtensions.FromDirection(dir, view.Facing);
        return true;
    }

    public override void _Process(double delta)
    {
        if (_players.TryGetValue(_localPeer, out var local))
            _camera.Position = local.Position;
    }

    public void ApplySnapshot(WorldSnapshot snap)
    {
        var seenPlayers = new HashSet<long>();
        foreach (var p in snap.Players)
        {
            seenPlayers.Add(p.PeerId);
            bool isLocal = p.PeerId == _localPeer;
            if (!_players.TryGetValue(p.PeerId, out var view))
            {
                view = new PlayerView(p.PeerId, p.Name, isLocal, p.Class) { Position = p.Position.ToGodot() };
                _players.Add(p.PeerId, view);
                _entities.AddChild(view);
                if (_info.TryGetValue(p.PeerId, out var info)) view.SetInfo(info.Level, info.ClassName);
                if (isLocal) _camera.Position = view.Position;
            }

            view.SetHealth(p.Health, p.MaxHealth);
            if (isLocal)
            {
                // Our own position is ours, unless the host corrected it hard.
                if (view.Position.DistanceTo(p.Position.ToGodot()) > CorrectionThreshold)
                    view.Position = p.Position.ToGodot();
            }
            else
            {
                view.SetRemoteTarget(p.Position.ToGodot(), p.Facing);
            }
        }
        foreach (var gone in _players.Keys.Where(id => !seenPlayers.Contains(id)).ToList())
        {
            _players[gone].QueueFree();
            _players.Remove(gone);
        }

        var seenEnemies = new HashSet<int>();
        foreach (var e in snap.Enemies)
        {
            seenEnemies.Add(e.Id);
            if (!_enemies.TryGetValue(e.Id, out var view))
            {
                view = new EnemyView(e.Id, e.Kind) { Position = e.Position.ToGodot() };
                _enemies.Add(e.Id, view);
                _entities.AddChild(view);
            }
            view.SetState(e.Position.ToGodot(), e.Health, e.MaxHealth);
        }
        foreach (var gone in _enemies.Keys.Where(id => !seenEnemies.Contains(id)).ToList())
        {
            _enemies[gone].QueueFree();
            _enemies.Remove(gone);
        }
    }

    public void ShowAttack(AttackEvent hit)
    {
        _enemies.TryGetValue(hit.TargetEnemyId, out var enemy);
        if (hit.ProjectileId != 0)
        {
            // An arrow or fireball landed: the shooter already played the attack when it fired.
            if (_projectiles.Remove(hit.ProjectileId, out var proj)) proj.Impact();
        }
        else if (_players.TryGetValue(hit.AttackerPeerId, out var attacker))
        {
            attacker.PlayAttack(enemy?.Position);
        }

        if (enemy is null) return;
        enemy.PlayHit(hit.TargetHealthAfter);
        var number = new DamageNumber(hit.Damage, hit.IsCrit, hit.AttackerPeerId == _localPeer)
        {
            Position = enemy.Position + new Vector2((float)GD.RandRange(-8, 8), -56),
        };
        _effects.AddChild(number);
    }

    /// <summary>
    /// The host fired an arrow or fireball. We fly it towards its target for
    /// show; the host decides when and whether it hits.
    /// </summary>
    public void SpawnProjectile(ProjectileSpawn spawn, bool playShooterAnimation = true)
    {
        _enemies.TryGetValue(spawn.TargetEnemyId, out var target);
        if (playShooterAnimation && _players.TryGetValue(spawn.OwnerPeerId, out var shooter))
            shooter.PlayAttack(target?.Position);

        var view = new ProjectileView(spawn.Kind, spawn.Speed, target) { Position = spawn.From.ToGodot() };
        view.TreeExited += () =>
        {
            if (_projectiles.TryGetValue(spawn.Id, out var v) && v == view) _projectiles.Remove(spawn.Id);
        };
        _projectiles[spawn.Id] = view;
        _effects.AddChild(view);
    }

    /// <summary>Level and class for a player's name tag. May arrive before the player is drawn.</summary>
    public void SetCharacterInfo(long peerId, int level, string className)
    {
        _info[peerId] = (level, className);
        if (_players.TryGetValue(peerId, out var view)) view.SetInfo(level, className);
    }

    public void ShowFloatingText(long peerId, string text, Color color, int size = 9)
    {
        if (!_players.TryGetValue(peerId, out var view)) return;
        _effects.AddChild(new FloatingText(text, color, size) { Position = view.Position + new Vector2(0, -84) });
    }

    public void ShowLevelUp(long peerId)
    {
        if (!_players.TryGetValue(peerId, out var view)) return;
        _effects.AddChild(new FloatingText("LEVEL UP!", new Color("ffe680"), 12, life: 1.6) { Position = view.Position + new Vector2(0, -90) });
        _effects.AddChild(new RingEffect(40, new Color("ffe680")) { Position = view.Position });
    }

    /// <summary>Shows a skill the host already resolved: name, area ring, damage, heals and buffs.</summary>
    public void ShowAbility(AbilityEvent e)
    {
        var ability = GameContent.Ability(e.AbilityId);
        _players.TryGetValue(e.CasterPeerId, out var caster);

        EnemyView? firstTarget = null;
        for (int i = 0; i < e.Projectiles.Length; i++)
            SpawnProjectile(e.Projectiles[i], playShooterAnimation: i == 0);

        foreach (var hit in e.Hits)
        {
            if (!_enemies.TryGetValue(hit.EnemyId, out var enemy)) continue;
            firstTarget ??= enemy;
            enemy.PlayHit(hit.HealthAfter);
            _effects.AddChild(new DamageNumber(hit.Damage, hit.IsCrit, e.CasterPeerId == _localPeer)
            {
                Position = enemy.Position + new Vector2((float)GD.RandRange(-8, 8), -56),
            });
        }

        if (caster is not null)
        {
            if (e.Hits.Length > 0) caster.PlayAttack(firstTarget?.Position);
            if (ability is not null)
                _effects.AddChild(new FloatingText(ability.Name, ClassColor(ability.Class), 9) { Position = caster.Position + new Vector2(0, -84) });
        }

        if (ability is { Radius: > 0 })
        {
            Vector2? centre = ability.Targeting == AbilityTargeting.AroundSelf ? caster?.Position : firstTarget?.Position;
            if (centre is { } c)
                _effects.AddChild(new RingEffect(ability.Radius, ClassColor(ability.Class)) { Position = c });
        }

        foreach (var heal in e.Heals)
            if (heal.Amount > 0) ShowFloatingText(heal.PeerId, $"+{heal.Amount}", new Color("6abe30"), 10);

        foreach (long id in e.Buffed)
            if (ability is not null && id != e.CasterPeerId)
                ShowFloatingText(id, ability.Buff == BuffKind.DefensePct ? "Defense up" : "Damage up", new Color("9bd4ff"), 8);
    }

    private static Color ClassColor(CharacterClass c) => c switch
    {
        CharacterClass.Guardian => new Color("ff9b3d"),
        CharacterClass.Ranger => new Color("99e550"),
        _ => new Color("d77bba"),
    };
}

/// <summary>Conversions between the Core vector type and Godot's.</summary>
public static class VecExtensions
{
    public static Vector2 ToGodot(this Vec2 v) => new(v.X, v.Y);
    public static Vec2 ToVec2(this Vector2 v) => new(v.X, v.Y);
}
