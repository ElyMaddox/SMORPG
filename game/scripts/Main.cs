using Godot;
using Smorpg.Core.Rules;
using Smorpg.Game.Controls;
using Smorpg.Game.Net;

namespace Smorpg.Game;

/// <summary>
/// Entry point. Shows the host/join menu, then swaps in a GameSession.
/// The UI is built in code so the prototype has no fragile scene wiring.
/// </summary>
public partial class Main : Node
{
    private CanvasLayer _menuLayer = null!;
    private LineEdit _name = null!;
    private LineEdit _address = null!;
    private SpinBox _port = null!;
    private Label _status = null!;
    private GameSession? _session;

    public override void _Ready()
    {
        InputActions.Register();
        BuildMenu();

        Multiplayer.ConnectedToServer += () => SetStatus("Connected.");
        Multiplayer.ConnectionFailed += () => ReturnToMenu("Could not connect. Check the IP, the port and the host's firewall.");
        Multiplayer.ServerDisconnected += () => ReturnToMenu("The host closed the game.");

        ParseCommandLine();
    }

    private void OnHostPressed()
    {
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
        _menuLayer.Visible = false;
        // The session must have the same node path on every peer for RPCs to match.
        _session = new GameSession { Name = "Session", LocalPlayerName = _name.Text };
        _session.LeaveRequested += () => ReturnToMenu("You left the game.");
        AddChild(_session);
        _session.ShowToast(message);
    }

    private void ReturnToMenu(string message)
    {
        NetTransport.Close(Multiplayer);
        _session?.QueueFree();
        _session = null;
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
    /// line) skips the menu, which makes testing two windows quicker.
    /// </summary>
    private void ParseCommandLine()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--host") { CallDeferred(MethodName.OnHostPressed); return; }
            if (arg.StartsWith("--join"))
            {
                int eq = arg.IndexOf('=');
                _address.Text = eq > 0 ? arg[(eq + 1)..] : "127.0.0.1";
                CallDeferred(MethodName.OnJoinPressed);
                return;
            }
        }
    }

    private void BuildMenu()
    {
        _menuLayer = new CanvasLayer { Layer = 10 };
        AddChild(_menuLayer);

        var bg = new ColorRect { Color = new Color("1d2b3a") };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _menuLayer.AddChild(bg);

        // Smaller default text: the 640x360 canvas is scaled up, and text is
        // drawn at the window's real resolution, so it stays sharp.
        var center = new CenterContainer { Theme = new Theme { DefaultFontSize = 11 } };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _menuLayer.AddChild(center);

        var box = new VBoxContainer { CustomMinimumSize = new Vector2(240, 0) };
        box.AddThemeConstantOverride("separation", 6);
        center.AddChild(box);

        box.AddChild(new Label { Text = "SMORPG prototype", HorizontalAlignment = HorizontalAlignment.Center });

        _name = new LineEdit { PlaceholderText = "Your name", MaxLength = 16, Text = System.Environment.UserName };
        box.AddChild(_name);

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
            Text = "WASD to move, Space or left click to attack.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(240, 0),
        };
        box.AddChild(_status);
    }
}
