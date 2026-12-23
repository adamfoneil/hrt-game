using Chroma;
using Chroma.Graphics;
using Chroma.Input;
using HrtGame.Net;
using HrtGame.Sim;
using System.Drawing;
using Color = Chroma.Graphics.Color;

namespace HrtGame;

// Lobby: the title screen, hosting (with shareable join codes) and joining by pasting a code.
internal partial class GameCore
{
    private enum Screen { None, Title, Join }

    private const float ConnectTimeoutSeconds = 8f;

    private Screen _screen = Screen.Title;
    private string _joinText = "";
    private string? _lobbyMessage;
    private NetServer? _server;
    private NetClient? _netClient;
    private bool _connecting;
    private float _connectingFor;
    private volatile string? _internetCode;
    private volatile string? _lanCode;
    private volatile bool _codesReady;
    private Rectangle _singleBox, _hostBox, _joinBox, _connectBox, _backBox;

    private string? _notice;
    private float _noticeUntil;

    private void ShowNotice(string text)
    {
        _notice = text;
        _noticeUntil = _clock + 4f;
    }

    /// <summary>Joiners: ping, plus a warning when the host has gone quiet (a frozen game should say why).</summary>
    private void DrawConnectionStatus(RenderContext context)
    {
        if (_netClient is null || _snap is null)
            return;
        context.DrawString($"ping {_netClient.PingMs} ms", 10, 8, Color.Gray);
        if (_sinceSnapshot > 1f)
            context.DrawString($"No data from host for {_sinceSnapshot:F0}s - connection stalled or host down", 10, 28, Color.Red);
    }

    private void DrawNotice(RenderContext context)
    {
        if (_notice is not null && _clock < _noticeUntil)
            context.DrawString(_notice, 10, 76, Color.Orange);
    }

    private bool IsHosting => _server is not null;

    /// <summary>Stops any network activity. Call after the game window closes.</summary>
    public void Shutdown()
    {
        _server?.Dispose();
        _netClient?.Dispose();
    }

    private void HandleLobbyKey(KeyEventArgs e)
    {
        if (_screen == Screen.Title)
        {
            if (e.KeyCode is KeyCode.Alpha1 or KeyCode.Return)
                _screen = Screen.None;
            else if (e.KeyCode == KeyCode.Alpha2)
                BeginHosting();
            else if (e.KeyCode == KeyCode.Alpha3)
                OpenJoin();
            else if (e.KeyCode == KeyCode.Escape)
                Quit();
            return;
        }

        switch (e.KeyCode)
        {
            case KeyCode.Escape:
                _screen = Screen.Title;
                _lobbyMessage = null;
                break;
            case KeyCode.Return:
                TryJoin();
                break;
            case KeyCode.Backspace when _joinText.Length > 0:
                _joinText = _joinText[..^1];
                break;
            case KeyCode.V when e.IsAnyControlPressed && Clipboard.HasText:
                _joinText = CleanCode(Clipboard.Text);
                break;
        }
    }

    protected override void TextInput(TextInputEventArgs e)
    {
        if (_screen == Screen.Join)
            _joinText = CleanCode(_joinText + e.Text);
    }

