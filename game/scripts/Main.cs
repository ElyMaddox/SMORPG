using System.Collections.Generic;
using System.Linq;
using Godot;
using Smorpg.Core.Progression;
using Smorpg.Core.Rules;
using Smorpg.Game.Controls;
using Smorpg.Game.Net;

namespace Smorpg.Game;

/// <summary>
/// Entry point. Shows the character select / create screens and the host/join
/// menu, then swaps in a GameSession. The UI is built in code so the prototype
/// has no fragile scene wiring.
/// </summary>
public partial class Main : Node
{
    private CanvasLayer _menuLayer = null!;
    private Control _selectScreen = null!;
    private Control _createScreen = null!;

    // Select screen
    private OptionButton _characterPick = null!;
    private Label _characterInfo = null!;
    private Button _deleteButton = null!;
    private LineEdit _address = null!;
    private SpinBox _port = null!;
    private Label _status = null!;
    private List<Character> _characters = new();

    // Create screen
    private LineEdit _newName = null!;
    private Label _classInfo = null!;
    private Label _pointsLeft = null!;
    private Label _preview = null!;
    private Label _createStatus = null!;
    private readonly Dictionary<AttributeKind, Label> _attrValue = new();
    private readonly Dictionary<CharacterClass, Button> _classButtons = new();
    private Character _draft = Character.Create("", CharacterClass.Guardian);

    private GameSession? _session;
    private bool _deleteArmed;

    /// <summary>Set by --host/--join: a throwaway character for quick two-window tests.</summary>
    private Character? _quickStartCharacter;

    public override void _Ready()
    {
        InputActions.Register();
        BuildMenu();
        ReloadCharacters();

        Multiplayer.ConnectedToServer += () => SetStatus("Connected.");
        Multiplayer.ConnectionFailed += () => ReturnToMenu("Could not connect. Check the IP, the port and the host's firewall.");
        Multiplayer.ServerDisconnected += () => ReturnToMenu("The host closed the game.");

        ParseCommandLine();
    }

    private Character? SelectedCharacter =>
        _quickStartCharacter ?? (_characterPick.Selected >= 0 && _characterPick.Selected < _characters.Count
            ? _characters[_characterPick.Selected] : null);

    // ---------------- Host / join ----------------

    private void OnHostPressed()
    {
        if (SelectedCharacter is null) { SetStatus("Create a character first."); return; }
        int port = (int)_port.Value;
        var err = NetTransport.Host(Multiplayer, port);
        if (err != Error.Ok)
        {
            SetStatus($"Could not host on port {port}: {err}. Is another game already using it?");
            return;
        }
        StartSession($"Hosting on port {port}. Friends join with your IP address.");
    }

    private void OnJoinPressed()
    {
        if (SelectedCharacter is null) { SetStatus("Create a character first."); return; }
        string address = _address.Text.Trim();
        if (address.Length == 0) address = "127.0.0.1";
        int port = (int)_port.Value;
        var err = NetTransport.Join(Multiplayer, address, port);
        if (err != Error.Ok)
        {
            SetStatus($"Could not start connecting: {err}");
            return;
        }
        StartSession($"Joining {address}:{port}...");
    }

    private void StartSession(string message)
    {
        var character = SelectedCharacter!;
        _menuLayer.Visible = false;
        // The session must have the same node path on every peer for RPCs to match.
        _session = new GameSession
        {
            Name = "Session",
            LocalCharacter = character.Clone(),
            SaveProgress = _quickStartCharacter is null,
        };
        _session.LeaveRequested += () => ReturnToMenu("You left the game.");
        AddChild(_session);
        _session.ShowToast(message);
    }

    private void ReturnToMenu(string message)
    {
        NetTransport.Close(Multiplayer);
        _session?.QueueFree();
        _session = null;
        _quickStartCharacter = null;
        ReloadCharacters(); // pick up XP and levels saved during the session
        _menuLayer.Visible = true;
        SetStatus(message);
    }

    private void SetStatus(string text)
    {
        GD.Print(text);
        _status.Text = text;
    }

