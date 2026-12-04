using System;
using System.Windows;
using System.Windows.Media;

namespace Wave;

public class Mark : FrameworkElement
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(string), typeof(Mark), new FrameworkPropertyMetadata("wave", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(Mark), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));
    public string Symbol { get => (string)GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }
    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth, ActualHeight) / 24;
        dc.PushTransform(new TranslateTransform((ActualWidth - 24 * scale) / 2, (ActualHeight - 24 * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        var pen = new Pen(Ink, Symbol == "wave" ? 2.8 : 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (Symbol == "more")
        {
            for (int i = 0; i < 3; i++) dc.DrawEllipse(Ink, null, new Point(5 + i * 7, 12), 1.6, 1.6);
        }
        else
        {
            string path = Symbol switch
            {
                "wave" => "M2,10.5 V13.5 M7,6 V18 M12,2.5 V21.5 M17,7 V17 M22,10 V14",
                "headphones" => "M4,14 V11 A8,8 0 0 1 20,11 V14 M6,12 H7 Q8,12 8,14 V18 Q8,20 6,20 Q3,20 3,17 V15 Q3,12 6,12 M18,12 H17 Q16,12 16,14 V18 Q16,20 18,20 Q21,20 21,17 V15 Q21,12 18,12",
                "speaker" => "M7,3 H17 Q19,3 19,5 V19 Q19,21 17,21 H7 Q5,21 5,19 V5 Q5,3 7,3 Z M12,6.3 A1,1 0 1 0 12.01,6.3 M12,11 A3.4,3.4 0 1 0 12.01,11",
                "volume" => "M3,9 H7 L12,5 V19 L7,15 H3 Z M15.5,8.5 Q19,12 15.5,15.5 M18.5,5.5 Q25,12 18.5,18.5",
                "mute" => "M3,9 H7 L12,5 V19 L7,15 H3 Z M16,9 L22,15 M22,9 L16,15",
                "monitor" => "M3,4 H21 V16 H3 Z M12,16 V20 M7.5,20 H16.5",
                "bluetooth" => "M6,6 L18,17 L12,22 V2 L18,7 L6,18",
                "mouse" => "M12,2 C7,2 5,5 5,10 V14 C5,19 7,22 12,22 C17,22 19,19 19,14 V10 C19,5 17,2 12,2 Z M12,5 V9",
                "keyboard" => "M2,6 H22 V18 H2 Z M5,10 H6 M9,10 H10 M13,10 H14 M17,10 H18 M8,14 H16",
                "phone" => "M8,2 H16 Q18,2 18,4 V20 Q18,22 16,22 H8 Q6,22 6,20 V4 Q6,2 8,2 Z M10.5,18.5 H13.5",
                "down" => "M6,9 L12,15 L18,9", "up" => "M6,15 L12,9 L18,15",
                "right" => "M9,6 L15,12 L9,18", "minus" => "M5,12 H19", "plus" => "M4,12 H20 M12,4 V20",
                "check" => "M4.5,12 L9.5,17 L19.5,6.5", "refresh" => "M19.5,8.5 A8,8 0 1 0 19,17 M20,3.5 V9 H14.5",
                "search" => "M10,3 A7,7 0 1 0 10.01,3 M15.5,15.5 L21,21",
                _ => "M5,6 H19 Q21,6 21,8 V16 Q21,18 19,18 H5 Q3,18 3,16 V8 Q3,6 5,6 Z M8,14 H11",
            };
            dc.DrawGeometry(null, pen, Geometry.Parse(path));
        }
        dc.Pop(); dc.Pop();
    }
}

// Two ribbon surfaces form the wave in the output tile. WPF draws them at the monitor's DPI.
public class WaveArt : FrameworkElement
{
    public static readonly DependencyProperty WaveColorProperty = DependencyProperty.Register(
        nameof(WaveColor), typeof(Color), typeof(WaveArt),
        new FrameworkPropertyMetadata(WidgetTheme.Default, FrameworkPropertyMetadataOptions.AffectsRender));
    public Color WaveColor { get => (Color)GetValue(WaveColorProperty); set => SetValue(WaveColorProperty, value); }
    public bool Cool { get; set; }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 14, 14));
        Color shade = Cool ? Color.FromRgb(22, 30, 50) : Color.FromRgb(32, 27, 40);
        Color tone = Cool ? WidgetTheme.Blend(WaveColor, Color.FromRgb(122, 150, 196), .16) : WaveColor;
        var bg = new LinearGradientBrush { StartPoint = new Point(0,.35), EndPoint = new Point(1,.75) };
        bg.GradientStops.Add(new GradientStop(WidgetTheme.Blend(shade, tone, .10), 0));
        bg.GradientStops.Add(new GradientStop(WidgetTheme.Blend(shade, tone, .34), .60));
        Color edge = WidgetTheme.Blend(shade, tone, .78);
        Color hint = WidgetTheme.Blend(Colors.White, WaveColor, .10);
        bg.GradientStops.Add(new GradientStop(WidgetTheme.ContrastingInk(edge, hint, 5), 1));
        dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
        int lift = 255 - Math.Max(tone.R, Math.Max(tone.G, tone.B));
        Color bright = Color.FromRgb((byte)(tone.R + lift), (byte)(tone.G + lift), (byte)(tone.B + lift));
        Color lineStart = WidgetTheme.Blend(bright, Colors.White, .08);
        Color lineEnd = WidgetTheme.Blend(bright, Colors.White, .60);
        for (int layer = 0; layer < 2; layer++)
        {
            int strands = layer == 0 ? 37 : 29;
            for (int i = 0; i < strands; i++)
            {
                double f = (double)i / (strands - 1);
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    for (int k = 0; k <= 110; k++)
                    {
                        double t = k / 110.0;
                        double x = w * (.32 + .75 * t);
                        double y = layer == 0
                            ? .84 - .89 * t + .30 * Math.Sin(t * 7.7 - .85 + f * 1.7) + .36 * f
                            : .95 - .46 * t + .29 * Math.Sin(t * 7.6 + 1.45 + f * 1.35) + .31 * f;
                        var p = new Point(x, h * y);
                        if (k == 0) ctx.BeginFigure(p, false, false); else ctx.LineTo(p, true, false);
                    }
                }
                geo.Freeze();
                var color = WidgetTheme.Blend(lineStart, lineEnd, f);
                var clear = Color.FromArgb(0, color.R, color.G, color.B);
                var stroke = new LinearGradientBrush(clear, color, 0) { Opacity = layer == 0 ? .85 : .49 };
                stroke.GradientStops.Add(new GradientStop(clear, .18));
                dc.DrawGeometry(null, new Pen(stroke, layer == 0 ? .85 : .72), geo);
            }
        }
        dc.Pop();
    }
}
