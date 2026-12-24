using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PQueirozOptimizer.Controls;

/// <summary>
/// Régua de traços: a assinatura visual do app. O valor acende traços verticais de 2 px, como o mostrador de um
/// instrumento de bancada. É a peça das barras de progresso (Themes/Controls.xaml) e pode ser usada direto nas páginas.
/// Parada, não anima nada; no modo indeterminado um grupo de traços percorre a régua só enquanto ela está visível.
/// </summary>
public sealed class TickBar : FrameworkElement
{
    private const double Tick = 2, Step = 4;

    private static DependencyProperty Register<T>(string name, T initial, PropertyChangedCallback? changed = null) => DependencyProperty.Register(name, typeof(T), typeof(TickBar),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 100.0);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty TrackProperty = Register<Brush?>(nameof(Track), null);
    public static readonly DependencyProperty IsIndeterminateProperty = Register(nameof(IsIndeterminate), false, (d, _) => ((TickBar)d).UpdateSweep());
    private static readonly DependencyProperty PhaseProperty = Register("Phase", 0.0);

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public bool IsIndeterminate { get => (bool)GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }

    public TickBar()
    {
        SnapsToDevicePixels = true;
        IsVisibleChanged += (_, _) => UpdateSweep();
        Loaded += (_, _) => UpdateSweep();
        Unloaded += (_, _) => BeginAnimation(PhaseProperty, null);
    }

    private void UpdateSweep()
    {
        if (IsIndeterminate && IsVisible && Services.AppearanceService.AnimationsEnabled)
        {
            var sweep = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1400)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(sweep, 30);
            BeginAnimation(PhaseProperty, sweep);
        }
        else BeginAnimation(PhaseProperty, null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < Tick || h <= 0) return;
        var fill = Fill ?? TryFindResource("AccentBrush") as Brush ?? Brushes.Gray;
        var track = Track ?? TryFindResource("TrackBrush") as Brush ?? Brushes.DimGray;
        var fraction = Maximum > 0 && double.IsFinite(Value) ? Math.Clamp(Value / Maximum, 0, 1) : 0;
        // Fina demais para traços (linha de operação no rodapé): contínua
        if (h < 4)
        {
            dc.DrawRectangle(track, null, new Rect(0, 0, w, h));
            if (IsIndeterminate) { var x = (w * 1.3) * (double)GetValue(PhaseProperty) - w * 0.3; var left = Math.Max(0, x); var right = Math.Min(w, x + w * 0.3); if (right > left) dc.DrawRectangle(fill, null, new Rect(left, 0, right - left, h)); }
            else if (fraction > 0) dc.DrawRectangle(fill, null, new Rect(0, 0, w * fraction, h));
            return;
        }
        var count = (int)((w + Step - Tick) / Step);
        int from = 0, to = fraction <= 0 ? 0 : Math.Clamp((int)Math.Round(count * fraction), 1, count);
        if (IsIndeterminate)
        {
            var size = Math.Max(4, count / 5);
            from = (int)((count + size) * (double)GetValue(PhaseProperty)) - size;
            to = from + size;
            // Sem animação: um trecho fixo no começo indica trabalho em andamento
            if (!Services.AppearanceService.AnimationsEnabled) { from = 0; to = size; }
        }
        for (var i = 0; i < count; i++) dc.DrawRectangle(i >= from && i < to ? fill : track, null, new Rect(i * Step, 0, Tick, h));
    }
}

/// <summary>Mostrador circular de traços (nota de saúde, medidores): cada traço aceso é uma fração do total.</summary>
public sealed class TickDial : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(TickDial),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0 a 100. NaN = sem leitura (só a trilha).</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>Recurso da cor acesa (ChartLineBrush, SuccessBrush, WarningBrush...).</summary>
    public string ToneKey { get; set; } = "ChartLineBrush";
    public double StartAngle { get; set; } = -90;
    public double Sweep { get; set; } = 360;

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        Draw(this, dc, new Point(ActualWidth / 2, ActualHeight / 2), size / 2, StartAngle, Sweep, Value, ToneKey);
    }

    internal static void Draw(FrameworkElement owner, DrawingContext dc, Point center, double radius, double start, double sweep, double value, string toneKey)
    {
        if (radius < 12) return;
        var lit = owner.TryFindResource(toneKey) as Brush ?? Brushes.Gray;
        var track = owner.TryFindResource("TrackBrush") as Brush ?? Brushes.DimGray;
        var thickness = radius >= 40 ? 2.5 : 2;
        var length = Math.Clamp(radius * 0.17, 6, 16);
        // Um traço a cada ~6 px de circunferência, sempre par para o meio cair num traço
        var count = Math.Max(20, (int)(2 * Math.PI * radius * sweep / 360 / 6) / 2 * 2);
        var fraction = double.IsFinite(value) ? Math.Clamp(value, 0, 100) / 100 : 0;
        var on = fraction <= 0 ? 0 : Math.Clamp((int)Math.Round(count * fraction), 1, count);
        var litPen = new Pen(lit, thickness); litPen.Freeze();
        var trackPen = new Pen(track, thickness); trackPen.Freeze();
        var full = sweep >= 359.9;
        for (var i = 0; i < count; i++)
        {
            var angle = (start + sweep * i / (full ? count : count - 1)) * Math.PI / 180;
            var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
            dc.DrawLine(i < on ? litPen : trackPen, new Point(center.X + (radius - length) * cos, center.Y + (radius - length) * sin), new Point(center.X + (radius - 1) * cos, center.Y + (radius - 1) * sin));
        }
    }
}
