using System.ComponentModel;
using System.Diagnostics;
using FitzLauncher.Core.Fps;

namespace FitzLauncher.Windows;

/// <summary>CPU time used by every readable process, services included.</summary>
public sealed class CpuTimeReader
{
    private readonly HashSet<int> _denied = []; // asking again would only throw again

    public List<CpuTime> Read()
    {
        var list = new List<CpuTime>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id <= 4 || _denied.Contains(p.Id)) continue;
                try { list.Add(new CpuTime(p.Id, p.ProcessName, p.TotalProcessorTime.TotalMilliseconds)); }
                catch (Win32Exception) { _denied.Add(p.Id); }
                catch (Exception e) when (e is InvalidOperationException or NotSupportedException) { }
            }
        }
        return list;
    }
}
