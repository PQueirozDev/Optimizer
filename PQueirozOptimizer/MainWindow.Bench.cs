using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Peças da interface 4.0 ("Bancada"): listas com fio em vez de um card por linha, leituras em fonte mono, réguas de
/// traços, e os estados de carregando e erro. Completa os helpers de MainWindow.Ui.cs, que continuam valendo.
/// </summary>
public partial class MainWindow
{
    // ================= Botões =================
    /// <summary>Ação que apaga, remove ou reverte: texto e ícone no tom de erro.</summary>
    private static Button DangerButton(string glyph, string text)
    {
        var button = IconButton(glyph, text);
        button.SetResourceReference(StyleProperty, "DangerButton");
        return button;
    }

    /// <summary>Ação de terceiro nível: só texto (e ícone, se houver), sem fundo até passar o mouse.</summary>
    private static Button GhostButton(string text, string? glyph = null)
    {
        var button = glyph is null ? new Button { Content = text, VerticalAlignment = VerticalAlignment.Center } : IconButton(glyph, text);
        button.SetResourceReference(StyleProperty, "GhostButton");
        return button;
    }

    /// <summary>Botão só com ícone, sem fundo (ações dentro de linhas). O nome vai na dica e para leitores de tela.</summary>
    private static Button QuietIcon(string glyph, string tooltip, Action? click = null)
    {
        var button = new Button { ToolTip = Translator.Tr(tooltip), VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "QuietIconButton");
        var icon = GlyphIcon(glyph, 16);
        icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
        button.Content = icon;
        System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(tooltip));
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Liga ou desliga o estado "em andamento": o botão trava e a régua de traços ocupa o lugar do texto.</summary>
    private static void SetBusy(Button button, bool busy)
    {
        QrzUi.SetBusy(button, busy);
        button.IsEnabled = !busy;
        System.Windows.Automation.AutomationProperties.SetItemStatus(button, busy ? Translator.Tr("Em andamento") : "");
    }

    // ================= Texto =================
    /// <summary>Título de grupo fora dos cards (14, forte), com uma nota curta e uma ação opcional à direita.</summary>
    private static DockPanel GroupTitle(string title, string? note = null, FrameworkElement? right = null)
    {
        var dock = new DockPanel { Margin = new Thickness(0, AppearanceService.Space(8), 0, AppearanceService.Space(12)) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Text(title, 14, "TextBrush", FontWeights.SemiBold));
        if (!string.IsNullOrWhiteSpace(note)) { var n = Text(note, 13, "MutedBrush"); n.Margin = new Thickness(10, 0, 0, 0); n.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(n); }
        dock.Children.Add(row);
        return dock;
    }

