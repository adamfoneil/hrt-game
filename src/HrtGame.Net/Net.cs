using LiteNetLib;
using HrtGame.Sim;

namespace HrtGame.Net;

/// <summary>Connection constants shared by server and client.</summary>
public static class NetProtocol
{
    public const string ConnectionKey = "hrt-game-v1";
    public const int DefaultPort = 9050;

    // Everything is reliable and ordered for now: inputs carry one-shot commands and snapshots carry events.
    public const DeliveryMethod Delivery = DeliveryMethod.ReliableOrdered;
}

/// <summary>Runs a <see cref="GameHost"/> over UDP (LiteNetLib). Call <see cref="Poll"/> every frame.</summary>
public sealed class NetServer : IDisposable
{
    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _manager;
    private readonly Dictionary<int, int> _playerByPeer = new();

    public NetServer(GameHost host, int port = NetProtocol.DefaultPort)
    {
        Host = host;
        _manager = new NetManager(_listener);
        _listener.ConnectionRequestEvent += request => request.AcceptIfKey(NetProtocol.ConnectionKey);
        _listener.PeerConnectedEvent += peer =>
        {
            _playerByPeer[peer.Id] = host.Connect(bytes => peer.Send(bytes, NetProtocol.Delivery));
            Log?.Invoke($"Peer {peer.Id} connected from {peer.Address}:{peer.Port} as player {_playerByPeer[peer.Id]}");
        };
        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            if (_playerByPeer.Remove(peer.Id, out var playerId))
                host.Disconnect(playerId);
            Log?.Invoke($"Peer {peer.Id} disconnected: {info.Reason}");
        };
        _listener.NetworkErrorEvent += (endPoint, error) => Log?.Invoke($"Network error from {endPoint}: {error}");
        _listener.NetworkReceiveEvent += (peer, reader, _, _) =>
        {
            try
            {
                if (_playerByPeer.TryGetValue(peer.Id, out var playerId))
                    host.Receive(playerId, reader.GetRemainingBytes());
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException)
            {
                Log?.Invoke($"Ignoring a bad message from peer {peer.Id}: {ex.Message}");
            }
            reader.Recycle();
        };
        if (!_manager.Start(port))
            throw new InvalidOperationException($"Could not listen on UDP port {port}");
        Port = _manager.LocalPort;
    }

    public GameHost Host { get; }
    public int Port { get; }

    /// <summary>Receives connection events and problems, for a server log.</summary>
    public Action<string>? Log { get; set; }

    public long BytesSent => _manager.Statistics.BytesSent;
    public long BytesReceived => _manager.Statistics.BytesReceived;

    /// <summary>Round-trip time and packet loss for each connected peer.</summary>
    public IEnumerable<string> DescribePeers()
    {
        var peers = new List<NetPeer>();
        _manager.GetPeers(peers, ConnectionState.Connected);
        return peers.Select(p => $"#{p.Id} {p.Address} ping {p.Ping}ms loss {p.Statistics.PacketLossPercent:F1}%");
    }

    public void Poll(float delta)
    {
        _manager.PollEvents();
        Host.Update(delta);
    }

    public void Dispose() => _manager.Stop();
}

/// <summary>Connects a <see cref="GameClient"/> to a remote <see cref="NetServer"/>. Call <see cref="Poll"/> every frame.</summary>
public sealed class NetClient : IDisposable
{
    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _manager;
    private NetPeer? _server;
    private bool _everConnected;

    public NetClient(string address, int port = NetProtocol.DefaultPort)
    {
        Client = new GameClient(bytes => _server?.Send(bytes, NetProtocol.Delivery));
        _manager = new NetManager(_listener);
        _listener.PeerConnectedEvent += peer => { _server = peer; IsConnected = true; _everConnected = true; };
        _listener.PeerDisconnectedEvent += (_, info) =>
        {
            _server = null;
            IsConnected = false;
            DisconnectReason = info.Reason.ToString();
        };
        _listener.NetworkReceiveEvent += (_, reader, _, _) =>
        {
            Client.Receive(reader.GetRemainingBytes());
            reader.Recycle();
        };
        _manager.Start();
        _manager.Connect(address, port, NetProtocol.ConnectionKey);
    }

    public GameClient Client { get; }
    public bool IsConnected { get; private set; }
    public bool WasConnected => _everConnected;

    /// <summary>Why the connection ended or failed (for example Timeout or ConnectionFailed); null while it is up.</summary>
    public string? DisconnectReason { get; private set; }

    /// <summary>Round-trip time to the host in milliseconds, or -1 when not connected.</summary>
    public int PingMs => _server?.Ping ?? -1;

    public void Poll() => _manager.PollEvents();

    public void Dispose() => _manager.Stop();
}
