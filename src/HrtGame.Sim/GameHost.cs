namespace HrtGame.Sim;

/// <summary>
/// Hosts a <see cref="GameSimulation"/> for any number of connections. Knows nothing about sockets:
/// a transport delivers bytes with <see cref="Receive"/> and gets bytes back through the send callback given to <see cref="Connect"/>.
/// </summary>
public sealed class GameHost
{
    private sealed class Connection
    {
        public required int PlayerId { get; init; }
        public required Action<byte[]> Send { get; init; }
        public PlayerInput Input { get; set; }
        public Queue<(PlayerInput Input, uint Seq)> Queue { get; } = new();
        public uint AckSeq { get; set; }
        public InputCommands PendingCommands { get; set; }
        public bool Open { get; set; } = true;
        public bool Welcomed { get; set; }
    }

    private readonly GameSimulation _sim;
    private readonly List<Connection> _connections = new();
    private readonly Dictionary<int, PlayerInput> _inputs = new();
    private const int MaxQueuedInputs = 12;

    private float _accumulator;
    private bool _firstClaimed;

    public GameHost(GameSimulation sim) => _sim = sim;

    public int ConnectionCount => _connections.Count(c => c.Open);

    /// <summary>Registers a client. The first one takes over the simulation's built-in player; later ones are added. Returns the player id, used as the handle for <see cref="Receive"/>. The welcome message goes out with the first snapshot, so the transport can finish setting up first.</summary>
    public int Connect(Action<byte[]> send)
    {
        var player = _firstClaimed ? _sim.AddPlayer() : _sim.Players[0];
        _firstClaimed = true;
        _connections.Add(new Connection { PlayerId = player.Id, Send = send });
        return player.Id;
    }

    /// <summary>Stops sending to a client and removes its player from the world (unless it is the last one, which stays idle).</summary>
    public void Disconnect(int playerId)
    {
        var c = _connections.FirstOrDefault(c => c.PlayerId == playerId);
        if (c is null)
            return;
        c.Open = false;
        c.Input = default;
        c.PendingCommands = InputCommands.None;
        c.Queue.Clear();
        _sim.RemovePlayer(playerId);
    }

    public void Receive(int playerId, ReadOnlySpan<byte> data)
    {
        var c = _connections.FirstOrDefault(c => c.PlayerId == playerId && c.Open);
        if (c is null)
            return;
        switch (Wire.DecodeClient(data))
        {
            case InputMessage m:
                // One-shot commands must survive until the next tick even if a later input overwrites this one.
                c.PendingCommands |= m.Input.Commands;
                var plain = m.Input with { Commands = InputCommands.None };
                if (m.Seq == 0)
                    c.Input = plain;
                else
                {
                    c.Queue.Enqueue((plain, m.Seq));
                    // A client that runs ahead for long loses its oldest inputs rather than lagging further behind.
                    while (c.Queue.Count > MaxQueuedInputs)
                        c.Queue.Dequeue();
                }
                break;
            case CommandMessage m:
                _sim.Handle(m.Command);
                break;
        }
    }

    /// <summary>Advances the simulation in fixed ticks and broadcasts a snapshot after each.</summary>
    public void Update(float delta)
    {
        _accumulator += delta;
        while (_accumulator >= GameSimulation.TickSeconds)
        {
            _accumulator -= GameSimulation.TickSeconds;
            Tick();
        }
    }

    /// <summary>Removes players that no open connection controls, as long as someone is still connected.</summary>
    private void RemoveUncontrolledPlayers()
    {
        var controlled = _connections.Where(c => c.Open).Select(c => c.PlayerId).ToHashSet();
        if (controlled.Count == 0)
            return;
        foreach (var id in _sim.Players.Select(p => p.Id).Where(id => !controlled.Contains(id)).ToList())
            _sim.RemovePlayer(id);
    }

    private void Tick()
    {
        RemoveUncontrolledPlayers();
        _inputs.Clear();
        foreach (var c in _connections.Where(c => c.Open))
        {
            // With no fresh input the previous one repeats, so a late packet never freezes the player.
            if (c.Queue.Count > 0)
            {
                (c.Input, c.AckSeq) = c.Queue.Dequeue();
                _sim.SetInputSeq(c.PlayerId, c.AckSeq);
            }
            _inputs[c.PlayerId] = c.Input with { Commands = c.PendingCommands };
            c.PendingCommands = InputCommands.None;
        }
        _sim.Step(GameSimulation.TickSeconds, _inputs);

        var bytes = Wire.Encode(new SnapshotMessage(_sim.GetSnapshot()));
        foreach (var c in _connections.Where(c => c.Open))
        {
            if (!c.Welcomed)
            {
                c.Welcomed = true;
                c.Send(Wire.Encode(new WelcomeMessage(c.PlayerId)));
            }
            c.Send(bytes);
        }
    }
}

/// <summary>Client-side end of the protocol: decodes host messages and encodes the player's input.</summary>
public sealed class GameClient
{
    private readonly Action<byte[]> _send;

    public GameClient(Action<byte[]> send) => _send = send;

    public int? PlayerId { get; private set; }
    public WorldSnapshot? Latest { get; private set; }

    /// <summary>Events from every snapshot received since the last call, so none are lost if several arrive in one frame.</summary>
    public IReadOnlyList<GameEvent> TakeEvents()
    {
        var events = _events.ToList();
        _events.Clear();
        return events;
    }

    private readonly List<GameEvent> _events = new();

    public void Receive(ReadOnlySpan<byte> data)
    {
        switch (Wire.DecodeServer(data))
        {
            case WelcomeMessage m:
                PlayerId = m.PlayerId;
                break;
            case SnapshotMessage m:
                Latest = m.Snapshot;
                _events.AddRange(m.Snapshot.Events);
                break;
        }
    }

    public void SendInput(PlayerInput input, uint seq = 0) => _send(Wire.Encode(new InputMessage(input, seq)));

    public void SendCommand(GameCommand command) => _send(Wire.Encode(new CommandMessage(command)));
}
