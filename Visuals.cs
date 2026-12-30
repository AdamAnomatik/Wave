using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Wave;

public class Mark : FrameworkElement
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(
        nameof(Symbol), typeof(string), typeof(Mark),
        new FrameworkPropertyMetadata("wave", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        nameof(Ink), typeof(Brush), typeof(Mark),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Symbol { get => (string)GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }
    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    private static readonly Dictionary<string, Geometry> Cache = BuildCache();

    private static Dictionary<string, Geometry> BuildCache()
    {
        var raw = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["wave"] = "M2,10.5 V13.5 M7,6 V18 M12,2.5 V21.5 M17,7 V17 M22,10 V14",
            ["headphones"] = "M4,14 V11 A8,8 0 0 1 20,11 V14 M6,12 H7 Q8,12 8,14 V18 Q8,20 6,20 Q3,20 3,17 V15 Q3,12 6,12 M18,12 H17 Q16,12 16,14 V18 Q16,20 18,20 Q21,20 21,17 V15 Q21,12 18,12",
            ["speaker"] = "M7,3 H17 Q19,3 19,5 V19 Q19,21 17,21 H7 Q5,21 5,19 V5 Q5,3 7,3 Z M12,6.3 A1,1 0 1 0 12.01,6.3 M12,11 A3.4,3.4 0 1 0 12.01,11",
            ["volume"] = "M3,9 H7 L12,5 V19 L7,15 H3 Z M15.5,8.5 Q19,12 15.5,15.5 M18.5,5.5 Q25,12 18.5,18.5",
            ["mute"] = "M3,9 H7 L12,5 V19 L7,15 H3 Z M16,9 L22,15 M22,9 L16,15",
            ["monitor"] = "M3,4 H21 V16 H3 Z M12,16 V20 M7.5,20 H16.5",
            ["bluetooth"] = "M6,6 L18,17 L12,22 V2 L18,7 L6,18",
            ["mouse"] = "M12,2 C7,2 5,5 5,10 V14 C5,19 7,22 12,22 C17,22 19,19 19,14 V10 C19,5 17,2 12,2 Z M12,5 V9",
            ["keyboard"] = "M2,6 H22 V18 H2 Z M5,10 H6 M9,10 H10 M13,10 H14 M17,10 H18 M8,14 H16",
            ["phone"] = "M8,2 H16 Q18,2 18,4 V20 Q18,22 16,22 H8 Q6,22 6,20 V4 Q6,2 8,2 Z M10.5,18.5 H13.5",
            ["down"] = "M6,9 L12,15 L18,9",
            ["up"] = "M6,15 L12,9 L18,15",
            ["right"] = "M9,6 L15,12 L9,18",
            ["minus"] = "M5,12 H19",
            ["plus"] = "M4,12 H20 M12,4 V20",
            ["check"] = "M4.5,12 L9.5,17 L19.5,6.5",
            ["refresh"] = "M19.5,8.5 A8,8 0 1 0 19,17 M20,3.5 V9 H14.5",
            ["search"] = "M10,3 A7,7 0 1 0 10.01,3 M15.5,15.5 L21,21",
            ["sun"] = "M12,8 A4,4 0 1 0 12.01,8 M12,2 V4 M12,20 V22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M2,12 H4 M20,12 H22 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9",
            ["moon"] = "M20,14.5 A8.2,8.2 0 1 1 9.5,4 A6.5,6.5 0 0 0 20,14.5 Z",
            ["close"] = "M6,6 L18,18 M18,6 L6,18",
            ["other"] = "M5,6 H19 Q21,6 21,8 V16 Q21,18 19,18 H5 Q3,18 3,16 V8 Q3,6 5,6 Z M8,14 H11"
        };

        var result = new Dictionary<string, Geometry>(raw.Count, StringComparer.Ordinal);
        foreach (var (key, path) in raw)
        {
            var g = Geometry.Parse(path);
            g.Freeze();
            result[key] = g;
        }
        return result;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1) return;
        double scale = Math.Min(w, h) / 24.0;
        var brush = Ink ?? Brushes.White;

        var group = new TransformGroup();
        group.Children.Add(new ScaleTransform(scale, scale));
        group.Children.Add(new TranslateTransform((w - 24 * scale) / 2, (h - 24 * scale) / 2));
        group.Freeze();
        dc.PushTransform(group);

        if (Symbol == "more")
        {
            for (int i = 0; i < 3; i++)
                dc.DrawEllipse(brush, null, new Point(5 + i * 7, 12), 1.65, 1.65);
        }
        else
        {
            var pen = new Pen(brush, Symbol == "wave" ? 2.6 : 1.85)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            if (brush.IsFrozen) pen.Freeze();
            var geo = Cache.TryGetValue(Symbol ?? "", out var found) ? found : Cache["other"];
            dc.DrawGeometry(null, pen, geo);
        }
        dc.Pop();
    }
}