    private static string CleanCode(string? text) =>
        new((text ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-').Take(14).ToArray());

    private bool HandleLobbyClick(Point p)
    {
        if (_screen == Screen.Title)
        {
            if (_singleBox.Contains(p))
                _screen = Screen.None;
            else if (_hostBox.Contains(p))
                BeginHosting();
            else if (_joinBox.Contains(p))
                OpenJoin();
            return true;
        }
        if (_screen == Screen.Join)
        {
            if (_connectBox.Contains(p))
                TryJoin();
            else if (_backBox.Contains(p))
            {
                _screen = Screen.Title;
                _lobbyMessage = null;
            }
            return true;
        }
        return false;
    }

    private void OpenJoin()
    {
        _screen = Screen.Join;
        _lobbyMessage = null;
        _joinText = Clipboard.HasText && JoinCode.TryDecode(Clipboard.Text, out _) ? CleanCode(Clipboard.Text) : "";
    }

    private void BeginHosting()
    {
        NetServer server;
        try
        {
            server = new NetServer(new GameHost(_sim!), NetProtocol.DefaultPort);
        }
        catch (InvalidOperationException)
        {
            _lobbyMessage = $"Could not listen on UDP port {NetProtocol.DefaultPort} (already in use?)";
            return;
        }

        // The host plays through the same host as everybody else, just without the network in between.
        GameClient? local = null;
        var id = server.Host.Connect(bytes => local!.Receive(bytes));
        local = new GameClient(bytes => server.Host.Receive(id, bytes));

        _server = server;
        _client = local;
        _pump = server.Poll;
        ResetForClientMode();
        _screen = Screen.None;
        _menuOpen = true;

        var port = server.Port;
        _ = Task.Run(async () =>
        {
            if (AddressFinder.FindLocal() is { } lan)
                _lanCode = JoinCode.Encode(lan, port);
            if (await AddressFinder.FindPublicAsync() is { } pub)
                _internetCode = JoinCode.Encode(pub, port);
            _codesReady = true;
        });
    }

    private void TryJoin()
    {
        if (!JoinCode.TryDecode(_joinText, out var endpoint))
        {
            _lobbyMessage = "That code doesn't look right. Check it and try again.";
            return;
        }

        _netClient = new NetClient(endpoint.Address.ToString(), endpoint.Port);
        _client = _netClient.Client;
        _pump = _ => _netClient.Poll();
        _predictor = new MovementPredictor(_stealthOptions);
        ResetForClientMode();
        _connecting = true;
        _connectingFor = 0;
        _screen = Screen.None;
        _menuOpen = false;
    }

    private void CancelJoin(string message)
    {
        _netClient?.Dispose();
        _netClient = null;
        _client = null;
        _pump = null;
        _predictor = null;
        _connecting = false;
        _mapGeneration = -1;
        Sync();
        _menuOpen = true;
        _screen = Screen.Join;
        _lobbyMessage = message;
    }

    /// <summary>Drops the local view so nothing stale is drawn until the first snapshot from the host arrives.</summary>
    private void ResetForClientMode()
    {
        _snap = null!;
        _mapGeneration = -1;
        _lastTick = -1;
        _dialogOpen = false;
    }

    private void UpdateConnecting(float delta)
    {
        if (_netClient is { WasConnected: true, IsConnected: false })
        {
            CancelJoin($"Lost connection to the host ({_netClient.DisconnectReason}).");
            return;
        }
        if (!_connecting)
            return;
        if (_snap is not null)
        {
            _connecting = false;
            return;
        }
        _connectingFor += delta;
        if (_connectingFor > ConnectTimeoutSeconds)
            CancelJoin($"Could not connect to the host ({_netClient?.DisconnectReason ?? "no reply"}). Check the code, and that the host's UDP port is reachable.");
    }

    private void DrawConnecting(RenderContext context)
    {
        context.DrawString(_connecting ? "Connecting to host...  (Esc to cancel)" : "Starting...", 20, 20, Color.White);
    }

    private void DrawLobby(RenderContext context, int vw, int vh)
    {
        context.Rectangle(ShapeMode.Fill, 0, 0, vw, vh, new Color(0, 0, 0, 200));
        const int w = 560;
        var h = _screen == Screen.Title ? 286 : 250;
        var x = (vw - w) / 2;
        var y = (vh - h) / 2;
        context.Rectangle(ShapeMode.Fill, x, y, w, h, new Color(20, 20, 30, 240));
        context.Rectangle(ShapeMode.Stroke, x, y, w, h, Color.White);
        context.DrawString("HRT", x + 20, y + 16, Color.White);

        if (_screen == Screen.Title)
        {
            _singleBox = new Rectangle(x + 20, y + 60, w - 40, 44);
            _hostBox = new Rectangle(x + 20, y + 116, w - 40, 44);
            _joinBox = new Rectangle(x + 20, y + 172, w - 40, 44);
            Button(context, _singleBox, "[1] Single player (Enter)", new Color(40, 130, 60));
            Button(context, _hostBox, "[2] Host a game - friends join with a code", new Color(50, 50, 70));
            Button(context, _joinBox, "[3] Join a game - paste a code", new Color(50, 50, 70));
            context.DrawString(_lobbyMessage ?? "Esc quits.", x + 20, y + 236, _lobbyMessage is null ? Color.Gray : Color.Orange);
            return;
        }

        context.DrawString("Join a game", x + 100, y + 16, Color.White);
        context.DrawString("Paste the join code from the host (Ctrl+V), then press Enter.", x + 20, y + 56, Color.Gray);
        context.Rectangle(ShapeMode.Fill, x + 20, y + 88, w - 40, 44, new Color(10, 10, 16));
        context.Rectangle(ShapeMode.Stroke, x + 20, y + 88, w - 40, 44, Color.White);
        var caret = (int)(Environment.TickCount64 / 500) % 2 == 0 ? "_" : " ";
        context.DrawString(_joinText + caret, x + 34, y + 100, Color.White);
        _connectBox = new Rectangle(x + 20, y + 148, 250, 44);
        _backBox = new Rectangle(x + 290, y + 148, 250, 44);
        Button(context, _connectBox, "Connect (Enter)", new Color(40, 130, 60));
        Button(context, _backBox, "Back (Esc)", new Color(50, 50, 70));
        if (_lobbyMessage is not null)
            context.DrawString(_lobbyMessage, x + 20, y + 210, Color.Orange);
    }

    private static void Button(RenderContext context, Rectangle box, string label, Color fill)
    {
        context.Rectangle(ShapeMode.Fill, box.X, box.Y, box.Width, box.Height, fill);
        context.DrawString(label, box.X + 14, box.Y + 12, Color.White);
    }

    /// <summary>Join codes and player count, shown to the host while hosting.</summary>
    private void DrawHostInfo(RenderContext context)
    {
        if (!IsHosting)
            return;
        var players = _snap?.Players.Count ?? 1;
        context.DrawString($"HOSTING - players: {players}", 10, 8, Color.White);
        if (!_codesReady)
        {
            context.DrawString("Looking up your address...", 10, 28, Color.Gray);
            return;
        }
        if (_internetCode is not null)
            context.DrawString($"Internet code: {_internetCode} (C to copy; needs UDP {_server!.Port} forwarded)", 10, 28, Color.Yellow);
        if (_lanCode is not null)
            context.DrawString($"Same network code: {_lanCode} (L to copy)", 10, 48, Color.Yellow);
    }

    private bool HandleHostKey(KeyEventArgs e)
    {
        if (!IsHosting)
            return false;
        if (e.KeyCode == KeyCode.C && (_internetCode ?? _lanCode) is { } code)
            Clipboard.Text = code;
        else if (e.KeyCode == KeyCode.L && _lanCode is { } lan)
            Clipboard.Text = lan;
        else
            return false;
        return true;
    }
}
