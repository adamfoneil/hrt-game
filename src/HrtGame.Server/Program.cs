using HrtGame.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Usage: HrtGame.Server [--port 9050] [--mode csar|firefight|range] [--cells-x 20] [--cells-y 14]
// Any setting can also come from appsettings.json or env vars (Server__Port=9050).
// Logs go to the console (journald under systemd): `journalctl -u hrt-server -f`.
var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddCommandLine(args, new Dictionary<string, string>
{
    ["--port"] = $"{ServerOptions.Section}:Port",
    ["--mode"] = $"{ServerOptions.Section}:Mode",
    ["--cells-x"] = $"{ServerOptions.Section}:CellsX",
    ["--cells-y"] = $"{ServerOptions.Section}:CellsY"
});
builder.Services.Configure<ServerOptions>(builder.Configuration.GetSection(ServerOptions.Section));
builder.Services.AddSystemd();
builder.Services.AddHostedService<GameServerService>();

await builder.Build().RunAsync();
