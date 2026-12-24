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

    /// <summary>Texto de exemplo de um campo vazio, desenhado pelo próprio estilo do TextBox.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached(
        "Hint", typeof(string), typeof(QrzUi), new FrameworkPropertyMetadata(""));
    public static string GetHint(DependencyObject d) => (string)d.GetValue(HintProperty);
    public static void SetHint(DependencyObject d, string value) => d.SetValue(HintProperty, value);

    public static CornerRadius GetCornerRadius(DependencyObject d) => (CornerRadius)d.GetValue(CornerRadiusProperty);
    public static void SetCornerRadius(DependencyObject d, CornerRadius value) => d.SetValue(CornerRadiusProperty, value);
}

/// <summary>Barra de título das janelas avulsas no mesmo modo (claro ou escuro) do tema do app.</summary>
internal static class CtlTitleBar
{
    private const int DwmUseImmersiveDarkMode = 20;
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Follow(Window window)
    {
        void Update()
        {
            var dark = Services.ThemeService.IsDark ? 1 : 0;
            DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int));
        }
        window.SourceInitialized += (_, _) => Update();
        // O tema pode ter mudado enquanto a janela estava aberta
        window.Activated += (_, _) => Update();
    }
}
