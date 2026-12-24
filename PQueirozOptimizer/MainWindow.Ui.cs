using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Códigos dos ícones da fonte Phosphor embutida (Assets/Fonts/Phosphor.ttf, MIT; nomes em phosphoricons.com). A versão preenchida (Phosphor-Fill) usa os mesmos códigos. Sem emojis.</summary>
public static class Glyphs
{
    public static readonly string Home = G(0xE2C2);
    public static readonly string Lightning = G(0xE2DE);
    public static readonly string Monitor = G(0xE32E);
    public static readonly string Disc = G(0xE564);
    public static readonly string Repair = G(0xE5D4);
    public static readonly string History = G(0xE1A0);
    public static readonly string Settings = G(0xE272);
    public static readonly string Info = G(0xE2CE);
    public static readonly string Document = G(0xE23A);
    public static readonly string Chip = G(0xE610);
    public static readonly string Key = G(0xE2D6);
    public static readonly string Copy = G(0xE1CA);
    public static readonly string Diagnostic = G(0xE000);
    public static readonly string Broom = G(0xEC54);
    public static readonly string Shield = G(0xE40C);
    public static readonly string Speed = G(0xE628);
    public static readonly string Memory = G(0xE9C4);
    public static readonly string Drive = G(0xE29E);
    public static readonly string Clock = G(0xE19A);
    public static readonly string Refresh = G(0xE094);
    public static readonly string Undo = G(0xE08A);
    public static readonly string Check = G(0xE182);
    public static readonly string Warning = G(0xE4E0);
    public static readonly string Error = G(0xE4E2);
    public static readonly string Download = G(0xE20C);
    public static readonly string Folder = G(0xE256);
    public static readonly string Delete = G(0xE4A6);
    public static readonly string Game = G(0xE26E);
    public static readonly string Sun = G(0xE472);
    public static readonly string Moon = G(0xE330);
    public static readonly string Maximize = G(0xE45E);
    public static readonly string Restore = G(0xE1CC);
    public static readonly string ChevronRight = G(0xE13A);
    public static readonly string ChevronDown = G(0xE136);
    public static readonly string ChevronUp = G(0xE13C);
    public static readonly string ArrowUp = G(0xE08E);
    public static readonly string Power = G(0xE3DA);
    public static readonly string Cancel = G(0xE4F6);
    public static readonly string Battery = G(0xE0C2);
    public static readonly string BatteryCharging = G(0xE0BA);
    public static readonly string SpeedLow = G(0xE2DA);
    public static readonly string SpeedMedium = G(0xE750);
    public static readonly string OpenInNew = G(0xE5DE);
    public static readonly string Lock = G(0xE308);
    public static readonly string Search = G(0xE30C);
    public static readonly string Person = G(0xE4C4);
    public static readonly string Globe = G(0xE288);
    public static readonly string Network = G(0xE4EA);
    public static readonly string Wifi = G(0xE4EA);
    public static readonly string Ethernet = G(0xEDDE);
    public static readonly string Play = G(0xE3D0);
    public static readonly string Pause = G(0xE39E);
    public static readonly string Stop = G(0xE46C);
    public static readonly string Package = G(0xE390);
    public static readonly string Add = G(0xE3D4);
    public static readonly string Restore2 = G(0xE19E);
    public static readonly string Library = G(0xE758);
    public static readonly string Services = G(0xE466);
    public static readonly string Apps = G(0xE464);
    public static readonly string Speaker = G(0xE44A);
    public static readonly string Bluetooth = G(0xE0DA);
    public static readonly string Print = G(0xE3DC);
    public static readonly string Video = G(0xE4DA);
    public static readonly string Tag = G(0xE478);
    public static readonly string Rocket2 = G(0xE2DE);
    public static readonly string Personalize = G(0xE6F0);
    public static readonly string Code = G(0xE1BC);
    public static readonly string Laptop = G(0xE586);
    public static readonly string Save = G(0xE248);
    public static readonly string Edit = G(0xE3B4);
    public static readonly string Upload = G(0xE4C0);
    public static readonly string Filter = G(0xE266);
    public static readonly string Pin = G(0xE3E2);
    public static readonly string Bell = G(0xE0CE);
    public static readonly string Thermometer = G(0xE5C6);
    public static readonly string Heart = G(0xE2A8);
    public static readonly string HeartPulse = G(0xE2AC);
    public static readonly string Devices = G(0xEBA4);
    public static readonly string Usb = G(0xE956);
    public static readonly string Health = G(0xE2AC);
    public static readonly string MyPc = G(0xE562);
    public static readonly string Flask = G(0xE79E);
    public static readonly string AreaChart = G(0xE154);
    public static readonly string Sliders = G(0xE434);
    public static readonly string Palette = G(0xE6C8);
    public static readonly string CloudDownload = G(0xE1AC);
    public static readonly string Bug = G(0xE5F4);
    public static readonly string Fire = G(0xE242);

