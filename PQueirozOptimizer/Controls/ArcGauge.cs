using System.Windows;
using System.Windows.Media;

namespace PQueirozOptimizer.Controls;

/// <summary>
/// Medidor em arco de 270° (estilo velocímetro) do Início: traços acesos no destaque sobre a trilha
/// apagada. Só redesenha quando o valor muda; as cores vêm dos recursos do tema a cada desenho.
/// </summary>
public sealed class ArcGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(ArcGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0 a 100. NaN = sem leitura (só a trilha).</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Thickness { get; set; } = 10;

    private const double Sweep = 270, Start = 135; // abre embaixo, como um velocímetro

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        TickDial.Draw(this, dc, new Point(ActualWidth / 2, ActualHeight / 2), size / 2 - 1, Start, Sweep, Value, "ChartLineBrush");
    }
}
