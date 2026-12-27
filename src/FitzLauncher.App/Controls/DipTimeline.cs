using System.Windows;
using System.Windows.Media;
using FitzLauncher.Core.Fps;

namespace FitzLauncher.App.Controls;

/// <summary>The last session's FPS as a line with each dip marked. Display only; the text under it says the same in words.</summary>
public sealed class DipTimeline : FrameworkElement
{
    public static readonly DependencyProperty SessionProperty = Register(nameof(Session), typeof(SessionDips));
    public static readonly DependencyProperty LineProperty = Register(nameof(Line), typeof(Brush));
    public static readonly DependencyProperty MarkProperty = Register(nameof(Mark), typeof(Brush));

    private static DependencyProperty Register(string name, Type type) => DependencyProperty.Register(name, type, typeof(DipTimeline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public SessionDips? Session { get => (SessionDips?)GetValue(SessionProperty); set => SetValue(SessionProperty, value); }
    public Brush? Line { get => (Brush?)GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        const double pad = 6; // room for the marks at the edges
        double w = ActualWidth - 2 * pad, h = ActualHeight - 2 * pad;
        if (Session is not { Fps.Count: > 1 } s || w <= 0 || h <= 0) return;
        var top = Math.Max(1, Math.Max(s.Fps.Max() ?? 0, s.Dips.Select(d => d.LowFps).DefaultIfEmpty().Max()));
        Point At(double share, double fps) => new(pad + share * w, pad + (1 - fps / top) * h);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var drawing = false;
            for (var i = 0; i < s.Fps.Count; i++)
            {
                if (s.Fps[i] is not { } fps) { drawing = false; continue; } // a gap: paused or asleep
                var p = At((i + 0.5) / s.Fps.Count, fps);
                if (drawing) ctx.LineTo(p, isStroked: true, isSmoothJoin: true);
                else ctx.BeginFigure(p, isFilled: false, isClosed: false);
                drawing = true;
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, new Pen(Line, 2), geometry);
        foreach (var d in s.Dips) dc.DrawEllipse(Mark, null, At(Math.Clamp(d.Minute / s.Minutes, 0, 1), d.LowFps), 4, 4);
    }
}
