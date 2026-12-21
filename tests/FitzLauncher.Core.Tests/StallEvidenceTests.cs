using FitzLauncher.Core.Diagnostics;
using FitzLauncher.Core.Optimization;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class StallEvidenceTests
{
    [Theory]
    [InlineData(1.2, false)]
    [InlineData(7.9, false)]
    [InlineData(8, true)]
    [InlineData(73.1, true)]
    public void A_long_gap_between_checks_is_a_stall(double seconds, bool expected) => Assert.Equal(expected, StallEvidence.IsStall(seconds));

    [Fact]
    public void Gap_note_says_whether_windows_reported_sleep()
    {
        Assert.Contains("sleep or resume", StallEvidence.GapNote(73, true));
        Assert.Contains("froze", StallEvidence.GapNote(73, false));
    }

    [Fact]
    public void Event_query_names_the_driver_reset_hardware_error_and_sleep_events_and_clamps_the_window()
    {
        var q = StallEvidence.EventQuery(72);
        Assert.Contains("EventID=4101", q);
        Assert.Contains("WHEA-Logger", q);
        Assert.Contains("EventID=41 ", q + " ");
        Assert.Contains("<= 259200000", q);
        Assert.Contains("<= 3600000", StallEvidence.EventQuery(0));
    }

    [Fact]
    public void Event_line_keeps_only_the_first_line_of_the_message()
    {
        var line = StallEvidence.Describe(new DateTimeOffset(2026, 12, 21, 13, 39, 0, TimeSpan.Zero), "Display", 4101, "Display driver amdkmdag stopped responding\nand has successfully recovered.");
        Assert.Equal("2026-12-21 13:39:00 Display 4101: Display driver amdkmdag stopped responding", line);
    }

    [Fact]
    public void Stuck_sensors_are_spotted_even_while_cpu_load_keeps_changing()
    {
        // 21 Dec log: temperature, package power, GPU load identical for an hour while the CPU load (Windows' own counter) moved.
        var d = new FrozenReadingDetector();
        var frozen = false;
        foreach (var load in new[] { 29, 34, 28, 31, 33, 29, 35, 30, 27 }) frozen = d.Update(93.4, 50.6, 73.0, 12.0);
        Assert.True(frozen);
    }
}
