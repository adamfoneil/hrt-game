using System.Text.Json;
using System.Text.Json.Serialization;

namespace HrtGame.Sim;

/// <summary>Messages a client sends to the host.</summary>
[JsonDerivedType(typeof(InputMessage), nameof(InputMessage))]
[JsonDerivedType(typeof(CommandMessage), nameof(CommandMessage))]
public abstract record ClientMessage;

/// <summary>Seq 0 means unsequenced (latest input wins). A positive Seq is queued and consumed one per host tick, then echoed back in the snapshot so the client can reconcile its prediction.</summary>
public sealed record InputMessage(PlayerInput Input, uint Seq = 0) : ClientMessage;

public sealed record CommandMessage(GameCommand Command) : ClientMessage;

/// <summary>Messages the host sends to a client.</summary>
[JsonDerivedType(typeof(WelcomeMessage), nameof(WelcomeMessage))]
[JsonDerivedType(typeof(SnapshotMessage), nameof(SnapshotMessage))]
public abstract record ServerMessage;

/// <summary>Sent once on connect: tells the client which player id it controls.</summary>
public sealed record WelcomeMessage(int PlayerId) : ServerMessage;

public sealed record SnapshotMessage(WorldSnapshot Snapshot) : ServerMessage;

/// <summary>Turns protocol messages into bytes and back. JSON for now; swap for a binary format without touching callers.</summary>
public static class Wire
{
    private static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static byte[] Encode(ClientMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

    public static byte[] Encode(ServerMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

    public static ClientMessage DecodeClient(ReadOnlySpan<byte> data) =>
        JsonSerializer.Deserialize<ClientMessage>(data, Options) ?? throw new InvalidDataException("Empty client message");

    public static ServerMessage DecodeServer(ReadOnlySpan<byte> data) =>
        JsonSerializer.Deserialize<ServerMessage>(data, Options) ?? throw new InvalidDataException("Empty server message");
}