    /// <summary>Texto simples do design system: tamanho da escala, cor por token, sem margem.</summary>
    private static TextBlock Text(string text, double size = 13, string brush = "TextBrush", FontWeight? weight = null, bool wrap = false)
    {
        var block = new TextBlock { Text = text, FontSize = TypeScale(size), FontWeight = weight ?? FontWeights.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        if (size >= 20) block.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        return block;
    }

    /// <summary>
    /// Leitura de instrumento: rótulo discreto, valor grande em fonte mono e a unidade menor ao lado. Devolve o texto do
    /// valor para as atualizações ao vivo.
    /// </summary>
    private static (StackPanel Panel, TextBlock Value) Reading(string label, string value, string? unit = null, double size = 24, string brush = "TextBrush")
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(label, 12, "MutedBrush"));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var number = Text(value, size, brush, FontWeights.Medium);
        number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        number.Tag = Translator.SystemDataTag;
        line.Children.Add(number);
        if (!string.IsNullOrEmpty(unit)) { var u = Text(unit, size >= 24 ? 14 : 12, "MutedBrush"); u.Margin = new Thickness(6, 0, 0, size >= 24 ? 3 : 1); u.VerticalAlignment = VerticalAlignment.Bottom; line.Children.Add(u); }
        panel.Children.Add(line);
        return (panel, number);
    }

    /// <summary>Régua de traços de 0 a 100 (8 px); <paramref name="toneKey"/> é o recurso da cor acesa.</summary>
    private static ProgressBar Gauge(double value, string toneKey = "AccentBrush", double height = 8)
    {
        var bar = new ProgressBar { Maximum = 100, Value = value, Height = height };
        bar.SetResourceReference(Control.ForegroundProperty, toneKey);
        return bar;
    }

    // ================= Listas =================
    /// <summary>Fio de 1 px entre itens.</summary>
    private static Border Hairline(double margin = 0)
    {
        var line = new Border { Height = 1, Margin = new Thickness(0, margin, 0, margin), SnapsToDevicePixels = true };
        line.SetResourceReference(Border.BackgroundProperty, "BorderSubtleBrush");
        return line;
    }

    /// <summary>
    /// Lista num card só: as linhas ficam separadas por um fio, em vez de um card com borda por item. Use com
    /// <see cref="BenchRow"/>.
    /// </summary>
    private static Border RowList(IEnumerable<UIElement> rows)
    {
        var stack = new StackPanel();
        foreach (var row in rows)
        {
            if (stack.Children.Count > 0) stack.Children.Add(Hairline());
            stack.Children.Add(row);
        }
        var card = HomeCard(stack);
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(4), AppearanceService.Space(20), AppearanceService.Space(4));
        return card;
    }

    /// <summary>
    /// Linha padrão de lista: ícone opcional, título com detalhe embaixo e, à direita, selos, valor ou controle, sempre
    /// centralizados na altura. Sem fundo nem borda: quem agrupa é a <see cref="RowList"/>.
    /// </summary>
    private static Grid BenchRow(string? glyph, string title, string? detail, params FrameworkElement[] right)
    {
        var grid = new Grid { Margin = new Thickness(0, AppearanceService.Space(12), 0, AppearanceService.Space(12)), Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (glyph != null) { var icon = GlyphIcon(glyph, 18, "TextSecondaryBrush"); icon.Width = 20; icon.Margin = new Thickness(0, 0, 14, 0); grid.Children.Add(icon); }
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text(title, 14, "TextBrush", FontWeights.Medium, wrap: true));
        if (!string.IsNullOrWhiteSpace(detail)) { var d = Text(detail, 13, "MutedBrush", wrap: true); d.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(d); }
        Grid.SetColumn(texts, 1); grid.Children.Add(texts);
        if (right.Length > 0)
        {
            var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            for (var i = 0; i < right.Length; i++) { right[i].Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0); right[i].VerticalAlignment = VerticalAlignment.Center; side.Children.Add(right[i]); }
            Grid.SetColumn(side, 2); grid.Children.Add(side);
        }
        return grid;
    }

    /// <summary>
    /// Abertura de página: título e texto à esquerda, uma leitura ou mostrador à direita e, embaixo, as ações (a primeira
    /// é a principal). Um por página, no máximo.
    /// </summary>
    private static Border Lead(string title, string text, FrameworkElement? right, params Button[] actions)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left };
        left.Children.Add(Text(title, 20, "TextBrush", FontWeights.SemiBold, wrap: true));
        var body = Text(text, 13, "TextSecondaryBrush", wrap: true); body.Margin = new Thickness(0, 6, 0, 0); body.LineHeight = 20;
        left.Children.Add(body);
        if (actions.Length > 0)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            foreach (var action in actions) { action.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(action); }
            left.Children.Add(row);
        }
        grid.Children.Add(left);
        if (right != null) { right.VerticalAlignment = VerticalAlignment.Center; right.Margin = new Thickness(32, 0, 0, 0); Grid.SetColumn(right, 1); grid.Children.Add(right); }
        var card = HomeCard(grid, "HeroBrush");
        card.Padding = new Thickness(AppearanceService.Space(24));
        return card;
    }

    // ================= Estados =================
    /// <summary>Carregando: linhas apagadas no formato da lista que vai aparecer, com o texto do que está sendo lido.</summary>
    private static Border LoadingRows(string text, int rows = 4)
    {
        var stack = new StackPanel();
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        head.Children.Add(Text(text, 13, "MutedBrush"));
        head.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 8, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Width = 240 });
        stack.Children.Add(head);
        for (var i = 0; i < rows; i++)
        {
            var row = new StackPanel { Margin = new Thickness(0, 12, 0, 12), Opacity = 1 - i * (0.7 / Math.Max(1, rows)) };
            foreach (var (width, height) in new[] { (180 + i * 37 % 90, 10.0), (320 + i * 53 % 140, 8.0) })
            {
                var bar = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
                bar.SetResourceReference(Border.BackgroundProperty, "ButtonFillBrush");
                row.Children.Add(bar);
            }
            stack.Children.Add(row);
        }
        return HomeCard(stack);
    }

    /// <summary>Erro dentro da página: o que falhou, o motivo e a ação para tentar de novo.</summary>
    private static Border ErrorState(string title, string reason, Action? retry = null)
    {
        Button[] actions = Array.Empty<Button>();
        if (retry != null) { var again = IconButton(Glyphs.Refresh, "Tentar de novo"); again.Click += (_, _) => retry(); actions = new[] { again }; }
        var card = HomeCard(BenchRow(Glyphs.Error, title, reason, actions));
        if (((Grid)card.Child).Children[0] is TextBlock icon) icon.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(8), AppearanceService.Space(20), AppearanceService.Space(8));
        return card;
    }

    // ================= Movimento =================
    /// <summary>Entrada curta (aparece e desliza alguns pixels), uma vez, só com a janela na tela e animações ligadas.</summary>
    private void RiseIn(FrameworkElement element, double from = 8, int delay = 0)
    {
        if (!IsLoaded || !IsVisible || !AppearanceService.AnimationsEnabled) return;
        var begin = TimeSpan.FromMilliseconds(delay);
        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { BeginTime = begin, EasingFunction = Motion.Ease, FillBehavior = FillBehavior.Stop });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(280)) { BeginTime = begin, EasingFunction = Motion.Ease, FillBehavior = FillBehavior.Stop });
    }
}
