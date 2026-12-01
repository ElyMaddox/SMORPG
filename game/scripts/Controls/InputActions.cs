using Godot;

namespace Smorpg.Game.Controls;

/// <summary>
/// Every control maps to a small set of intents (move, attack, skill 1-4, character screen) so
/// a gamepad or touch layout can be added later without touching gameplay.
/// Actions are registered in code so the bindings live in one readable place.
/// </summary>
public static class InputActions
{
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";
    public const string MoveUp = "move_up";
    public const string MoveDown = "move_down";
    public const string Attack = "attack";
    public const string Skill1 = "skill_1";
    public const string Skill2 = "skill_2";
    public const string Skill3 = "skill_3";
    public const string Skill4 = "skill_4";
    public const string CharacterPanel = "character_panel";

    /// <summary>Developer shortcut: +1 level. Only works in debug builds (running from the editor).</summary>
    public const string DevLevelUp = "dev_level_up";

    private static readonly string[] Skills = { Skill1, Skill2, Skill3, Skill4 };

    /// <summary>The action for ability slot 0 to 3.</summary>
    public static string Skill(int slot) => Skills[slot];

    public static void Register()
    {
        AddKeys(MoveLeft, Key.A, Key.Left);
        AddKeys(MoveRight, Key.D, Key.Right);
        AddKeys(MoveUp, Key.W, Key.Up);
        AddKeys(MoveDown, Key.S, Key.Down);
        AddKeys(Attack, Key.Space);
        AddMouse(Attack, MouseButton.Left);
        AddKeys(Skill1, Key.Key1);
        AddKeys(Skill2, Key.Key2);
        AddKeys(Skill3, Key.Key3);
        AddKeys(Skill4, Key.Key4);
        AddKeys(CharacterPanel, Key.C);
        AddKeys(DevLevelUp, Key.F9);
    }

    /// <summary>WASD as a normalised direction, with +Y pointing down the screen.</summary>
    public static Vector2 MoveVector() =>
        Godot.Input.GetVector(MoveLeft, MoveRight, MoveUp, MoveDown);

    private static void Ensure(string action)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
    }

    private static void AddKeys(string action, params Key[] keys)
    {
        Ensure(action);
        foreach (var key in keys)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    private static void AddMouse(string action, MouseButton button)
    {
        Ensure(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
