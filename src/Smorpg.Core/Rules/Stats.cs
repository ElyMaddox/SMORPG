namespace Smorpg.Core.Rules;

/// <summary>Combat stats. Later these come from class data, level and gear.</summary>
public readonly record struct Stats(int MaxHealth, int Attack, int Defense, float CritChance)
{
    public static readonly Stats StarterHero = new(MaxHealth: 100, Attack: 12, Defense: 2, CritChance: 0.10f);
    public static readonly Stats TrainingDummy = new(MaxHealth: 120, Attack: 0, Defense: 0, CritChance: 0f);
}