    // Acréscimos da 4.0
    public static readonly string Minus = G(0xE32A);
    public static readonly string Dots = G(0xE1FE);
    public static readonly string Star = G(0xE46A);
    public static readonly string Timer = G(0xE492);
    public static readonly string Gpu = G(0xE612);
    public static readonly string Circuit = G(0xE9C2);
    public static readonly string Toolbox = G(0xECA0);
    public static readonly string Recycle = G(0xE75A);
    public static readonly string Target = G(0xE1D8);
    public static readonly string Trophy = G(0xE67E);
    public static readonly string Eye = G(0xE220);
    public static readonly string EyeSlash = G(0xE224);
    public static readonly string Keyboard = G(0xE2D8);
    public static readonly string Mouse = G(0xE644);
    public static readonly string ArrowRight = G(0xE06C);
    public static readonly string ArrowLeft = G(0xE058);
    public static readonly string ArrowDown = G(0xE03E);
    public static readonly string CaretLeft = G(0xE138);
    public static readonly string Swap = G(0xE0A0);
    public static readonly string List = G(0xE2F0);
    public static readonly string Rows = G(0xE5A2);
    public static readonly string Translate = G(0xE4A2);
    public static readonly string Command = G(0xE1C4);
    public static readonly string Lightbulb = G(0xE2DC);
    public static readonly string Heartbeat = G(0xE2AC);
    public static readonly string CheckCircle = G(0xE184);
    public static readonly string XCircle = G(0xE4F8);
    public static readonly string Question = G(0xE3E8);
    public static readonly string Wind = G(0xE5D2);
    public static readonly string Hash = G(0xE2A2);
    public static readonly string Github = G(0xE576);
    public static readonly string Discord = G(0xE61A);
    public static readonly string Windows = G(0xE692);
    public static readonly string Steam = G(0xEAD4);
    public static readonly string Archive = G(0xE00C);
    public static readonly string Sidebar = G(0xEC24);
    public static readonly string Ranking = G(0xED62);
    public static readonly string Broadcast = G(0xE0F2);

    private static string G(int code) => char.ConvertFromUtf32(code);
}

