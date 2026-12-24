using HrtGame.Net;
using HrtGame.Sim;

namespace HrtGame.Server;

public sealed class ServerOptions
{
    public const string Section = "Server";

    public int Port { get; set; } = NetProtocol.DefaultPort;
    public GameMode Mode { get; set; } = GameMode.Csar;
    public double StatusEverySeconds { get; set; } = 10;
    public double SlowFrameSeconds { get; set; } = 0.1;
}