/// <summary>
/// Precision Hi-Fi rotary encoder control for volume adjustment with calibrated ticks,
/// glowing progress arc, circular pointer drag, and mouse-wheel control.
/// </summary>
public sealed class RotaryDial : FrameworkElement
{
    public const double StartAngleDeg = 135.0;
    public const double SweepAngleDeg = 270.0;
    private const int TickCount = 20;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(int), typeof(RotaryDial),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMutedProperty = DependencyProperty.Register(
        nameof(IsMuted), typeof(bool), typeof(RotaryDial),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(RotaryDial),
        new FrameworkPropertyMetadata(Brushes.Coral, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(RotaryDial),
        new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DialInnerBrushProperty = DependencyProperty.Register(
        nameof(DialInnerBrush), typeof(Brush), typeof(RotaryDial),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingBorderBrushProperty = DependencyProperty.Register(
        nameof(RingBorderBrush), typeof(Brush), typeof(RotaryDial),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MutedTickBrushProperty = DependencyProperty.Register(
        nameof(MutedTickBrush), typeof(Brush), typeof(RotaryDial),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, Math.Clamp(value, 0, 100)); }
    public bool IsMuted { get => (bool)GetValue(IsMutedProperty); set => SetValue(IsMutedProperty, value); }
    public Brush AccentBrush { get => (Brush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public Brush TrackBrush { get => (Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush DialInnerBrush { get => (Brush)GetValue(DialInnerBrushProperty); set => SetValue(DialInnerBrushProperty, value); }
    public Brush RingBorderBrush { get => (Brush)GetValue(RingBorderBrushProperty); set => SetValue(RingBorderBrushProperty, value); }
    public Brush MutedTickBrush { get => (Brush)GetValue(MutedTickBrushProperty); set => SetValue(MutedTickBrushProperty, value); }

    public event Action<int>? ValueChangedByUser;

    private bool _dragging;

    public RotaryDial()
    {
        Cursor = Cursors.Hand;
        Focusable = false;
    }

    internal static double ValueToAngle(int value)
    {
        int clamped = Math.Clamp(value, 0, 100);
        return StartAngleDeg + SweepAngleDeg * (clamped / 100.0);
    }

    internal static int PointToValue(Point point, Point center)
    {
        double dx = point.X - center.X;
        double dy = point.Y - center.Y;
        double angle = Math.Atan2(dy, dx) * (180.0 / Math.PI);
        if (angle < 0) angle += 360.0;

        // Offset relative to StartAngleDeg (135°). Sweep goes clockwise through 180°, 270°, 0° to 45°.
        double rel = (angle - StartAngleDeg + 360.0) % 360.0;
        if (rel > SweepAngleDeg)
        {
            // Dead zone at the bottom (between 45° and 135°): snap to nearest endpoint (0 or 100).
            double midDeadZone = SweepAngleDeg + (360.0 - SweepAngleDeg) / 2.0; // 315°
            return rel < midDeadZone ? 100 : 0;
        }
        return Math.Clamp((int)Math.Round(rel / SweepAngleDeg * 100.0), 0, 100);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEnabled) return;
        _dragging = true;
        CaptureMouse();
        ApplyPointer(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || !IsEnabled) return;
        ApplyPointer(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragging = false;
    }

    private void ApplyPointer(Point pos)
    {
        var center = new Point(ActualWidth / 2.0, ActualHeight / 2.0);
        int next = PointToValue(pos, center);
        if (next != Value || IsMuted)
            ValueChangedByUser?.Invoke(next);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size < 20) return;

        double cx = ActualWidth / 2.0;
        double cy = ActualHeight / 2.0;
        double scale = size / 148.0;

        double rTickIn = 64.5 * scale;
        double rTickOut = 69.5 * scale;
        double rArc = 54.0 * scale;
        double rInner = 42.5 * scale;
        double arcThickness = 6.8 * scale;

        int effValue = IsMuted ? 0 : Math.Clamp(Value, 0, 100);
        var accent = AccentBrush ?? Brushes.Coral;
        var track = TrackBrush ?? Brushes.DimGray;
        var mutedTick = MutedTickBrush ?? Brushes.Gray;

        // Transparent hit-test surface so clicks anywhere on the ring register.
        dc.DrawEllipse(Brushes.Transparent, null, new Point(cx, cy), rTickOut + 2, rTickOut + 2);

        // 1. Calibrated radial ticks
        var litTickPen = new Pen(accent, 1.7 * scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (accent.IsFrozen) litTickPen.Freeze();

        Brush dimBrush = mutedTick;
        if (mutedTick is SolidColorBrush scb)
        {
            var c = scb.Color;
            var faded = new SolidColorBrush(Color.FromArgb(0x45, c.R, c.G, c.B));
            faded.Freeze();
            dimBrush = faded;
        }
        var dimTickPen = new Pen(dimBrush, 1.5 * scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (dimBrush.IsFrozen) dimTickPen.Freeze();

        for (int i = 0; i <= TickCount; i++)
        {
            double deg = StartAngleDeg + SweepAngleDeg * i / TickCount;
            double rad = deg * Math.PI / 180.0;
            bool lit = !IsMuted && effValue > 0 && (i * 100.0 / TickCount) <= effValue + 0.5;
            var p1 = new Point(cx + rTickIn * Math.Cos(rad), cy + rTickIn * Math.Sin(rad));
            var p2 = new Point(cx + rTickOut * Math.Cos(rad), cy + rTickOut * Math.Sin(rad));
            dc.DrawLine(lit ? litTickPen : dimTickPen, p1, p2);
        }

        // 2. Background track arc
        var trackPen = new Pen(track, arcThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (track.IsFrozen) trackPen.Freeze();
        dc.DrawGeometry(null, trackPen, BuildArc(cx, cy, rArc, StartAngleDeg, StartAngleDeg + SweepAngleDeg));

        // 3. Active glowing arc + soft outer aura
        if (effValue > 0)
        {
            double endDeg = ValueToAngle(effValue);
            var activeGeo = BuildArc(cx, cy, rArc, StartAngleDeg, endDeg);

            if (accent is SolidColorBrush asc)
            {
                var glowBrush = new SolidColorBrush(Color.FromArgb(0x30, asc.Color.R, asc.Color.G, asc.Color.B));
                glowBrush.Freeze();
                var glowPen = new Pen(glowBrush, arcThickness * 1.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                glowPen.Freeze();
                dc.DrawGeometry(null, glowPen, activeGeo);
            }

            var activePen = new Pen(accent, arcThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (accent.IsFrozen) activePen.Freeze();
            dc.DrawGeometry(null, activePen, activeGeo);
        }

        // 4. Inner machined encoder cap
        var borderPen = new Pen(RingBorderBrush ?? Brushes.Gray, 1.25 * scale);
        if (RingBorderBrush is { IsFrozen: true }) borderPen.Freeze();
        dc.DrawEllipse(DialInnerBrush ?? Brushes.Black, borderPen, new Point(cx, cy), rInner, rInner);

        // 5. Precision arc thumb marker
        double knobDeg = ValueToAngle(effValue);
        double knobRad = knobDeg * Math.PI / 180.0;
        var knobPt = new Point(cx + rArc * Math.Cos(knobRad), cy + rArc * Math.Sin(knobRad));
        var knobRingPen = new Pen(IsMuted ? mutedTick : accent, 2.1 * scale);
        if ((IsMuted ? mutedTick : accent).IsFrozen) knobRingPen.Freeze();
        dc.DrawEllipse(Brushes.White, knobRingPen, knobPt, 4.4 * scale, 4.4 * scale);
    }

    private static StreamGeometry BuildArc(double cx, double cy, double radius, double startDeg, double endDeg)
    {
        var geo = new StreamGeometry();
        double delta = Math.Max(0.2, endDeg - startDeg);
        double startRad = startDeg * Math.PI / 180.0;
        double endRad = (startDeg + delta) * Math.PI / 180.0;
        var startPt = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
        var endPt = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(startPt, false, false);
            ctx.ArcTo(endPt, new Size(radius, radius), 0, delta > 180.0, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        return geo;
    }
}
