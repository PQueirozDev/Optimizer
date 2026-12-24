using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PQueirozOptimizer.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Peças comuns do Início e do Meu PC (card, título de faixa, cabeçalho, atividade recente e armazenamento) e os
/// formatadores de nomes e tamanhos. Tudo vem de leituras reais; sem sensor, a tela diz "Indisponível".
/// </summary>
public partial class MainWindow
{
    /// <summary>Atualizações ao vivo dos cards na tela (uma leitura por segundo do monitor).</summary>
    private readonly List<Action<HardwareSample>> _homeLive = new();
    private FrameworkElement? _homeRoot;

    private static string Tr(string text) => Translator.Tr(text);

    /// <summary>Superfície dos cards da grade: a mesma do Surface (raio e borda do design system), sem a margem inferior.</summary>
    private static Border HomeCard(UIElement content, string background = "CardBgBrush")
    {
        var card = new Border { Child = content, Padding = new Thickness(AppearanceService.Space(20)), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        card.SetResourceReference(Border.BackgroundProperty, background);
        card.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        return card;
    }

    /// <summary>
    /// Card clicável: a borda ganha um degrau ao passar o mouse, sem mexer o conteúdo. Também é alcançável
    /// pelo Tab e abre com Enter ou Espaço, com o mesmo realce de borda como indicação de foco.
    /// </summary>
    private static void MakeClickable(Border card, Action click, string? tooltip = null)
    {
        card.Cursor = Cursors.Hand;
        card.Focusable = true;
        card.FocusVisualStyle = null;
        System.Windows.Automation.AutomationProperties.SetName(card, tooltip ?? "");
        if (tooltip != null) card.ToolTip = tooltip;
        void Hover(bool on)
        {
            // Foco pelo teclado com o destaque sólido (3:1 em todos os temas); o hover do mouse fica mais suave
            card.SetResourceReference(Border.BorderBrushProperty, !on ? "CardBorderBrush" : card.IsKeyboardFocused ? "AccentBrush" : "BorderHoverBrush");
        }
        card.MouseEnter += (_, _) => Hover(true);
        card.MouseLeave += (_, _) => { if (!card.IsKeyboardFocused) Hover(false); };
        card.GotKeyboardFocus += (_, _) => Hover(true);
        // Sem foco: volta ao hover suave se o mouse ainda está em cima, senão à borda normal
        card.LostKeyboardFocus += (_, _) => Hover(card.IsMouseOver);
        card.MouseLeftButtonUp += (_, e) => { if (!e.Handled) click(); };
        card.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; click(); } };
    }

    /// <summary>
    /// Título de uma faixa (14, forte, sem maiúsculas), com um ponto verde
    /// opcional de "ao vivo" e uma ação à direita.
    /// </summary>
    private FrameworkElement HomeBandTitle(string title, bool live = false, FrameworkElement? right = null)
    {
        var dock = new DockPanel { Margin = new Thickness(2, AppearanceService.Space(6), 2, AppearanceService.Space(10)) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var t = new TextBlock { Text = Tr(title), FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        row.Children.Add(t);
        if (live)
        {
            var dot = StatusDot("Success", 6); dot.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(dot);
            var l = new TextBlock { Text = Tr("ao vivo"), FontSize = 12, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            l.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            row.Children.Add(l);
        }
        dock.Children.Add(row);
        return dock;
    }

    /// <summary>Botão redondo só com ícone (ações discretas do cabeçalho).</summary>
    private Button RoundIcon(string glyph, string tooltip, Action click)
    {
        var button = new Button { Content = GlyphIcon(glyph, 13, "TextBrush"), ToolTip = Tr(tooltip), Margin = new Thickness(8, 0, 0, 0) };
        button.SetResourceReference(StyleProperty, "RoundIconButton");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Cabeçalho dos cards: rótulo discreto e título; à direita um botão ou selo opcional.</summary>
    private DockPanel CardHeader(string glyph, string label, string title, FrameworkElement? right = null, bool titleIsData = true)
    {
        var dock = new DockPanel();
        if (right != null) { DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var texts = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var l = new TextBlock { Text = label, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var t = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = title, Margin = new Thickness(0, 2, 0, 0) };
        if (titleIsData) t.Tag = Translator.SystemDataTag;
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        if (label.Length > 0) texts.Children.Add(l);
        texts.Children.Add(t);
        dock.Children.Add(texts);
        return dock;
    }

    private static string Percent(double value) => value.ToString("0.0", CultureInfo.CurrentCulture) + "%";
    private static string Gb(double value) => value.ToString(value >= 100 ? "0" : "0.0", CultureInfo.CurrentCulture) + " GB";
    private static string FormatSize(double gb) => gb >= 1000 ? (gb / 1024).ToString("0.##", CultureInfo.CurrentCulture) + " TB" : Gb(gb);

    private static string FirstGpu(string graphics)
    {
        var names = graphics.Split(new[] { ", ", " | ", ";" }, StringSplitOptions.RemoveEmptyEntries).Select(g => g.Trim())
            .Where(g => !g.Contains("Basic", StringComparison.OrdinalIgnoreCase) && !g.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList();
        var name = names.Count == 0 ? graphics : names.OrderByDescending(GpuRank).First();
        return Regex.Replace(Regex.Replace(name, @"\((R|TM|tm|r)\)", ""), @"\s{2,}", " ").Trim();
    }

    /// <summary>
    /// Placa principal num PC com duas (notebook híbrido): a dedicada vem antes da integrada. A NVIDIA vem primeiro
    /// porque é dela que a NVML lê temperatura e memória, então o card nunca mistura dados de placas diferentes.
    /// </summary>
    internal static int GpuRank(string name) =>
        name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ? 3
        : Regex.IsMatch(name, @"Radeon\s*(\(TM\)\s*)?(RX|Pro)|\bArc\b", RegexOptions.IgnoreCase) ? 2
        : name.Contains("Intel", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(name, @"Radeon\s*(\(TM\)\s*)?Graphics", RegexOptions.IgnoreCase) ? 0
        : 1;

    /// <summary>Nome do processador sem marcas registradas, frequência e o "with Radeon Graphics" dos APUs.</summary>
    private static string ShortCpuName(string name) => Regex.Replace(CleanCpuName(name), @"\s+(with|w/)\s+Radeon.*$", "", RegexOptions.IgnoreCase).Trim();

    /// <summary>Saudação pela hora do dia.</summary>
    private static string Greeting() => DateTime.Now.Hour switch { >= 5 and < 12 => "Bom dia", >= 12 and < 18 => "Boa tarde", _ => "Boa noite" };

    // ================= Atividade recente =================
    private Border RecentActivity()
    {
        var stack = new StackPanel();
        var all = GhostButton("Ver histórico");
        all.Padding = new Thickness(8, 6, 8, 6);
        all.Click += (_, _) => NavigateTo("history");
        stack.Children.Add(HomeCardTitle("Atividade recente", all));
        var lines = _activity.TakeLast(3).Reverse().ToList();
        foreach (var line in lines)
        {
            var m = Regex.Match(line, @"^\[(?:\d{4}-\d{2}-\d{2} )?(\d{2}:\d{2})(?::\d{2})?\]\s*\[(\w+)\]\s*(.+)$");
            var row = new DockPanel { Margin = new Thickness(0, AppearanceService.Space(6), 0, AppearanceService.Space(6)), ToolTip = line };
            var time = HomeText(m.Success ? m.Groups[1].Value : "", 12, "MutedBrush", mono: true); time.Width = 52; time.Margin = new Thickness(0, 1, 0, 0);
            DockPanel.SetDock(time, Dock.Left); row.Children.Add(time);
            // Só falha e aviso têm cor; o resto é registro de rotina
            var tone = (m.Success ? m.Groups[2].Value : "") switch { "ERROR" => "DangerBrush", "WARN" => "WarningBrush", _ => "TextSecondaryBrush" };
            row.Children.Add(HomeText(m.Success ? Translator.LogText(m.Groups[3].Value.Trim()) : line, 13, tone, wrap: true));
            stack.Children.Add(row);
        }
        if (lines.Count == 0) stack.Children.Add(Text("Suas próximas execuções aparecerão aqui.", 13, "MutedBrush", wrap: true));
        return HomeCard(stack);
    }

    // ================= Armazenamento (Meu PC) =================
    private Border StorageCard(IReadOnlyList<DriveStat> drives)
    {
        var stack = new StackPanel();
        stack.Children.Add(HomeCardTitle("Armazenamento"));
        // As unidades com menos espaço vêm primeiro
        foreach (var d in drives.OrderBy(d => d.FreePercent >= 20).ThenBy(d => d.Name))
        {
            var tone = d.FreePercent >= 20 ? "AccentBrush" : d.FreePercent >= 10 ? "WarningBrush" : "DangerBrush";
            var detail = string.Join(" · ", new[] { d.Label, d.MediaType }.Where(v => !string.IsNullOrWhiteSpace(v)));
            stack.Children.Add(HomeDriveRow(d.Name, detail, $"{FormatSize(d.FreeGb)} {Tr("livres de")} {FormatSize(d.TotalGb)}", d.UsedPercent, tone));
        }
        var worst = drives.OrderBy(d => d.FreePercent).FirstOrDefault();
        var (statusTone, statusText) = worst is null ? ("Muted", Tr("Sem unidades fixas para mostrar"))
            : worst.FreePercent < 10 ? ("Danger", string.Format(Tr("Pouco espaço em {0}"), worst.Name))
            : worst.FreePercent < 20 ? ("Warning", string.Format(Tr("Espaço ficando curto em {0}"), worst.Name))
            : ("Success", Tr("Espaço suficiente em todas as unidades"));
        var status = new DockPanel { Margin = new Thickness(0, AppearanceService.Space(8), 0, 0) };
        var dot = StatusDot(statusTone); DockPanel.SetDock(dot, Dock.Left); status.Children.Add(dot);
        var text = HomeText(statusText, 13, "TextSecondaryBrush", wrap: true); text.Margin = new Thickness(9, 0, 0, 0);
        status.Children.Add(text);
        stack.Children.Add(status);
        return HomeCard(stack);
    }
}
