using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Seletor rápido de modo de energia. Abre pelo atalho da Área de Trabalho (sem administrador)
/// ou por Ferramentas. Nos notebooks, o modo de energia do Windows é o que mais pesa na bateria.
/// </summary>
public partial class PowerModeWindow : Window
{
    private readonly ActivityLog _log;
    private readonly bool _closeAfterChoice;

    public PowerModeWindow(ActivityLog log, bool closeAfterChoice)
    {
        InitializeComponent();
        _log = log;
        _closeAfterChoice = closeAfterChoice;
        CtlTitleBar.Follow(this);
        Loaded += (_, _) =>
        {
            Render();
            // Aberto pelo atalho, o processo novo nem sempre ganha o foco: traz a janela para a frente
            Activate(); Topmost = true; Topmost = false;
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private void Render()
    {
        var hadFocus = OptionsScroll.IsKeyboardFocusWithin;
        var source = PowerModeService.GetSource();
        SourceText.Text = PowerModeService.Describe(source);
        HeaderIcon.Text = source.HasBattery && source.PluggedIn ? Glyphs.BatteryCharging : Glyphs.Battery;

        var active = PowerModeService.GetActivePlan();
        var plans = PowerModeService.GetPlans();
        var mode = PowerModeService.GetMode();
        var modesAvailable = mode != null && plans.Any(p => p.Id == PowerModeService.BalancedPlan);

        ModesPanel.Children.Clear();
        ModesHeader.Visibility = ModesPanel.Visibility = modesAvailable ? Visibility.Visible : Visibility.Collapsed;
        if (modesAvailable)
        {
            var onBalanced = active == PowerModeService.BalancedPlan;
            foreach (var (value, glyph, title, subtitle) in new[]
            {
                (PowerMode.Efficiency, Glyphs.SpeedLow, "Melhor eficiência energética", "Mais bateria e menos calor; o desempenho diminui."),
                (PowerMode.Balanced, Glyphs.SpeedMedium, "Equilibrado", "Padrão do Windows: equilibra desempenho e consumo."),
                (PowerMode.Performance, Glyphs.Speed, "Melhor desempenho", "Mais desempenho em jogos e programas pesados; ideal na tomada."),
            })
            {
                ModesPanel.Children.Add(Option(glyph, title, subtitle, onBalanced && mode == value, () => PowerModeService.SetMode(value)));
            }
        }

        // Com o modo de energia disponível, o Equilibrado já aparece acima como "Equilibrado"
        var otherPlans = plans.Where(p => !modesAvailable || p.Id != PowerModeService.BalancedPlan).ToList();
        PlansPanel.Children.Clear();
        PlansHeader.Visibility = PlansPanel.Visibility = otherPlans.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var plan in otherPlans)
        {
            var subtitle = plan.Name.Contains("PQueiroz", StringComparison.OrdinalIgnoreCase) || plan.Name.Equals("Qrz", StringComparison.OrdinalIgnoreCase) ? "Criado pelo Qrztweaks" : "Plano de energia instalado neste PC";
            PlansPanel.Children.Add(Option(Glyphs.Power, plan.Name, subtitle, active == plan.Id, () => PowerModeService.SetActivePlan(plan.Id)));
        }
        EmptyPanel.Visibility = plans.Count == 0 && !modesAvailable ? Visibility.Visible : Visibility.Collapsed;
        // As opções são refeitas depois da escolha: o foco do teclado fica na que está ativa
        if (hadFocus) ModesPanel.Children.OfType<Button>().Concat(PlansPanel.Children.OfType<Button>()).FirstOrDefault(b => b.Tag is true)?.Focus();
    }

    private Button Option(string glyph, string title, string subtitle, bool active, Action apply)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = GlyphIcon(glyph, 18, active ? "AccentBrush" : "TextSecondaryBrush"); icon.Width = 20;
        grid.Children.Add(icon);

        var text = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = title, FontSize = 14, FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        text.Children.Add(name);
        var detail = new TextBlock { Text = subtitle, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        detail.SetResourceReference(TextBlock.ForegroundProperty, active ? "TextSecondaryBrush" : "MutedBrush");
        text.Children.Add(detail);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        if (active)
        {
            var check = GlyphIcon(Glyphs.Check, 16, "AccentBrush");
            Grid.SetColumn(check, 2);
            grid.Children.Add(check);
        }

        // A ativa: um degrau acima, contorno no destaque e a marca (nunca só a cor)
        var button = new Button { Content = grid, Tag = active, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8) };
        button.SetResourceReference(Control.BackgroundProperty, active ? "SecondaryFillBrush" : "CardBgBrush");
        if (active) button.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
        System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(title));
        if (active) System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Ativo"));
        button.Click += (_, _) => Choose(apply, title);
        return button;
    }

    private async void Choose(Action apply, string title)
    {
        try
        {
            apply();
            _log.Write("SUCCESS", "Modo de energia alterado: " + title);
            Render();
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            StatusText.Text = "Ativado: " + title;
            if (_closeAfterChoice)
            {
                await Task.Delay(900);
                Close();
            }
        }
        catch (InvalidOperationException ex)
        {
            _log.Write("ERROR", "Modo de energia: " + ex.Message);
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            StatusText.Text = ex.Message;
        }
    }

    private static TextBlock GlyphIcon(string glyph, double size, string brushKey)
    {
        var icon = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return icon;
    }

    private void Retry_Click(object sender, RoutedEventArgs e) => Render();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
