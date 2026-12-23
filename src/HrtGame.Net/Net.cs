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
            _playerByPeer[peer.Id] = host.Connect(bytes => peer.Send(bytes, NetProtocol.Delivery));
        _listener.PeerDisconnectedEvent += (peer, _) =>
        {
            if (_playerByPeer.Remove(peer.Id, out var playerId))
                host.Disconnect(playerId);
        };
        _listener.NetworkReceiveEvent += (peer, reader, _, _) =>
        {
            if (_playerByPeer.TryGetValue(peer.Id, out var playerId))
                host.Receive(playerId, reader.GetRemainingBytes());
            reader.Recycle();
        };
        if (!_manager.Start(port))
            throw new InvalidOperationException($"Could not listen on UDP port {port}");
        Port = _manager.LocalPort;
    }

    public GameHost Host { get; }
    public int Port { get; }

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

    public NetClient(string address, int port = NetProtocol.DefaultPort)
    {
        Client = new GameClient(bytes => _server?.Send(bytes, NetProtocol.Delivery));
        _manager = new NetManager(_listener);
        _listener.PeerConnectedEvent += peer => { _server = peer; IsConnected = true; };
        _listener.PeerDisconnectedEvent += (_, _) => { _server = null; IsConnected = false; };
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

    public void Poll() => _manager.PollEvents();

    public void Dispose() => _manager.Stop();
}
