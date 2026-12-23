using System.Globalization;

namespace HrtGame.Sim;

/// <summary>Appends gameplay events (captures, deaths) with wall-clock time, game time and tile position to a text file.</summary>
public static class EventLog
{
    public static string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "hrt-events.log");

    public static void Write(float gameClock, string message, float x, float y)
    {
        var line = string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss.fff} t={1:F2}s {2} at ({3:F1}, {4:F1})",
            DateTime.Now, gameClock, message, x, y);
        try
        {
            File.AppendAllText(Path, line + Environment.NewLine);
        }
        catch (IOException)
        {
            // Logging must never interrupt play.
        }
    }
}
