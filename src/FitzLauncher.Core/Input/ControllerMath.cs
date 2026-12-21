using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Input;

/// <summary>
/// The transforms applied to a controller's state on its way to the game: radial stick deadzones (inner,
/// outer, anti-deadzone), response curves, sensitivity and inversion; trigger deadzone and hair trigger;
/// rumble scaling; optional A/B X/Y swap. XInput ranges: sticks -32768..32767, triggers 0..255, motors 0..65535.
/// </summary>
public static class ControllerMath
{
    public const ushort A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    public static (short x, short y) Stick(short rawX, short rawY, StickSettings s)
    {
        var x = rawX / 32767d;
        var y = rawY / 32767d;
        var mag = Math.Sqrt(x * x + y * y);
        if (mag < 1e-6) return (0, 0);

        var inner = Math.Clamp(s.InnerDeadzone, 0, 90) / 100d;
        var outer = 1 - Math.Clamp(s.OuterDeadzone, 0, 50) / 100d;
        if (mag <= inner) return (0, 0);

        // Rescale the live zone to 0..1, then curve, then lift by the anti-deadzone.
        var t = Math.Clamp((mag - inner) / Math.Max(outer - inner, 1e-3), 0, 1);
        t = s.Curve switch
        {
            StickCurve.Smooth => t * t * (3 - 2 * t),           // gentle near centre and edge
            StickCurve.Precise => t * t,                        // fine aiming near centre
            StickCurve.Aggressive => Math.Sqrt(t),              // fast response
            _ => t,
        };
        var anti = Math.Clamp(s.AntiDeadzone, 0, 50) / 100d;
        var outMag = Math.Clamp((anti + (1 - anti) * t) * Math.Clamp(s.Sensitivity, 50, 150) / 100d, 0, 1);

        var nx = x / mag * outMag;
        var ny = y / mag * outMag * (s.InvertY ? -1 : 1);
        return (ToShort(nx), ToShort(ny));
    }

    public static byte Trigger(byte raw, int deadzonePercent, int maxPercent)
    {
        var lo = Math.Clamp(deadzonePercent, 0, 90) / 100d * 255;
        var hi = Math.Clamp(maxPercent, Math.Clamp(deadzonePercent, 0, 90) + 5, 100) / 100d * 255;
        if (raw <= lo) return 0;
        return (byte)Math.Round(Math.Clamp((raw - lo) / (hi - lo), 0, 1) * 255);
    }

    /// <summary>Rumble from the game (0..255 per motor) scaled to the physical motor (0..65535).</summary>
    public static ushort Rumble(byte fromGame, int strengthPercent) =>
        (ushort)Math.Clamp(Math.Round(fromGame * 257d * Math.Clamp(strengthPercent, 0, 200) / 100d), 0, 65535);

    public static ushort Buttons(ushort raw, bool swapFace)
    {
        if (!swapFace) return raw;
        var b = (ushort)(raw & ~(A | B | X | Y));
        if ((raw & A) != 0) b |= B;
        if ((raw & B) != 0) b |= A;
        if ((raw & X) != 0) b |= Y;
        if ((raw & Y) != 0) b |= X;
        return b;
    }

    /// <summary>Remap ids for the analog triggers (above the 16 XInput button bits).</summary>
    public const int LT = 0x10000, RT = 0x20000;
    /// <summary>A trigger counts as pressed from this value (of 255) when it feeds a button.</summary>
    public const byte TriggerPressed = 60;

    /// <summary>The buttons and triggers a profile can change, in XInput bits, with plain names (PlayStation name first).</summary>
    public static readonly (int Mask, string Name)[] RemapButtons =
    [
        (0x1000, "Cross (A)"), (0x2000, "Circle (B)"), (0x4000, "Square (X)"), (0x8000, "Triangle (Y)"),
        (0x0100, "L1"), (0x0200, "R1"), (LT, "L2 (left trigger)"), (RT, "R2 (right trigger)"),
        (0x0040, "L3 (left stick click)"), (0x0080, "R3 (right stick click)"),
        (0x0001, "D-pad up"), (0x0002, "D-pad down"), (0x0004, "D-pad left"), (0x0008, "D-pad right"),
        (0x0010, "Options (Start)"), (0x0020, "Share / Create (Back)"),
    ];

    /// <summary>
    /// Applies per-button changes. A changed button or trigger stops sending its own input; several may feed one target.
    /// A trigger sent to a button counts as pressed past <see cref="TriggerPressed"/>; a button sent to a trigger gives a full press;
    /// a trigger sent to a trigger keeps its analog value.
    /// </summary>
    public static (ushort buttons, byte lt, byte rt) Remap(ushort buttons, byte lt, byte rt, IReadOnlyList<ButtonRemap>? map)
    {
        if (map is not { Count: > 0 }) return (buttons, lt, rt);
        ushort b = buttons;
        byte outLt = lt, outRt = rt;
        foreach (var m in map)
        {
            if (m.From == LT) outLt = 0; else if (m.From == RT) outRt = 0; else if (m.From != 0) b = (ushort)(b & ~m.From);
        }
        foreach (var m in map)
        {
            byte value = m.From switch { LT => lt, RT => rt, _ => (byte)((buttons & m.From) != 0 ? 255 : 0) };
            if (value == 0 || (m.From is LT or RT && value < TriggerPressed && m.To is not (LT or RT))) continue;
            if (m.To == LT) outLt = Math.Max(outLt, value);
            else if (m.To == RT) outRt = Math.Max(outRt, value);
            else b |= (ushort)m.To;
        }
        return (b, outLt, outRt);
    }

    /// <summary>L1↔L2 and R1↔R2.</summary>
    public static (ushort buttons, byte lt, byte rt) SwapBumpersAndTriggers(ushort buttons, byte lt, byte rt)
    {
        const ushort lb = 0x0100, rb = 0x0200;
        var b = (ushort)(buttons & ~(lb | rb));
        if (lt >= TriggerPressed) b |= lb;
        if (rt >= TriggerPressed) b |= rb;
        return (b, (byte)((buttons & lb) != 0 ? 255 : 0), (byte)((buttons & rb) != 0 ? 255 : 0));
    }

    private static short ToShort(double v) => (short)Math.Clamp(Math.Round(v * 32767), -32768, 32767);
}
