using FitzLauncher.Core.Input;
using FitzLauncher.Core.Models;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class ControllerRemapTests
{
    private static ButtonRemap R(int from, int to) => new() { From = from, To = to };

    private static ushort Old(ushort raw, IReadOnlyList<ButtonRemap> m) => ControllerMath.Remap(raw, 0, 0, m).buttons;

    [Fact]
    public void TriggerToButton()
    {
        var (b, lt, rt) = ControllerMath.Remap(0, 200, 0, [R(ControllerMath.LT, ControllerMath.A)]);
        Assert.Equal(ControllerMath.A, b); Assert.Equal(0, lt); Assert.Equal(0, rt);
        Assert.Equal(0, ControllerMath.Remap(0, 20, 0, [R(ControllerMath.LT, ControllerMath.A)]).buttons);
    }

    [Fact]
    public void ButtonToTrigger()
    {
        var (b, _, rt) = ControllerMath.Remap(0x0200, 0, 0, [R(0x0200, ControllerMath.RT)]);
        Assert.Equal(0, b); Assert.Equal(255, rt);
    }

    [Fact]
    public void TriggerToTriggerKeepsAnalog()
    {
        var (_, lt, rt) = ControllerMath.Remap(0, 120, 0, [R(ControllerMath.LT, ControllerMath.RT)]);
        Assert.Equal(0, lt); Assert.Equal(120, rt);
    }

    [Fact]
    public void SwapBumpersTriggers()
    {
        Assert.Equal(((ushort)0x0100, (byte)0, (byte)0), ControllerMath.SwapBumpersAndTriggers(0, 255, 0));
        Assert.Equal(((ushort)0, (byte)255, (byte)0), ControllerMath.SwapBumpersAndTriggers(0x0100, 0, 0));
        Assert.Equal(((ushort)0x1000, (byte)0, (byte)255), ControllerMath.SwapBumpersAndTriggers(0x1200, 0, 0));
    }

    [Fact] public void EmptyMapPassesThrough() => Assert.Equal(0x1100, Old(0x1100, []));

    [Fact]
    public void MovesAPress()
    {
        var m = new[] { R(ControllerMath.A, 0x0100) };
        Assert.Equal((ushort)0x0100, Old(ControllerMath.A, m));
    }

    [Fact]
    public void DisablesAButton()
    {
        var m = new[] { R(ControllerMath.B, 0) };
        Assert.Equal(ControllerMath.A, Old((ushort)(ControllerMath.A | ControllerMath.B), m));
    }

    [Fact]
    public void SwapDoesNotChainOrDrop()
    {
        var m = new[] { R(ControllerMath.A, ControllerMath.B), R(ControllerMath.B, ControllerMath.A) };
        Assert.Equal(ControllerMath.B, Old(ControllerMath.A, m));
        Assert.Equal(ControllerMath.A, Old(ControllerMath.B, m));
        Assert.Equal((ushort)(ControllerMath.A | ControllerMath.B), Old((ushort)(ControllerMath.A | ControllerMath.B), m));
    }

    [Fact]
    public void UnlistedButtonsUntouched()
    {
        var m = new[] { R(ControllerMath.A, ControllerMath.X) };
        Assert.Equal((ushort)(ControllerMath.X | 0x0100), Old((ushort)(ControllerMath.A | 0x0100), m));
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
