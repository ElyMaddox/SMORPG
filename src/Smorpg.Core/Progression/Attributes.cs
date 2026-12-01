using System;

namespace Smorpg.Core.Progression;

/// <summary>The six D&amp;D-style attributes. Each one does one easy-to-explain thing.</summary>
public enum AttributeKind : byte
{
    Strength = 0,
    Dexterity = 1,
    Constitution = 2,
    Intelligence = 3,
    Wisdom = 4,
    Charisma = 5,
}

public static class AttributeInfo
{
    public const int Count = 6;

    public static readonly AttributeKind[] All =
    {
        AttributeKind.Strength, AttributeKind.Dexterity, AttributeKind.Constitution,
        AttributeKind.Intelligence, AttributeKind.Wisdom, AttributeKind.Charisma,
    };

    public static string Short(this AttributeKind a) => a switch
    {
        AttributeKind.Strength => "STR",
        AttributeKind.Dexterity => "DEX",
        AttributeKind.Constitution => "CON",
        AttributeKind.Intelligence => "INT",
        AttributeKind.Wisdom => "WIS",
        AttributeKind.Charisma => "CHA",
        _ => "?",
    };

    /// <summary>One line for tooltips and the character screen.</summary>
    public static string Effect(this AttributeKind a) => a switch
    {
        AttributeKind.Strength => "Guardian attack power",
        AttributeKind.Dexterity => "Ranger attack power, critical hit chance",
        AttributeKind.Constitution => "Max health and defense",
        AttributeKind.Intelligence => "Mystic attack power",
        AttributeKind.Wisdom => "Healing power",
        AttributeKind.Charisma => "Shorter skill cooldowns",
        _ => "",
    };
}

/// <summary>A value for each of the six attributes.</summary>
public readonly record struct AttributeSet(int Str, int Dex, int Con, int Int, int Wis, int Cha)
{
    public static readonly AttributeSet Zero = default;

    public int this[AttributeKind a] => a switch
    {
        AttributeKind.Strength => Str,
        AttributeKind.Dexterity => Dex,
        AttributeKind.Constitution => Con,
        AttributeKind.Intelligence => Int,
        AttributeKind.Wisdom => Wis,
        AttributeKind.Charisma => Cha,
        _ => throw new ArgumentOutOfRangeException(nameof(a)),
    };

    public AttributeSet With(AttributeKind a, int value) => a switch
    {
        AttributeKind.Strength => this with { Str = value },
        AttributeKind.Dexterity => this with { Dex = value },
        AttributeKind.Constitution => this with { Con = value },
        AttributeKind.Intelligence => this with { Int = value },
        AttributeKind.Wisdom => this with { Wis = value },
        AttributeKind.Charisma => this with { Cha = value },
        _ => throw new ArgumentOutOfRangeException(nameof(a)),
    };

    public int Total => Str + Dex + Con + Int + Wis + Cha;

    public static AttributeSet operator +(AttributeSet a, AttributeSet b) =>
        new(a.Str + b.Str, a.Dex + b.Dex, a.Con + b.Con, a.Int + b.Int, a.Wis + b.Wis, a.Cha + b.Cha);

    public int[] ToArray() => new[] { Str, Dex, Con, Int, Wis, Cha };

    public static AttributeSet FromArray(int[]? v) =>
        v is { Length: AttributeInfo.Count } ? new(v[0], v[1], v[2], v[3], v[4], v[5]) : Zero;
}
