using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using WinTweaker.Services;

namespace WinTweaker.Components;

/// <summary>A lightweight view over the same timed samples used by the dashboard and overlay.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.CornflowerBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public MetricKind Metric { get; set; }
    public bool Compact { get; set; }

    private readonly StreamGeometry _line = new(), _area = new();
    private Pen? _pen;

    public Sparkline()
    {
        Loaded += (_, _) => LiveMetrics.Subscribe(Refresh);
        Unloaded += (_, _) => LiveMetrics.Unsubscribe(Refresh);
    }

    private void Refresh(Metrics _) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        var w = RenderSize.Width - 6;
        var h = RenderSize.Height - 6;
        if (w <= 0 || h <= 0 || Stroke == null) return;
        if (_pen?.Brush != Stroke)
            _pen = new Pen(Stroke, Compact ? 1.4 : 1.9) { LineJoin = PenLineJoin.Round };

        if (!Compact)
        {
            dc.PushOpacity(.11);
            for (int i = 0; i < 4; i++)
            {
                double y = 3 + h * i / 3;
                dc.DrawRectangle(Stroke, null, new Rect(3, y, w, 1));
            }
            dc.Pop();
        }

        if (LiveMetrics.Latest is not { } latest) return;
        double scale = Metric is MetricKind.Cpu or MetricKind.Gpu or MetricKind.Ram ? 100 :
            Math.Max(1, LiveMetrics.History.Max(x => x[Metric] ?? 0) * 1.08);
        Point? end = null;
        long previous = 0;
        using (var path = _line.Open())
        using (var fill = _area.Open())
        {
            void Finish()
            {
                if (end is Point last) fill.LineTo(new Point(last.X, 3 + h), false, false);
                end = null;
            }
            foreach (var sample in LiveMetrics.History)
            {
                if (sample[Metric] is not double n) { Finish(); continue; }
                if (end != null && Stopwatch.GetElapsedTime(previous, sample.At).TotalSeconds > 3) Finish();
                previous = sample.At;
                var p = new Point(3 + w * (1 - Stopwatch.GetElapsedTime(sample.At, latest.At).TotalSeconds / 60),
                                  3 + h * (1 - Math.Clamp(n / scale, 0, 1)));
                if (end == null)
                {
                    path.BeginFigure(p, false, false);
                    fill.BeginFigure(new Point(p.X, 3 + h), true, true);
                }
                else path.LineTo(p, true, true);
                fill.LineTo(p, false, false);
                end = p;
            }
            var marker = end;
            Finish();
            end = marker;
        }
        dc.PushOpacity(.105);
        dc.DrawGeometry(Stroke, null, _area);
        dc.Pop();
        dc.DrawGeometry(null, _pen, _line);
        if (end is Point pEnd) dc.DrawEllipse(Stroke, null, pEnd, 2.5, 2.5);
    }
}