public partial class MainWindow
{
    /// <summary>MessageBox com texto e título traduzidos para o idioma ativo.</summary>
    private static MessageBoxResult Msg(string text, string caption = "Qrztweaks", MessageBoxButton button = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
        => MessageBox.Show(Services.Translator.Tr(text), Services.Translator.Tr(caption), button, icon, defaultResult);

    /// <summary>
    /// Abre um endereço no navegador. Aceita apenas http/https e os esquemas explícitos de configurações do Windows.
    /// usuário e o aplicativo roda como administrador, então nunca executa um caminho local daqui.
    /// </summary>
    private void OpenUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp &&
             !uri.Scheme.Equals("ms-settings", StringComparison.OrdinalIgnoreCase) &&
             !uri.Scheme.Equals("windowsdefender", StringComparison.OrdinalIgnoreCase)))
        {
            _log.Write("WARN", "Link ignorado (não é um endereço da web): " + url);
            OperationStatus.Text = "Link inválido: " + url;
            return;
        }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _log.Write("ERROR", "Não foi possível abrir o navegador: " + ex.Message);
            Msg("Falha ao abrir navegador: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Copia um texto; outro programa pode estar com a área de transferência aberta.</summary>
    private void CopyText(string text, string confirmation)
    {
        try { Clipboard.SetText(text); OperationStatus.Text = confirmation; }
        catch (System.Runtime.InteropServices.ExternalException) { OperationStatus.Text = "A área de transferência está em uso por outro programa. Tente novamente."; }
    }

    /// <summary>Abre o Explorador de Arquivos com o arquivo selecionado.</summary>
    private void ShowInFolder(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { _log.Write("WARN", "Não foi possível abrir a pasta: " + ex.Message); }
    }

    // ===================================================================================================
    // Design system: estas funções são a API visual das páginas. Elas leem os tokens do ThemeService, então
    // mudar o visual aqui muda todas as telas de uma vez, sem cada página decidir cor, raio ou espaço.
    // ===================================================================================================

    /// <summary>
    /// Escala única de tipografia (12 · 13 · 14 · 16 · 20 · 24 · 30 · 48): qualquer tamanho pedido cai no degrau mais
    /// próximo, para as páginas não misturarem uma dúzia de tamanhos quase iguais.
    /// </summary>
    private static double TypeScale(double size) => size switch { <= 12 => 12, <= 13 => 13, <= 14.5 => 14, <= 17 => 16, <= 21 => 20, <= 26 => 24, <= 38 => 30, _ => 48 };

    private TextBlock Label(string text, double size = 13, bool muted = false)
    {
        var label = new TextBlock { Text = text, FontSize = TypeScale(size), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        if (size >= 18) { label.FontWeight = FontWeights.SemiBold; label.Margin = new Thickness(0, 4, 0, 12); }
        label.SetResourceReference(TextBlock.ForegroundProperty, muted ? "MutedBrush" : "TextBrush");
        return label;
    }

    private static TextBlock GlyphIcon(string glyph, double size = 16, string brushKey = "TextBrush")
    {
        var icon = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return icon;
    }

    /// <summary>
    /// Ícone solto, sem caixinha: neutro no uso comum e colorido só quando o tom informa um estado (sucesso, aviso, erro).
    /// </summary>
    private static Border IconChip(string glyph, string tone = "Accent", double size = 40)
    {
        var side = Math.Max(20, size * 0.62);
        return new Border { Width = side, Height = side, Background = Brushes.Transparent, Child = GlyphIcon(glyph, Math.Clamp(size * 0.5, 16, 28), tone is "Accent" or "Info" ? "TextSecondaryBrush" : tone + "Brush") };
    }

    /// <summary>Ícone vetorial das otimizações, solto e na cor do texto.</summary>
    private static Border OutlineChip(VectorIcon icon, double size = 42, bool primary = false)
    {
        var side = Math.Max(20, size * 0.62);
        return new Border { Width = side, Height = side, Background = Brushes.Transparent, Child = OptimizationIcons.Render(icon, side, "TextBrush") };
    }

    /// <summary>Selo (QrzBadge): texto curto no tom pedido sobre um degrau neutro. A cor fica na palavra, não num bloco colorido.</summary>
    private static Border Pill(string text, string tone = "Accent")
    {
        var label = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.Medium };
        label.SetResourceReference(TextBlock.ForegroundProperty, tone switch { "Accent" or "Info" => "TextSecondaryBrush", "Muted" => "MutedBrush", _ => tone + "Brush" });
        var pill = new Border { Padding = new Thickness(8, 3, 8, 3), Child = label, VerticalAlignment = VerticalAlignment.Center };
        pill.SetResourceReference(Border.CornerRadiusProperty, "BadgeRadius");
        pill.SetResourceReference(Border.BackgroundProperty, "NavHoverBrush");
        return pill;
    }

    /// <summary>Card (QrzCard): um degrau de cinza acima do fundo, plano; nos temas neutros sem borda, nos demais com um fio.</summary>
    private Border Surface(UIElement content)
    {
        var border = new Border { Child = content, Padding = AppearanceService.CardPadding, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, AppearanceService.Space(16)) };
        border.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        border.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        return border;
    }

    /// <summary>Caixa interna, um degrau acima do card (valores agrupados). Use pouco: espaço ou um fio costuma bastar.</summary>
    private static Border Inset(UIElement content, double padding = 12)
    {
        var box = new Border { Child = content, Padding = new Thickness(padding), BorderThickness = new Thickness(1) };
        box.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        box.SetResourceReference(Border.BackgroundProperty, "CardInsetBrush");
        box.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        return box;
    }

    private void Primary(Button button)
    {
        button.SetResourceReference(StyleProperty, "PrimaryButton");
        button.ClearValue(Button.BackgroundProperty);
        button.ClearValue(Button.BorderBrushProperty);
        button.ClearValue(Button.ForegroundProperty);
    }

    /// <summary>Botão com ícone à esquerda do texto (QrzButton). Principal = preenchido, um por tela; os outros são neutros, com o ícone na cor do texto.</summary>
    private static Button IconButton(string glyph, string text, bool primary = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = GlyphIcon(glyph, 16);
        icon.Margin = new Thickness(0, 0, 8, 0);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Foreground = null });
        // Centralizado: em linhas com texto de várias linhas o botão não estica na altura
        var button = new Button { Content = content, VerticalAlignment = VerticalAlignment.Center };
        // Ícone e texto seguem a cor do botão, seja qual for o estilo aplicado depois
        ((TextBlock)content.Children[1]).SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
        icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
        // Sem isto o leitor de telas anuncia um botão sem nome; ligado ao texto para seguir idioma e trocas de rótulo
        button.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = content.Children[1] });
        if (primary) button.SetResourceReference(StyleProperty, "PrimaryButton");
        return button;
    }

    /// <summary>Botão secundário (um degrau acima do comum) com ícone.</summary>
    private static Button SecondaryButton(string glyph, string text)
    {
        var button = IconButton(glyph, text);
        button.SetResourceReference(StyleProperty, "SecondaryButton");
        return button;
    }

    /// <summary>Botão compacto "Texto ›" dos cards de acesso rápido.</summary>
    private static Button ChevronButton(string text, bool primary = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(label);
        var arrow = GlyphIcon(Glyphs.ChevronRight, 14, primary ? "OnPrimaryBrush" : "TextSecondaryBrush");
        arrow.Margin = new Thickness(6, 0, 0, 0);
        content.Children.Add(arrow);
        var button = new Button { Content = content, Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
        if (primary) button.SetResourceReference(StyleProperty, "PrimaryButton");
        return button;
    }

    /// <summary>Bolinha de estado (verde/amarelo/vermelho/cinza). O estado sempre vem acompanhado de texto.</summary>
    private static Ellipse StatusDot(string tone, double size = 8)
    {
        var dot = new Ellipse { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, tone + "Brush");
        return dot;
    }

    /// <summary>Linha de detalhe: rótulo discreto à esquerda, valor à direita (sem ícone por linha, para não poluir).</summary>
    private static DockPanel DetailRow(string glyph, string label, string value, string valueBrush = "TextBrush", bool systemValue = true)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var v = new TextBlock { Text = value, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240, ToolTip = value };
        if (systemValue) v.Tag = Translator.SystemDataTag;
        v.SetResourceReference(TextBlock.ForegroundProperty, valueBrush);
        DockPanel.SetDock(v, Dock.Right); row.Children.Add(v);
        var l = new TextBlock { Text = label, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        row.Children.Add(l);
        return row;
    }

    /// <summary>Estado vazio (QrzEmptyState): ícone, título, explicação e uma ação opcional.</summary>
    private Border EmptyState(string glyph, string title, string text, Button? action = null)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460, Margin = new Thickness(0, 12, 0, 12) };
        var chip = IconChip(glyph, "Accent", 56); chip.Margin = new Thickness(0, 0, 0, 12); chip.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(chip);
        var t = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        stack.Children.Add(t);
        var d = new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(0, 4, 0, 0), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        d.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        stack.Children.Add(d);
        if (action != null) { action.Margin = new Thickness(0, 16, 0, 0); action.HorizontalAlignment = HorizontalAlignment.Center; stack.Children.Add(action); }
        return Surface(stack);
    }

    /// <summary>Cartão de estatística: ícone, rótulo discreto e valor em destaque.</summary>
    private Border Card(string title, string value, string? glyph = null, string brushKey = "AccentBrush")
    {
        var tone = brushKey.Replace("Brush", "");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var scale = AppearanceService.CardScale;
        var chip = IconChip(glyph ?? Glyphs.Info, tone, 36 * scale);
        chip.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(chip);

        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var t = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        // No máximo duas linhas: nomes longos ("Intel(R) Core(TM)...") terminam em reticências com o nome completo na dica
        var v = new TextBlock { Text = value, FontSize = 14 * scale, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 14 * scale * 2.7, ToolTip = value };
        v.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        text.Children.Add(t); text.Children.Add(v);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var card = new Border { Padding = new Thickness(AppearanceService.Space(16) * scale), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 14, AppearanceService.Space(14)), Child = grid };
        card.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        card.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        return card;
    }

    /// <summary>Mostrador de traços (0–100) com o valor no centro. A cor diz o estado: destaque, aviso ou erro.</summary>
    private static Grid ScoreRing(double value, string caption, double size = 128)
    {
        value = Math.Clamp(value, 0, 100);
        var grid = new Grid { Width = size, Height = size };
        var dial = new Controls.TickDial { Value = value, ToneKey = value >= 80 ? "ChartLineBrush" : value >= 50 ? "WarningBrush" : "DangerBrush" };
        // Os traços acendem um a um ao aparecer (uma vez só)
        if (Application.Current?.MainWindow is { IsVisible: true } && AppearanceService.AnimationsEnabled)
            dial.BeginAnimation(Controls.TickDial.ValueProperty, new System.Windows.Media.Animation.DoubleAnimation(0, value, TimeSpan.FromMilliseconds(300)) { EasingFunction = Motion.Ease });
        grid.Children.Add(dial);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var number = new TextBlock { Text = ((int)Math.Round(value)).ToString(), FontSize = Math.Round(size * 0.28), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        labels.Children.Add(number);
        if (!string.IsNullOrEmpty(caption))
        {
            var small = new TextBlock { Text = caption, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
            small.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            labels.Children.Add(small);
        }
        grid.Children.Add(labels);
        return grid;
    }

    /// <summary>Cabeçalho de seção (QrzSectionHeader): título e subtítulo opcional.</summary>
    private StackPanel SectionHeader(string title, string? subtitle = null)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        var t = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        panel.Children.Add(t);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            var s = new TextBlock { Text = subtitle, FontSize = 13, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            s.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            panel.Children.Add(s);
        }
        return panel;
    }
}
