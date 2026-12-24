using System.Windows;

namespace PQueirozOptimizer;

/// <summary>
/// Propriedades anexadas do design system usadas pelos estilos (Themes/Controls.xaml): o raio de um botão
/// muda sem precisar de outro template (pílula da barra superior, botões redondos de ícone).
/// </summary>
public static class QrzUi
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.RegisterAttached(
        "CornerRadius", typeof(CornerRadius), typeof(QrzUi), new FrameworkPropertyMetadata(new CornerRadius(8)));

    /// <summary>Botão em andamento: a régua de traços toma o lugar do texto (ver MainWindow.SetBusy).</summary>
    public static readonly DependencyProperty BusyProperty = DependencyProperty.RegisterAttached(
        "Busy", typeof(bool), typeof(QrzUi), new FrameworkPropertyMetadata(false));
    public static bool GetBusy(DependencyObject d) => (bool)d.GetValue(BusyProperty);
    public static void SetBusy(DependencyObject d, bool value) => d.SetValue(BusyProperty, value);

    public static CornerRadius GetCornerRadius(DependencyObject d) => (CornerRadius)d.GetValue(CornerRadiusProperty);
    public static void SetCornerRadius(DependencyObject d, CornerRadius value) => d.SetValue(CornerRadiusProperty, value);
}
