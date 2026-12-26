using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Configurações → Aparência: densidade, tamanho dos cards e animações. As cores são fixas (ThemeService).</summary>
public partial class MainWindow
{
    /// <summary>Muda uma preferência de aparência, aplica e grava.</summary>
    private void UpdateAppearance(Action<AppearanceSettings> change)
    {
        var next = AppearanceService.Current.Clone();
        change(next);
        SaveAppearance(next);
    }

    private FrameworkElement AppearanceSection()
    {
        var current = AppearanceService.Current;
        var panel = new StackPanel();

        panel.Children.Add(SettingsGroup("Espaço e tamanho", null,
            SettingRow("Densidade", "Espaço entre os elementos e dentro dos cards.",
                Segmented(new[] { "Compacta", "Padrão", "Confortável" }, (int)current.Density, i => UpdateAppearance(s => s.Density = (Density)i))),
            SettingRow("Tamanho dos cards", "Cards de monitoramento, hardware e das outras páginas.",
                Segmented(new[] { "Compacto", "Médio", "Grande" }, (int)current.CardSize, i => UpdateAppearance(s => s.CardSize = (CardSize)i)))));

        panel.Children.Add(SettingsGroup("Movimento", null, MotionRows(current).ToArray()));

        var restore = new Button { Content = "Restaurar padrão", Margin = new Thickness(0), IsEnabled = !IsDefaultAppearance(current) };
        restore.Click += (_, _) => { SaveAppearance(AppearanceService.Defaults()); ShowToast("Aparência", "Padrão restaurado: densidade Padrão, cards Médios e animações ligadas.", "Success"); };
        panel.Children.Add(SettingsGroup("Aparência original", null,
            SettingRow("Voltar ao padrão", "Densidade Padrão, cards Médios e animações ligadas.", restore)));
        return panel;
    }

    private IEnumerable<FrameworkElement> MotionRows(AppearanceSettings current)
    {
        yield return SettingRow("Animações da interface", "Entrada das páginas e transições. O monitor ao vivo e os gráficos continuam atualizando.",
            Switch(current.Animations, on => UpdateAppearance(s => s.Animations = on)));
        yield return SettingRow("Seguir a redução de movimento do Windows",
            "Desliga as animações quando \"Mostrar animações no Windows\" estiver desligado. Fica desligado por padrão porque o ajuste de efeitos visuais do próprio app desliga essa opção do Windows.",
            Switch(current.FollowSystemMotion, on => UpdateAppearance(s => s.FollowSystemMotion = on)));
    }

    /// <summary>Configurações → Tela inicial: os blocos do Início.</summary>
    private FrameworkElement HomeSettings()
    {
        var current = AppearanceService.Current;
        return SettingsGroup("Blocos do Início", "Escolha o que aparece no Início.",
            SettingRow("Alertas e recomendações", "Recomendações da última análise e alertas do sistema.", Switch(current.DashboardStatus, on => UpdateAppearance(s => s.DashboardStatus = on))),
            SettingRow("Acesso rápido", "Analisador de desempenho, Otimização inteligente, Central de saúde e Central de jogos.", Switch(current.DashboardQuickActions, on => UpdateAppearance(s => s.DashboardQuickActions = on))),
            SettingRow("Gráficos ao vivo", "Atividade de CPU, placa de vídeo, memória e rede nos cards, atualizada a cada segundo.", Switch(current.DashboardLive, on => UpdateAppearance(s => s.DashboardLive = on))),
            SettingRow("Cards de hardware", "Processador, memória, placa de vídeo, armazenamento e rede.", Switch(current.DashboardHardware, on => UpdateAppearance(s => s.DashboardHardware = on))),
            SettingRow("Atividade e configurações rápidas", "Últimas operações, seus jogos e os atalhos de configuração.", Switch(current.DashboardActivity, on => UpdateAppearance(s => s.DashboardActivity = on))));
    }

    private CheckBox Switch(bool value, Action<bool> changed)
    {
        var box = new CheckBox { IsChecked = value, Content = "" };
        box.SetResourceReference(StyleProperty, "SwitchCheckBox");
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return box;
    }

    private static bool IsDefaultAppearance(AppearanceSettings s) =>
        s.Density == Density.Default && s.CardSize == CardSize.Medium && s.Animations && !s.FollowSystemMotion;

    /// <summary>
    /// Linha de configuração: título e explicação à esquerda, controle à direita. Sem espaço para os dois, o controle desce
    /// para baixo do texto.
    /// </summary>
    private Grid SettingRow(string title, string detail, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, AppearanceService.Space(16)) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 560 };
        text.Children.Add(Text(title, 14, "TextBrush", FontWeights.Medium, wrap: true));
        var d = Text(detail, 13, "MutedBrush", wrap: true); d.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(d);
        grid.Children.Add(text);
        control.VerticalAlignment = VerticalAlignment.Center;
        // O leitor de tela anuncia o interruptor ou a lista com o título da linha
        if (control is Control and not Button && string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(control)))
            System.Windows.Automation.AutomationProperties.SetName(control, Translator.Tr(title));
        Grid.SetColumn(control, 1); grid.Children.Add(control);
        StackWhenNarrow(grid, control);
        return grid;
    }

    /// <summary>
    /// Numa grade de texto (coluna que estica) e controle (coluna automática à direita), passa o controle para a linha de
    /// baixo quando sobrariam menos de <paramref name="minText"/> para o texto. Interruptores são estreitos e nunca descem.
    /// </summary>
    private static void StackWhenNarrow(Grid grid, FrameworkElement side, double minText = 240)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var column = Grid.GetColumn(side);
        var sideMargin = new Thickness(20, 0, 0, 0);
        side.Margin = sideMargin; side.HorizontalAlignment = HorizontalAlignment.Right;
        double natural = 0; var stacked = false;
        grid.SizeChanged += (_, _) =>
        {
            // A largura natural só é conhecida na coluna automática (embaixo do texto o controle é medido com a sobra)
            if (!stacked) natural = Math.Max(natural, side.DesiredSize.Width);
            if (natural <= 0) return;
            var stack = grid.ActualWidth - natural < minText;
            if (stack == stacked) return;
            stacked = stack;
            Grid.SetRow(side, stack ? 1 : 0);
            Grid.SetColumn(side, stack ? column - 1 : column);
            side.Margin = stack ? new Thickness(0, 12, 0, 0) : sideMargin;
            side.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        };
    }

    /// <summary>Controle segmentado: opções lado a lado; a escolhida fica um degrau acima com texto forte, como nas abas; o destaque é só do foco.</summary>
    private Border Segmented(string[] options, int selected, Action<int> onSelect)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < options.Length; i++)
        {
            var index = i;
            var isSelected = i == selected;
            var label = Text(options[i], 13, isSelected ? "TextBrush" : "TextSecondaryBrush", isSelected ? FontWeights.SemiBold : FontWeights.Medium);
            var button = new Button { Content = label, Height = 34, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, i == options.Length - 1 ? 0 : 2, 0), MinWidth = 76 };
            button.SetResourceReference(StyleProperty, "GhostButton");
            if (isSelected)
            {
                button.SetResourceReference(BackgroundProperty, "SecondaryFillBrush");
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Selecionado"));
            }
            button.Click += (_, _) => { if (index != selected) onSelect(index); };
            row.Children.Add(button);
        }
        var host = new Border { Child = row, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left };
        host.SetResourceReference(Border.BackgroundProperty, "CardInsetBrush");
        return host;
    }
}
