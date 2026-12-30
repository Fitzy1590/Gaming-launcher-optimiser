using System.Globalization;
using System.Text;
using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Stats;

/// <summary>Play history as a spreadsheet file.</summary>
public static class SessionCsv
{
    public static string Build(IEnumerable<SessionSummary> sessions)
    {
        var sb = new StringBuilder("Game,Started,Minutes,Average FPS,1% low FPS\r\n");
        foreach (var s in sessions)
            sb.Append(CultureInfo.InvariantCulture, $"{Text(s.GameName)},{s.Start:yyyy-MM-dd HH:mm},{s.Duration.TotalMinutes:0},")
              .Append(CultureInfo.InvariantCulture, $"{(s.HasFpsData ? s.AverageFps.ToString("0.#", CultureInfo.InvariantCulture) : "")},")
              .Append(CultureInfo.InvariantCulture, $"{(s.HasFpsData ? s.OnePercentLowFps.ToString("0.#", CultureInfo.InvariantCulture) : "")}\r\n");
        return sb.ToString();
    }

    private static string Text(string value)
    {
        // A leading =, +, - or @ would run as a formula when the file is opened in a spreadsheet.
        if (value.Length > 0 && "=+-@".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
