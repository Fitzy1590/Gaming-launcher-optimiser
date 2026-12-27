using System.Runtime.InteropServices;
using FitzLauncher.Core.Diagnostics;
using FitzLauncher.Core.Storage;

namespace FitzLauncher.Windows.Diagnostics;

/// <summary>Gathers the facts for the "Export diagnostic package" button (SPEC §17). Reads only; nothing is changed.</summary>
public static partial class DiagnosticSnapshot
{
    // NtQueryTimerResolution (ntdll, undocumented in MS Learn; values in 100 ns units). VERIFY on device.
    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryTimerResolution(out uint minimum, out uint maximum, out uint current);

    public static string Export(AppPaths paths, string version)
    {
        var sections = new List<(string, IEnumerable<string>)>
        {
            ("system", new[]
            {
                $"Fitz Launcher {version}",
                $"OS: {RuntimeInformation.OSDescription}",
                $"Runtime: {RuntimeInformation.FrameworkDescription}",
                $"Logical CPUs: {Environment.ProcessorCount}",
                RamLine(),
                $"Power plan: {PowerPlans.GetActive().name}",
                TimerLine(),
                $"Fitz process affinity mask: 0x{(long)System.Diagnostics.Process.GetCurrentProcess().ProcessorAffinity:X}",
            }),
            ("restore", RestoreRecords(paths.Root)),
            ("events", RecentStallEvents(72)),
            ("sessions", Tail(paths.Sessions, 5)),
            ("stutters", Newest(paths.Root, "stutters", "*.json")),
            ("analysis", Newest(paths.Root, "analysis", "*.json")),
            ("dips", Newest(paths.Root, "dips", "*.json")),
            ("auto-tdp", Newest(paths.Root, "auto-tdp", "*.csv")),
            ("log", LogExtract.LastSession([.. Tail(paths.LogFile + ".old", int.MaxValue), .. Tail(paths.LogFile, int.MaxValue)])),
        };
        var text = DiagnosticPackage.Build(DateTimeOffset.Now, sections);
        var dir = Path.Combine(paths.Root, "diagnostics");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"fitz-diagnostic-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        File.WriteAllText(file, text);
        return file;
    }

    /// <summary>Driver resets, hardware errors, sleep and unclean restarts from the Windows System log: the proof for freezes and glitches that the launcher's own numbers can't give.</summary>
    private static IEnumerable<string> RecentStallEvents(int hours)
    {
        var lines = new List<string>();
        try
        {
            var query = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, StallEvidence.EventQuery(hours)) { ReverseDirection = true };
            using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(query);
            for (var e = reader.ReadEvent(); e is not null && lines.Count < 60; e = reader.ReadEvent())
                using (e)
                    lines.Add(StallEvidence.Describe(e.TimeCreated ?? DateTime.MinValue, e.ProviderName ?? "?", e.Id, SafeMessage(e)));
        }
        catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ["(Windows event log unreadable: " + e.Message + ")"];
        }
        return lines.Count > 0 ? lines : [$"(none of the watched events in the last {hours} h)"];
    }

    private static string SafeMessage(System.Diagnostics.Eventing.Reader.EventRecord e)
    {
        try { return e.FormatDescription() ?? ""; }
        catch (System.Diagnostics.Eventing.Reader.EventLogException) { return ""; }
    }

    private static string RamLine()
    {
        var m = MemoryCleaner.Snapshot();
        return $"RAM: {m.TotalMb / 1024.0:0.0} GB total, {m.AvailableMb / 1024.0:0.0} GB available";
    }

    private static string TimerLine() =>
        NtQueryTimerResolution(out var min, out var max, out var cur) == 0
            ? $"Timer resolution now: {cur / 10000.0:0.000} ms (finest allowed {max / 10000.0:0.000} ms, coarsest {min / 10000.0:0.000} ms)"
            : "Timer resolution: unavailable";

    private const int MaxFileLines = 6000; // an Auto TDP file has a row every second or two

    /// <summary>Anything a session changed and has not put back yet, by the record it left.</summary>
    private static IEnumerable<string> RestoreRecords(string root)
    {
        try
        {
            var names = Directory.EnumerateFiles(root, "*-restore.json").Concat(Directory.EnumerateFiles(root, "*-active"))
                .Concat(Directory.EnumerateFiles(root, "*-unsupported")).Select(f => Path.GetFileName(f)!).Order().ToList();
            return names.Count > 0 ? names.Select(n => n + " present") : ["(none: nothing is waiting to be put back)"];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ["(unreadable: " + e.Message + ")"]; }
    }

    private static IEnumerable<string> Newest(string root, string folder, string pattern)
    {
        try
        {
            var dir = new DirectoryInfo(Path.Combine(root, folder));
            if (!dir.Exists || dir.EnumerateFiles(pattern).MaxBy(f => f.LastWriteTimeUtc) is not { } file) return ["(none yet)"];
            return [$"{file.Name}, written {file.LastWriteTime:yyyy-MM-dd HH:mm:ss}", .. Tail(file.FullName, MaxFileLines)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ["(unreadable: " + e.Message + ")"]; }
    }

    private static List<string> Tail(string path, int lines)
    {
        try { return File.Exists(path) ? File.ReadLines(path).TakeLast(lines).ToList() : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return [$"({Path.GetFileName(path)} unreadable: {e.Message})"]; }
    }
}
