using System;
using System.IO;
using System.Text;
using Smorpg.Core.Sim;

namespace Smorpg.Core.Net;

public readonly record struct PlayerSnapshot(long PeerId, string Name, Vec2 Position, Facing Facing, int Health, int MaxHealth);

public readonly record struct EnemySnapshot(int Id, EnemyKind Kind, Vec2 Position, int Health, int MaxHealth)
{
    public bool IsAlive => Health > 0;
}

/// <summary>Everything a client needs to draw the world, sent ~20 times a second.</summary>
public sealed record WorldSnapshot(uint Tick, PlayerSnapshot[] Players, EnemySnapshot[] Enemies);

/// <summary>
/// Compact binary encoding for network messages. Kept in Core (not Godot) so
/// it can be tested, and so a future Steam or EOS transport can reuse it.
/// </summary>
public static class Codec
{
    private const byte SnapshotVersion = 1;
    private const byte AttackVersion = 1;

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
                (Facing)r.ReadByte(), r.ReadInt32(), r.ReadInt32());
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
        }
        return ms.ToArray();
    }

    public static AttackEvent DecodeAttack(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        byte version = r.ReadByte();
        if (version != AttackVersion)
            throw new InvalidDataException($"Unsupported attack event version {version}.");
        return new AttackEvent(r.ReadInt64(), r.ReadInt32(), r.ReadInt32(), r.ReadBoolean(), r.ReadInt32(), r.ReadBoolean());
    }
}
