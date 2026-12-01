using System;
using System.IO;
using System.Text;
using Smorpg.Core.Progression;
using Smorpg.Core.Sim;

namespace Smorpg.Core.Net;

public readonly record struct PlayerSnapshot(long PeerId, string Name, Vec2 Position, Facing Facing, int Health, int MaxHealth, CharacterClass Class);

public readonly record struct EnemySnapshot(int Id, EnemyKind Kind, Vec2 Position, int Health, int MaxHealth)
{
    public bool IsAlive => Health > 0;
}

/// <summary>Everything a client needs to draw the world, sent ~20 times a second.</summary>
public sealed record WorldSnapshot(uint Tick, PlayerSnapshot[] Players, EnemySnapshot[] Enemies);

/// <summary>
/// A player's full character (class, level, XP, points, hotbar). The host sends
/// it reliably to everyone whenever it changes; clients derive displayed stats
/// from it with the same Core rules the host uses.
/// </summary>
public sealed record CharacterSheet(long PeerId, CharacterData Data);

/// <summary>
/// Compact binary encoding for network messages. Kept in Core (not Godot) so
/// it can be tested, and so a future Steam or EOS transport can reuse it.
/// </summary>
public static class Codec
{
    private const byte SnapshotVersion = 2;
    private const byte AttackVersion = 2;
    private const byte ProjectileVersion = 1;
    private const byte CharacterVersion = 1;
    private const byte SheetVersion = 1;
    private const byte AbilityVersion = 2;

    /// <summary>Cap on lists read from the network so a bad packet cannot allocate huge arrays.</summary>
    private const int MaxListLength = 256;

