using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Configurações → Aparência: tema, cores, intensidade, densidade, tamanho dos cards e animações.</summary>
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

        // Tema com a prévia logo abaixo: o efeito de cada escolha aparece sem rolar a página
        panel.Children.Add(SettingsGroup("Tema", "Muda só o visual do Qrztweaks. Automático segue o modo claro ou escuro do Windows.",
            ThemeGallery(current.Theme, theme => UpdateAppearance(s => s.Theme = theme)), AppearancePreview()));

        panel.Children.Add(SettingsGroup("Cores", null,
            SettingRow("Cor principal", "Leituras, seleção e foco. Uma cor escolhida aqui também pinta o botão principal.",
                ColorPicker(current.AccentColor, AccentChoices, ThemeAccent(current.Theme), hex => UpdateAppearance(s => s.AccentColor = hex))),
            SettingRow("Cor secundária", "Segunda linha dos gráficos e indicadores.",
                ColorPicker(current.SecondaryColor, SecondaryChoices, ThemeSecondary(current.Theme), hex => UpdateAppearance(s => s.SecondaryColor = hex))),
            SettingRow("Intensidade da cor", "Suave deixa as cores mais discretas; Vibrante, mais vivas.",
                Segmented(new[] { "Suave", "Padrão", "Vibrante" }, (int)current.Accent, i => UpdateAppearance(s => s.Accent = (AccentIntensity)i)))));

        panel.Children.Add(SettingsGroup("Espaço e tamanho", null,
            SettingRow("Densidade", "Espaço entre os elementos e dentro dos cards.",
                Segmented(new[] { "Compacta", "Padrão", "Confortável" }, (int)current.Density, i => UpdateAppearance(s => s.Density = (Density)i))),
            SettingRow("Tamanho dos cards", "Cards de monitoramento, hardware e das outras páginas.",
                Segmented(new[] { "Compacto", "Médio", "Grande" }, (int)current.CardSize, i => UpdateAppearance(s => s.CardSize = (CardSize)i)))));

        panel.Children.Add(SettingsGroup("Movimento e janela", null, MotionRows(current).ToArray()));

        var restore = new Button { Content = "Restaurar padrão", Margin = new Thickness(0), IsEnabled = !IsDefaultAppearance(current) };
        restore.Click += (_, _) => { SaveAppearance(AppearanceService.Defaults()); ShowToast("Aparência", "Padrão restaurado: tema Bancada, cores originais, densidade Padrão, cards Médios e animações ligadas.", "Success"); };
        panel.Children.Add(SettingsGroup("Aparência original", null,
            SettingRow("Voltar ao padrão", "Tema Bancada, cores originais, densidade Padrão, cards Médios e animações ligadas.", restore)));
        return panel;
    }

    private IEnumerable<FrameworkElement> MotionRows(AppearanceSettings current)
    {
        yield return SettingRow("Animações da interface", "Entrada das páginas e transições. O monitor ao vivo e os gráficos continuam atualizando.",
            Switch(current.Animations, on => UpdateAppearance(s => s.Animations = on)));
        yield return SettingRow("Seguir a redução de movimento do Windows",
            "Desliga as animações quando \"Mostrar animações no Windows\" estiver desligado. Fica desligado por padrão porque o ajuste de efeitos visuais do próprio app desliga essa opção do Windows.",
            Switch(current.FollowSystemMotion, on => UpdateAppearance(s => s.FollowSystemMotion = on)));

        var translucent = new CheckBox { IsChecked = current.Translucent && ThemeService.TranslucencySupported, Content = "", IsEnabled = ThemeService.TranslucencySupported };
        translucent.SetResourceReference(StyleProperty, "SwitchCheckBox");
        var reverting = false;
        translucent.Checked += (_, _) =>
        {
            if (reverting) return;
            if (!ConfirmSystemTransparency()) { reverting = true; translucent.IsChecked = false; reverting = false; return; }
            UpdateAppearance(s => s.Translucent = true);
        };
        translucent.Unchecked += (_, _) => { if (!reverting) UpdateAppearance(s => s.Translucent = false); };
        yield return SettingRow("Janela translúcida", ThemeService.TranslucencySupported
            ? "O fundo da janela fica desfocado e deixa ver o que está atrás, como nos aplicativos do Windows 11. Se precisar, liga também os efeitos de transparência do Windows (o app avisa antes)."
            : "Disponível só no Windows 11 (versão 22H2 ou mais nova).", translucent);

        if (ThemeService.TranslucencySupported && current.Translucent && !ThemeService.SystemTransparencyEnabled)
        {
            // Os efeitos foram desligados depois (no Windows ou por outro programa): explica e oferece religar
            var enable = new Button { Content = "Ligar efeitos", Margin = new Thickness(0) };
            enable.Click += (_, _) => ConfirmSystemTransparency();
            var warning = SettingRow("Efeitos de transparência desligados", "Os efeitos de transparência estão desligados no Windows, então a janela continua sólida.", enable);
            if (warning.Children[0] is Panel { Children: [TextBlock title, ..] }) title.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            yield return warning;
        }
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

    /// <summary>
    /// O translúcido depende dos efeitos de transparência do Windows. Se estiverem desligados, avisa que
    /// a opção vale para o sistema todo e só liga com a confirmação. Devolve se pode seguir.
    /// </summary>
    private bool ConfirmSystemTransparency()
    {
        if (ThemeService.SystemTransparencyEnabled) return true;
        var answer = Msg("Para a janela ficar translúcida, o app vai ligar os \"Efeitos de transparência\" do Windows (Personalização → Cores).\n\n"
            + "Isso vale para o Windows todo: a barra de tarefas, o menu Iniciar e outros aplicativos também ficam translúcidos. Dá para desligar depois em Personalização → Cores.\n\nLigar agora?",
            "Efeitos de transparência", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return false;
        if (ThemeService.EnableSystemTransparency()) return true;
        Msg("Não foi possível ligar os efeitos de transparência. Ligue manualmente em Configurações do Windows → Personalização → Cores.",
            "Efeitos de transparência", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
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
        s.Theme == ThemeMode.Dark && s.Accent == AccentIntensity.Default && s.Density == Density.Default && s.CardSize == CardSize.Medium && s.Animations && !s.Translucent
        && string.IsNullOrEmpty(s.AccentColor) && string.IsNullOrEmpty(s.SecondaryColor);

    // ================= Temas e cores =================
    /// <summary>Ordem e nomes dos temas na galeria.</summary>
    internal static readonly (ThemeMode Mode, string Name)[] Themes =
    {
        (ThemeMode.Dark, "Bancada"), (ThemeMode.Oled, "OLED"), (ThemeMode.Light, "Claro"), (ThemeMode.Graphite, "Cinza"),
        (ThemeMode.Ocean, "Oceano"), (ThemeMode.Forest, "Floresta"), (ThemeMode.Plum, "Ameixa"), (ThemeMode.Midnight, "Roxo meia-noite"), (ThemeMode.Sand, "Areia"), (ThemeMode.Auto, "Automático"),
    };

    // A primeira de cada lista (null) é a cor original do tema: a amostra vem de ThemeAccent/ThemeSecondary
    private static readonly (string? Hex, string Name, string Preview)[] AccentChoices =
    {
        (null, "Padrão do tema", ""), ("#8B5CF6", "Roxo", "#8B5CF6"), ("#06B6D4", "Ciano", "#06B6D4"), ("#10B981", "Verde", "#10B981"),
        ("#F97316", "Laranja", "#F97316"), ("#EC4899", "Rosa", "#EC4899"), ("#EF4444", "Vermelho", "#EF4444"), ("#EAB308", "Dourado", "#EAB308"),
    };
    private static readonly (string? Hex, string Name, string Preview)[] SecondaryChoices =
    {
        (null, "Padrão do tema", ""), ("#60A5FA", "Azul", "#60A5FA"), ("#A78BFA", "Lilás", "#A78BFA"), ("#34D399", "Verde", "#34D399"),
        ("#F472B6", "Rosa", "#F472B6"), ("#FB923C", "Laranja", "#FB923C"), ("#FACC15", "Amarelo", "#FACC15"),
    };

    /// <summary>Destaque original de cada tema, para as miniaturas e a amostra "Padrão do tema" (os mesmos valores do ThemeService).</summary>
    private static Color ThemeAccent(ThemeMode mode) => ThemeService.ParseColor(mode switch
    {
        ThemeMode.Light => "#0E7482",
        ThemeMode.Sand => "#0C748A",
        ThemeMode.Midnight => "#8547EE",
        ThemeMode.Ocean or ThemeMode.Forest or ThemeMode.Plum => "#1FC8E3",
        ThemeMode.Auto when !ThemeService.IsDark => "#0E7482",
        _ => "#63DCE6",
    })!.Value;

    private static Color ThemeSecondary(ThemeMode mode) => ThemeService.ParseColor(mode switch
    {
        ThemeMode.Light => "#595959",
        ThemeMode.Sand => "#2563EB",
        ThemeMode.Midnight => "#A78BFA",
        ThemeMode.Ocean or ThemeMode.Forest or ThemeMode.Plum => "#4C8DFF",
        ThemeMode.Auto when !ThemeService.IsDark => "#595959",
        _ => "#B8B8B8",
    })!.Value;

    /// <summary>Galeria de temas: miniatura com o fundo, o card, o texto e a régua de leitura de cada tema.</summary>
    private FrameworkElement ThemeGallery(ThemeMode selected, Action<ThemeMode> onSelect)
    {
        var grid = Responsive(new System.Windows.Controls.Primitives.UniformGrid { Margin = new Thickness(0, 0, -8, -8) }, 132, 5);
        var chosenAccent = ThemeService.ParseColor(AppearanceService.Current.AccentColor);
        foreach (var (mode, name) in Themes)
        {
            var isSelected = mode == selected;
            var preview = new Grid { Height = 68, ClipToBounds = true };
            if (mode == ThemeMode.Auto)
            {
                // Metade clara, metade escura
                preview.ColumnDefinitions.Add(new ColumnDefinition()); preview.ColumnDefinitions.Add(new ColumnDefinition());
                var light = ThemeMiniature(ThemeMode.Light, chosenAccent, new CornerRadius(8, 0, 0, 8));
                var dark = ThemeMiniature(ThemeMode.Dark, chosenAccent, new CornerRadius(0, 8, 8, 0));
                Grid.SetColumn(dark, 1);
                preview.Children.Add(light); preview.Children.Add(dark);
            }
            else preview.Children.Add(ThemeMiniature(mode, chosenAccent, new CornerRadius(8)));

            var caption = new DockPanel { Margin = new Thickness(4, 8, 4, 0) };
            var tick = GlyphIcon(Glyphs.Check, 14, "AccentBrush"); tick.Visibility = isSelected ? Visibility.Visible : Visibility.Hidden;
            DockPanel.SetDock(tick, Dock.Right); caption.Children.Add(tick);
            caption.Children.Add(Text(name, 13, isSelected ? "TextBrush" : "TextSecondaryBrush", isSelected ? FontWeights.SemiBold : FontWeights.Medium));
            var tile = new Button { Content = new StackPanel { Children = { preview, caption } }, Padding = new Thickness(6, 6, 6, 8), Margin = new Thickness(0, 0, 8, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            tile.SetResourceReference(BackgroundProperty, "CardInsetBrush");
            if (isSelected) tile.SetResourceReference(BorderBrushProperty, "AccentBrush");
            System.Windows.Automation.AutomationProperties.SetName(tile, Translator.Tr(name));
            if (isSelected) System.Windows.Automation.AutomationProperties.SetItemStatus(tile, Translator.Tr("Selecionado"));
            var chosen = mode;
            tile.Click += (_, _) => { if (chosen != selected) onSelect(chosen); };
            grid.Children.Add(tile);
        }
        return grid;
    }

    /// <summary>Uma tela em miniatura: card sobre o fundo, duas linhas de texto e a régua de traços no destaque do tema.</summary>
    private static Border ThemeMiniature(ThemeMode mode, Color? chosenAccent, CornerRadius corners)
    {
        var (background, surface, text) = ThemeService.Swatch(mode);
        SolidColorBrush Ink(double opacity = 1) => new(text) { Opacity = opacity };
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(new Border { Height = 4, Width = 32, CornerRadius = new CornerRadius(2), Background = Ink(), HorizontalAlignment = HorizontalAlignment.Left });
        lines.Children.Add(new Border { Height = 3, MaxWidth = 52, CornerRadius = new CornerRadius(1.5), Background = Ink(0.4), Margin = new Thickness(0, 5, 0, 7) });
        lines.Children.Add(new Controls.TickBar { Height = 6, Value = 60, Fill = new SolidColorBrush(chosenAccent ?? ThemeAccent(mode)), Track = Ink(0.2) });
        var card = new Border { Background = new SolidColorBrush(surface), CornerRadius = new CornerRadius(4), Margin = new Thickness(9), Padding = new Thickness(8, 0, 8, 0), Child = lines };
        // Fio na cor do texto: a miniatura não some quando o fundo dela é igual ao do app
        return new Border { Background = new SolidColorBrush(background), BorderBrush = Ink(0.14), BorderThickness = new Thickness(1), CornerRadius = corners, Child = card };
    }

    /// <summary>Amostras de cor prontas e um campo para uma cor própria (#RRGGBB).</summary>
    private FrameworkElement ColorPicker(string? current, (string? Hex, string Name, string Preview)[] choices, Color themeColor, Action<string?> onPick)
    {
        var normalized = ThemeService.ParseColor(current) is { } parsed ? ThemeService.Hex(parsed) : null;
        var isPreset = normalized is null || choices.Any(c => string.Equals(c.Hex, normalized, StringComparison.OrdinalIgnoreCase));
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
        foreach (var (hex, name, preview) in choices)
        {
            var selected = isPreset && string.Equals(hex, normalized, StringComparison.OrdinalIgnoreCase);
            var value = hex;
            var swatch = ColorSwatch(ThemeService.ParseColor(preview) ?? themeColor, name, selected);
            swatch.Click += (_, _) => { if (!selected) onPick(value); };
            swatches.Children.Add(swatch);
        }
        // Cor própria: aparece como amostra extra quando escolhida
        if (!isPreset && ThemeService.ParseColor(normalized) is { } custom)
            swatches.Children.Add(ColorSwatch(custom, Translator.Tr("Personalizada") + " " + normalized, true));

        var input = new TextBox { Width = 92, Text = isPreset ? "" : normalized ?? "", Margin = new Thickness(0, 0, 4, 0), ToolTip = "Código da cor, por exemplo #FF6A00", MaxLength = 7 };
        input.SetResourceReference(FontFamilyProperty, "MonoFont");
        QrzUi.SetHint(input, "#RRGGBB");
        System.Windows.Automation.AutomationProperties.SetName(input, Translator.Tr("Código da cor, por exemplo #FF6A00"));
        var apply = new Button { Content = "Usar", Margin = new Thickness(0) };
        void Submit()
        {
            if (ThemeService.ParseColor(input.Text) is { } color) onPick(ThemeService.Hex(color));
            else ShowToast("Cor personalizada", "Use o formato #RRGGBB, por exemplo #FF6A00.", "Warning");
        }
        apply.Click += (_, _) => Submit();
        input.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Submit(); };
        return new WrapPanel { Children = { swatches, new StackPanel { Orientation = Orientation.Horizontal, Children = { input, apply } } } };
    }

    /// <summary>Amostra redonda de cor, escolhida pelo mouse ou pelo teclado (Tab, setas e Espaço).</summary>
    private static RadioButton ColorSwatch(Color color, string name, bool selected)
    {
        var swatch = new RadioButton { Background = new SolidColorBrush(color), IsChecked = selected, ToolTip = Translator.Tr(name) };
        swatch.SetResourceReference(StyleProperty, "SwatchRadio");
        System.Windows.Automation.AutomationProperties.SetName(swatch, Translator.Tr(name));
        return swatch;
    }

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

    /// <summary>Controle segmentado: opções lado a lado; a escolhida fica um degrau acima, com contorno no destaque e texto forte.</summary>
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
                button.SetResourceReference(BorderBrushProperty, "AccentBrush");
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Selecionado"));
            }
            button.Click += (_, _) => { if (index != selected) onSelect(index); };
            row.Children.Add(button);
        }
        var host = new Border { Child = row, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left };
        host.SetResourceReference(Border.BackgroundProperty, "CardInsetBrush");
        return host;
    }

    /// <summary>Exemplos fixos (não são leituras reais) com as mesmas peças das páginas: leitura, régua, gráfico, mostrador e botões.</summary>
    private FrameworkElement AppearancePreview()
    {
        var panel = new StackPanel();
        panel.Children.Add(Text("Prévia com valores de exemplo", 13, "MutedBrush"));
        var grid = Responsive(new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 12, -12, -12) }, 176, 3);
        grid.Children.Add(MetricCard("CPU", "36", "ChartLineBrush", PreviewSeries(36, 1)));
        grid.Children.Add(MetricCard("Memória", "73", "ChartSecondaryBrush", PreviewSeries(73, 2)));

        var health = new StackPanel();
        health.Children.Add(Text("Saúde", 12, "MutedBrush"));
        var body = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false, IsHitTestVisible = false };
        var ring = ScoreRing(100, "", 76 * AppearanceService.CardScale);
        DockPanel.SetDock(ring, Dock.Left); body.Children.Add(ring);
        // Amostra dos dois botões mais usados, fora do Tab: não fazem nada
        var primary = new Button { Content = "Principal", Focusable = false, Margin = new Thickness(0, 0, 0, 8) };
        Primary(primary);
        var plain = new Button { Content = "Comum", Focusable = false, Margin = new Thickness(0) };
        var buttons = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { primary, plain } };
        DockPanel.SetDock(buttons, Dock.Right); body.Children.Add(buttons);
        health.Children.Add(body);
        grid.Children.Add(MetricShell(health));
        panel.Children.Add(grid);
        return panel;
    }

    private static double[] PreviewSeries(double level, int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, 40).Select(i => Math.Clamp(level + Math.Sin(i / 4.0 + seed) * 8 + random.NextDouble() * 6 - 3, 2, 98)).ToArray();
    }

    // ================= Card de métrica da prévia =================
    /// <summary>Card de métrica: leitura em fonte mono, régua de traços e a linha do último minuto.</summary>
    private static Border MetricCard(string title, string value, string tone, IReadOnlyList<double> series)
    {
        var stack = new StackPanel();
        stack.Children.Add(Reading(title, value, "%", 24 * AppearanceService.CardScale).Panel);
        var gauge = Gauge(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture), tone); gauge.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(gauge);
        var chart = new Controls.LineChart { Height = 44, Capacity = series.Count, Maximum = 100, ShowScale = false, ShowGrid = false, StrokeKey = tone, IsHitTestVisible = false, Margin = new Thickness(0, 10, 0, 0) };
        chart.SetValues(series.Select(v => (double?)v));
        stack.Children.Add(chart);
        return MetricShell(stack);
    }

    private static Border MetricShell(UIElement content)
    {
        var card = Inset(content, AppearanceService.Space(16));
        card.Margin = new Thickness(0, 0, 12, 12);
        return card;
    }
}
