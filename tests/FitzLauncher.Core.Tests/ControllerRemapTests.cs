using FitzLauncher.Core.Input;
using FitzLauncher.Core.Models;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class ControllerRemapTests
{
    private static ButtonRemap R(ushort from, ushort to) => new() { From = from, To = to };

    [Fact] public void EmptyMapPassesThrough() => Assert.Equal(0x1100, ControllerMath.Remap(0x1100, []));

    [Fact]
    public void MovesAPress()
    {
        var m = new[] { R(ControllerMath.A, 0x0100) };
        Assert.Equal((ushort)0x0100, ControllerMath.Remap(ControllerMath.A, m));
    }

    [Fact]
    public void DisablesAButton()
    {
        var m = new[] { R(ControllerMath.B, 0) };
        Assert.Equal(ControllerMath.A, ControllerMath.Remap((ushort)(ControllerMath.A | ControllerMath.B), m));
    }

    [Fact]
    public void SwapDoesNotChainOrDrop()
    {
        var m = new[] { R(ControllerMath.A, ControllerMath.B), R(ControllerMath.B, ControllerMath.A) };
        Assert.Equal(ControllerMath.B, ControllerMath.Remap(ControllerMath.A, m));
        Assert.Equal(ControllerMath.A, ControllerMath.Remap(ControllerMath.B, m));
        Assert.Equal((ushort)(ControllerMath.A | ControllerMath.B), ControllerMath.Remap((ushort)(ControllerMath.A | ControllerMath.B), m));
    }

    [Fact]
    public void UnlistedButtonsUntouched()
    {
        var m = new[] { R(ControllerMath.A, ControllerMath.X) };
        Assert.Equal((ushort)(ControllerMath.X | 0x0100), ControllerMath.Remap((ushort)(ControllerMath.A | 0x0100), m));
    }

    [Fact]
    public void CloneCopiesRemap()
    {
        var p = new ControllerProfile { Remap = [R(1, 2)] };
        var c = p.Clone();
        c.Remap[0].To = 4;
        Assert.Equal(2, p.Remap[0].To);
    }

    [Fact]
    public void AdvisorOnlyAdvisesBluetooth()
    {
        Assert.Empty(BluetoothAdvisor.Tips("DualShock 4 (USB)", false, 250));
        Assert.Contains(BluetoothAdvisor.Tips("DualShock 4 (Bluetooth)", true, 40), t => t.Contains("40 updates"));
        Assert.DoesNotContain(BluetoothAdvisor.Tips("DualShock 4 (Bluetooth)", true, 250), t => t.Contains("updates a second"));
    }
}