    public static byte[] Encode(WorldSnapshot s)
    {
        using var ms = new MemoryStream(64 + s.Players.Length * 40 + s.Enemies.Length * 20);
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(SnapshotVersion);
            w.Write(s.Tick);
            w.Write((byte)s.Players.Length);
            foreach (var p in s.Players)
            {
                w.Write(p.PeerId);
                w.Write(p.Name);
                w.Write(p.Position.X);
                w.Write(p.Position.Y);
                w.Write((byte)p.Facing);
                w.Write(p.Health);
                w.Write(p.MaxHealth);
                w.Write((byte)p.Class);
            }
            w.Write((ushort)s.Enemies.Length);
            foreach (var e in s.Enemies)
            {
                w.Write(e.Id);
                w.Write((byte)e.Kind);
                w.Write(e.Position.X);
                w.Write(e.Position.Y);
                w.Write(e.Health);
                w.Write(e.MaxHealth);
            }
        }
        return ms.ToArray();
    }

    public static WorldSnapshot DecodeSnapshot(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        byte version = r.ReadByte();
        if (version != SnapshotVersion)
            throw new InvalidDataException($"Unsupported snapshot version {version}.");
        uint tick = r.ReadUInt32();

        var players = new PlayerSnapshot[r.ReadByte()];
        for (int i = 0; i < players.Length; i++)
        {
            players[i] = new PlayerSnapshot(
                r.ReadInt64(), r.ReadString(), new Vec2(r.ReadSingle(), r.ReadSingle()),
                (Facing)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), (CharacterClass)r.ReadByte());
        }

        var enemies = new EnemySnapshot[r.ReadUInt16()];
        for (int i = 0; i < enemies.Length; i++)
        {
            enemies[i] = new EnemySnapshot(
                r.ReadInt32(), (EnemyKind)r.ReadByte(), new Vec2(r.ReadSingle(), r.ReadSingle()),
                r.ReadInt32(), r.ReadInt32());
        }
        return new WorldSnapshot(tick, players, enemies);
    }

    public static byte[] Encode(AttackEvent e)
    {
        using var ms = new MemoryStream(32);
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(AttackVersion);
            w.Write(e.AttackerPeerId);
            w.Write(e.TargetEnemyId);
            w.Write(e.Damage);
            w.Write(e.IsCrit);
            w.Write(e.TargetHealthAfter);
            w.Write(e.Killed);
            w.Write(e.ProjectileId);
        }
        return ms.ToArray();
    }

    public static AttackEvent DecodeAttack(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        byte version = r.ReadByte();
        if (version != AttackVersion)
            throw new InvalidDataException($"Unsupported attack event version {version}.");
        return new AttackEvent(r.ReadInt64(), r.ReadInt32(), r.ReadInt32(), r.ReadBoolean(), r.ReadInt32(), r.ReadBoolean(), r.ReadInt32());
    }

    // ---------------- Projectiles ----------------

    public static byte[] Encode(ProjectileSpawn p) => Write(ProjectileVersion, w => WriteProjectile(w, p));

    public static ProjectileSpawn DecodeProjectile(byte[] data) => Read(data, ProjectileVersion, "projectile", ReadProjectile);

    private static void WriteProjectile(BinaryWriter w, ProjectileSpawn p)
    {
        w.Write(p.Id);
        w.Write(p.OwnerPeerId);
        w.Write((byte)p.Kind);
        w.Write(p.From.X);
        w.Write(p.From.Y);
        w.Write(p.TargetEnemyId);
        w.Write(p.Speed);
    }

    private static ProjectileSpawn ReadProjectile(BinaryReader r) => new(
        r.ReadInt32(), r.ReadInt64(), (ProjectileKind)r.ReadByte(), new Vec2(r.ReadSingle(), r.ReadSingle()), r.ReadInt32(), r.ReadSingle());

    // ---------------- Characters ----------------

    public static byte[] Encode(CharacterData c) => Write(CharacterVersion, w => WriteCharacter(w, c));

    public static CharacterData DecodeCharacter(byte[] data) => Read(data, CharacterVersion, "character", ReadCharacter);

    public static byte[] Encode(CharacterSheet s) => Write(SheetVersion, w =>
    {
        w.Write(s.PeerId);
        WriteCharacter(w, s.Data);
    });

    public static CharacterSheet DecodeSheet(byte[] data) =>
        Read(data, SheetVersion, "character sheet", r => new CharacterSheet(r.ReadInt64(), ReadCharacter(r)));

    private static void WriteCharacter(BinaryWriter w, CharacterData c)
    {
        w.Write(c.Name);
        w.Write((byte)c.Class);
        w.Write((byte)c.Level);
        w.Write(c.Xp);
        w.Write((byte)c.Allocated.Length);
        foreach (var v in c.Allocated) w.Write((short)v);
        w.Write((byte)c.Perks.Length);
        foreach (var p in c.Perks)
        {
            w.Write(p.Id);
            w.Write((byte)p.Rank);
        }
        w.Write((byte)c.Loadout.Length);
        foreach (var id in c.Loadout) w.Write(id ?? "");
    }

    private static CharacterData ReadCharacter(BinaryReader r)
    {
        string name = r.ReadString();
        var cls = (CharacterClass)r.ReadByte();
        int level = r.ReadByte();
        int xp = r.ReadInt32();
        var alloc = new int[r.ReadByte()];
        for (int i = 0; i < alloc.Length; i++) alloc[i] = r.ReadInt16();
        var perks = new PerkRank[r.ReadByte()];
        for (int i = 0; i < perks.Length; i++) perks[i] = new PerkRank(r.ReadString(), r.ReadByte());
        var loadout = new string[r.ReadByte()];
        for (int i = 0; i < loadout.Length; i++) loadout[i] = r.ReadString();
        return new CharacterData(name, cls, level, xp, alloc, perks, loadout);
    }

    // ---------------- Abilities ----------------

    public static byte[] Encode(AbilityEvent e) => Write(AbilityVersion, w =>
    {
        w.Write(e.CasterPeerId);
        w.Write(e.AbilityId);
        w.Write(e.Cooldown);
        w.Write((ushort)e.Hits.Length);
        foreach (var h in e.Hits)
        {
            w.Write(h.EnemyId);
            w.Write(h.Damage);
            w.Write(h.IsCrit);
            w.Write(h.HealthAfter);
            w.Write(h.Killed);
        }
        w.Write((byte)e.Heals.Length);
        foreach (var h in e.Heals)
        {
            w.Write(h.PeerId);
            w.Write(h.Amount);
            w.Write(h.HealthAfter);
        }
        w.Write((byte)e.Buffed.Length);
        foreach (var id in e.Buffed) w.Write(id);
        w.Write((byte)e.Projectiles.Length);
        foreach (var p in e.Projectiles) WriteProjectile(w, p);
    });

    public static AbilityEvent DecodeAbility(byte[] data) => Read(data, AbilityVersion, "ability event", r =>
    {
        long caster = r.ReadInt64();
        string id = r.ReadString();
        double cooldown = r.ReadDouble();
        var hits = new AbilityHit[CheckLength(r.ReadUInt16())];
        for (int i = 0; i < hits.Length; i++)
            hits[i] = new AbilityHit(r.ReadInt32(), r.ReadInt32(), r.ReadBoolean(), r.ReadInt32(), r.ReadBoolean());
        var heals = new AbilityHeal[r.ReadByte()];
        for (int i = 0; i < heals.Length; i++)
            heals[i] = new AbilityHeal(r.ReadInt64(), r.ReadInt32(), r.ReadInt32());
        var buffed = new long[r.ReadByte()];
        for (int i = 0; i < buffed.Length; i++) buffed[i] = r.ReadInt64();
        var projectiles = new ProjectileSpawn[r.ReadByte()];
        for (int i = 0; i < projectiles.Length; i++) projectiles[i] = ReadProjectile(r);
        return new AbilityEvent(caster, id, cooldown, hits, heals, buffed, projectiles);
    });

    // ---------------- Helpers ----------------

    private static byte[] Write(byte version, Action<BinaryWriter> body)
    {
        using var ms = new MemoryStream(64);
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(version);
            body(w);
        }
        return ms.ToArray();
    }

    private static T Read<T>(byte[] data, byte expectedVersion, string what, Func<BinaryReader, T> body)
    {
        using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        byte version = r.ReadByte();
        if (version != expectedVersion)
            throw new InvalidDataException($"Unsupported {what} version {version}.");
        return body(r);
    }

    private static int CheckLength(int n) =>
        n <= MaxListLength ? n : throw new InvalidDataException($"List too long ({n}).");
}