    /// <summary>
    /// Optional: "--host" or "--join=1.2.3.4" (after "--" on the Godot command
    /// line) skips the menu, which makes testing two windows quicker. These
    /// quick starts use a throwaway level 1 character that is never saved;
    /// "--class=ranger" or "--class=mystic" picks its class.
    /// </summary>
    private void ParseCommandLine()
    {
        var args = OS.GetCmdlineUserArgs();
        var cls = CharacterClass.Guardian;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--class=") && System.Enum.TryParse<CharacterClass>(arg[8..], ignoreCase: true, out var parsed))
                cls = parsed;
        }
        foreach (var arg in args)
        {
            if (arg == "--host")
            {
                _quickStartCharacter = Character.Create($"Host {cls}", cls);
                CallDeferred(MethodName.OnHostPressed);
                return;
            }
            if (arg.StartsWith("--join"))
            {
                int eq = arg.IndexOf('=');
                _address.Text = eq > 0 ? arg[(eq + 1)..] : "127.0.0.1";
                _quickStartCharacter = Character.Create($"Guest {cls}", cls);
                CallDeferred(MethodName.OnJoinPressed);
                return;
            }
        }
    }

    // ---------------- Character list ----------------

    private void ReloadCharacters(string? select = null)
    {
        _characters = CharacterStore.LoadAll();
        _characterPick.Clear();
        foreach (var c in _characters)
            _characterPick.AddItem($"{c.Name}  ·  Lv {c.Level} {c.Def.Name}");

        int index = select is null ? 0 : _characters.FindIndex(c => c.Name == select);
        if (_characters.Count > 0) _characterPick.Select(Mathf.Max(0, index));
        OnCharacterPicked(_characterPick.Selected);

        if (_characters.Count == 0) ShowCreateScreen();
        else ShowSelectScreen();
    }

    private void OnCharacterPicked(long _)
    {
        _deleteArmed = false;
        _deleteButton.Text = "Delete";
        var c = SelectedCharacter;
        _characterInfo.Text = c is null
            ? "No character yet."
            : $"{c.Def.Role}. {c.Xp} / {c.XpToNextLevel} XP to next level." +
              (c.UnspentAttributePoints + c.UnspentPerkPoints > 0 ? " Has unspent points!" : "");
        _deleteButton.Disabled = c is null;
    }

    private void OnDeletePressed()
    {
        var c = SelectedCharacter;
        if (c is null) return;
        if (!_deleteArmed)
        {
            // Deleting cannot be undone, so it takes a second click.
            _deleteArmed = true;
            _deleteButton.Text = "Really delete?";
            return;
        }
        CharacterStore.Delete(c.Name);
        SetStatus($"Deleted {c.Name}.");
        ReloadCharacters();
    }

    private void ShowSelectScreen()
    {
        _createScreen.Visible = false;
        _selectScreen.Visible = true;
    }

    private void ShowCreateScreen()
    {
        _selectScreen.Visible = false;
        _createScreen.Visible = true;
        _newName.Text = _characters.Count == 0 ? System.Environment.UserName : "";
        _createStatus.Text = "";
        _classButtons[CharacterClass.Guardian].ButtonPressed = true;
        PickClass(CharacterClass.Guardian);
    }

    // ---------------- Create screen ----------------

    private void PickClass(CharacterClass cls)
    {
        _draft = Character.Create("", cls);
        var def = _draft.Def;
        var first = GameContent.AbilitiesFor(cls).First();
        _classInfo.Text = $"{def.Name} ({def.Role}): {def.Description}\nStarts with {first.Name}: {first.Description}";
        RefreshDraft();
    }

    private void ChangeDraftAttribute(AttributeKind a, int delta)
    {
        if (delta > 0) _draft.TrySpendAttribute(a);
        else _draft.TryRefundAttribute(a);
        RefreshDraft();
    }

    private void RefreshDraft()
    {
        var attrs = _draft.Attributes;
        foreach (var (kind, label) in _attrValue)
        {
            int added = _draft.Allocated[kind];
            label.Text = added > 0 ? $"{attrs[kind]} (+{added})" : attrs[kind].ToString();
        }
        _pointsLeft.Text = $"Points to place: {_draft.UnspentAttributePoints} (optional, you can change them any time)";
        var s = _draft.ComputeStats();
        _preview.Text = $"Health {s.MaxHealth}  ·  Attack {s.Attack}  ·  Defense {s.Defense}  ·  Crit {s.CritChance * 100:0}%  ·  Heal power {s.HealPower}";
    }

    private void OnCreatePressed()
    {
        string name = Character.SanitizeName(_newName.Text);
        if (_newName.Text.Trim().Length == 0) { _createStatus.Text = "Give your character a name."; return; }
        if (CharacterStore.Exists(name)) { _createStatus.Text = $"You already have a character called {name}."; return; }

        var c = Character.FromData(_draft.ToData() with { Name = name });
        CharacterStore.Save(c);
        ReloadCharacters(select: c.Name);
        SetStatus($"{c.Name} the {c.Def.Name} is ready. Host or join a game.");
    }

    // ---------------- Layout ----------------

    private void BuildMenu()
    {
        _menuLayer = new CanvasLayer { Layer = 10 };
        AddChild(_menuLayer);

        var bg = new ColorRect { Color = new Color("1d2b3a") };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _menuLayer.AddChild(bg);

        // Smaller default text: the 640x360 canvas is scaled up, and text is
        // drawn at the window's real resolution, so it stays sharp.
        var center = new CenterContainer { Theme = new Theme { DefaultFontSize = 10 } };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _menuLayer.AddChild(center);

        _selectScreen = BuildSelectScreen();
        center.AddChild(_selectScreen);
        _createScreen = BuildCreateScreen();
        center.AddChild(_createScreen);
    }

    private Control BuildSelectScreen()
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(280, 0) };
        box.AddThemeConstantOverride("separation", 6);

        box.AddChild(new Label { Text = "SMORPG prototype", HorizontalAlignment = HorizontalAlignment.Center });

        var pickRow = new HBoxContainer();
        pickRow.AddThemeConstantOverride("separation", 4);
        _characterPick = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _characterPick.ItemSelected += OnCharacterPicked;
        pickRow.AddChild(_characterPick);
        var newButton = new Button { Text = "New" };
        newButton.Pressed += ShowCreateScreen;
        pickRow.AddChild(newButton);
        _deleteButton = new Button { Text = "Delete" };
        _deleteButton.Pressed += OnDeletePressed;
        pickRow.AddChild(_deleteButton);
        box.AddChild(pickRow);

        _characterInfo = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(280, 0),
            Modulate = new Color("cbdbfc"),
        };
        box.AddChild(_characterInfo);

        _address = new LineEdit { PlaceholderText = "Host IP to join (blank = this PC)" };
        box.AddChild(_address);

        _port = new SpinBox { MinValue = 1024, MaxValue = 65535, Value = WorldRules.DefaultPort, Prefix = "Port" };
        box.AddChild(_port);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 6);
        box.AddChild(buttons);

        var host = new Button { Text = "Host game", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        host.Pressed += OnHostPressed;
        buttons.AddChild(host);

        var join = new Button { Text = "Join game", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        join.Pressed += OnJoinPressed;
        buttons.AddChild(join);

        _status = new Label
        {
            Text = "WASD to move, Space or left click to attack, 1-4 for skills, C for your character.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(280, 0),
        };
        box.AddChild(_status);
        return box;
    }

    private Control BuildCreateScreen()
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(420, 0), Visible = false };
        box.AddThemeConstantOverride("separation", 4);

        box.AddChild(new Label { Text = "Create a character", HorizontalAlignment = HorizontalAlignment.Center });

        _newName = new LineEdit { PlaceholderText = "Name", MaxLength = Character.MaxNameLength };
        box.AddChild(_newName);

        var classRow = new HBoxContainer();
        classRow.AddThemeConstantOverride("separation", 4);
        var group = new ButtonGroup();
        foreach (var def in GameContent.Classes)
        {
            var b = new Button
            {
                Text = $"{def.Name}\n{def.Role}",
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = def.Id == CharacterClass.Guardian,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            var id = def.Id;
            b.Pressed += () => PickClass(id);
            _classButtons[id] = b;
            classRow.AddChild(b);
        }
        box.AddChild(classRow);

        _classInfo = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(420, 0),
            Modulate = new Color("cbdbfc"),
        };
        box.AddChild(_classInfo);

        _pointsLeft = new Label();
        box.AddChild(_pointsLeft);

        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 1);
        foreach (var a in AttributeInfo.All)
        {
            grid.AddChild(new Label { Text = a.Short(), CustomMinimumSize = new Vector2(28, 0) });
            var value = new Label { CustomMinimumSize = new Vector2(44, 0) };
            _attrValue[a] = value;
            grid.AddChild(value);
            var minus = new Button { Text = "-", CustomMinimumSize = new Vector2(18, 0) };
            var kind = a;
            minus.Pressed += () => ChangeDraftAttribute(kind, -1);
            grid.AddChild(minus);
            var plus = new Button { Text = "+", CustomMinimumSize = new Vector2(18, 0) };
            plus.Pressed += () => ChangeDraftAttribute(kind, +1);
            grid.AddChild(plus);
            grid.AddChild(new Label { Text = a.Effect(), Modulate = new Color("cbdbfc") });
        }
        box.AddChild(grid);

        _preview = new Label { Modulate = new Color("ffe680") };
        box.AddChild(_preview);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 6);
        var back = new Button { Text = "Back", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        back.Pressed += () => { if (_characters.Count > 0) ShowSelectScreen(); };
        buttons.AddChild(back);
        var create = new Button { Text = "Create", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        create.Pressed += OnCreatePressed;
        buttons.AddChild(create);
        box.AddChild(buttons);

        _createStatus = new Label { Modulate = new Color("ff9b3d"), HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_createStatus);
        return box;
    }
}
