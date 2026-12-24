using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Barra superior: sino de alertas (os mesmos avisos reais do Início: restauração pendente do Modo Jogo, disco
/// cheio, atualização, Modo Jogo ativo) e as ações de cada página no cabeçalho.
/// </summary>
public partial class MainWindow
{
    /// <summary>Atualiza o ponto do sino com os alertas da leitura mais recente: vermelho se houver algo grave, amarelo se for só aviso.</summary>
    private void RefreshAlertsDot()
    {
        var alerts = _snapshot is { } snapshot ? CommandAlerts(snapshot).Where(a => a.Tone is "Danger" or "Warning").ToList() : new();
        AlertsDot.Visibility = alerts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AlertsDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, alerts.Any(a => a.Tone == "Danger") ? "DangerBrush" : "WarningBrush");
        var name = alerts.Count switch { 0 => Translator.Tr("Alertas"), 1 => Translator.Tr("1 alerta"), _ => string.Format(Translator.Tr("{0} alertas"), alerts.Count) };
        AlertsButton.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(AlertsButton, name);
    }

    private int _alertsRequest;

    private async void AlertsButton_Click(object sender, RoutedEventArgs e)
    {
        if (NavPopupJustDismissed(AlertsButton)) return;
        var request = ++_alertsRequest;
        ShowAlertRows(AlertsLoading());
        OpenNavPopup(AlertsPopup, AlertsButton, () => AlertsList.Children.OfType<Button>().FirstOrDefault());
        SystemSnapshot snapshot;
        try { snapshot = await ReadSnapshotAsync(); }
        catch (Exception ex)
        {
            _log.Write("WARN", "Alertas: leitura do sistema falhou: " + ex.Message);
            if (request == _alertsRequest) ShowAlertRows(AlertRow(Glyphs.Warning, "Não foi possível ler o sistema agora.", "Warning", null));
            return;
        }
        RefreshAlertsDot();
        // Fechado e aberto de novo durante a leitura: só o último pedido escreve na lista
        if (request != _alertsRequest) return;
        var alerts = CommandAlerts(snapshot);
        ShowAlertRows(alerts.Count == 0
            ? new[] { AlertRow(Glyphs.CheckCircle, "Nenhum alerta. Tudo certo por aqui.", "Success", null) }
            : alerts.Select(a => AlertRow(a.Tone switch { "Danger" => Glyphs.Error, "Warning" => Glyphs.Warning, _ => Glyphs.Info }, a.Text, a.Tone, a.Page)).ToArray());
        // Aberto pelo teclado: o foco entra na lista quando ela chega
        if (AlertsPopup.IsOpen && LastInputWasKeyboard) AlertsList.Children.OfType<Button>().FirstOrDefault()?.Focus();
    }

    private void ShowAlertRows(params FrameworkElement[] rows)
    {
        AlertsList.Children.Clear();
        var head = Text("Alertas", 14, "TextBrush", FontWeights.SemiBold);
        head.Margin = new Thickness(10, 6, 10, 8);
        AlertsList.Children.Add(head);
        foreach (var row in rows) AlertsList.Children.Add(row);
    }

    private static StackPanel AlertsLoading()
    {
        var panel = new StackPanel { Margin = new Thickness(10, 2, 10, 12) };
        panel.Children.Add(Text("Lendo o sistema...", 13, "MutedBrush"));
        panel.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 8, Margin = new Thickness(0, 10, 0, 0) });
        return panel;
    }

    /// <summary>Alerta que leva a uma página é um botão (Tab, setas e Enter); os demais são só texto.</summary>
    private FrameworkElement AlertRow(string glyph, string text, string tone, string? page)
    {
        var row = new DockPanel();
        var icon = GlyphIcon(glyph, 18, tone == "Info" ? "TextSecondaryBrush" : tone + "Brush");
        icon.Width = 20; icon.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        if (page != null) { var arrow = GlyphIcon(Glyphs.ChevronRight, 14, "MutedBrush"); DockPanel.SetDock(arrow, Dock.Right); row.Children.Add(arrow); }
        var label = Text(Translator.Tr(text), 13, "TextBrush", wrap: true);
        label.Margin = new Thickness(12, 0, 12, 0); label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        if (page is null) { row.Margin = new Thickness(10, 8, 0, 10); return row; }
        var item = new Button { Content = row, MinHeight = 40, Padding = new Thickness(10, 8, 6, 8), Margin = new Thickness(0, 1, 0, 1), HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        item.SetResourceReference(StyleProperty, "GhostButton");
        System.Windows.Automation.AutomationProperties.SetName(item, label.Text);
        item.Click += (_, _) => { AlertsPopup.IsOpen = false; NavigateTo(page); };
        return item;
    }

    /// <summary>Botão das ações da página no cabeçalho (ex.: Atualizar no Início).</summary>
    private Button AddPageAction(string glyph, string text, Action click, bool primary = false)
    {
        var button = IconButton(glyph, text, primary);
        button.Margin = new Thickness(8, 0, 0, 0);
        button.Click += (_, _) => click();
        PageActions.Children.Add(button);
        return button;
    }
}
