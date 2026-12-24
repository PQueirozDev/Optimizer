using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Janela de atualização dentro do app: versão atual → nova, novidades da release, progresso do download
/// com as etapas (baixar, verificar, instalar) e os botões Atualizar agora / Depois.
/// </summary>
public partial class MainWindow
{
    private ProgressBar? _updateProgress;
    private TextBlock? _updateStatus;
    private Button? _updateNow, _updateLater;
    private IInputElement? _updateReturnFocus;

    private void ShowUpdateDialog(UpdateInfo info)
    {
        if (UpdateLayer.Visibility == Visibility.Visible) return;
        var auto = UpdateService.CanAutoInstall(info);
        _updateReturnFocus = Keyboard.FocusedElement;
        UpdateLayer.Children.Clear();
        var shade = new Border { Background = Brushes.Black, Opacity = 0.72 };
        shade.MouseLeftButtonDown += (_, _) => { if (!_installingUpdate) CloseUpdateDialog(); };
        UpdateLayer.Children.Add(shade);

        // Cabeçalho e botões fixos; só as novidades rolam quando a janela é baixa
        var body = new Grid();
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            body.RowDefinitions.Add(new RowDefinition { Height = height });

        // Título e as duas versões: a atual menor e apagada, a nova grande
        var head = new StackPanel();
        head.Children.Add(Text("Uma atualização está pronta", 20, "TextBrush", FontWeights.SemiBold, wrap: true));
        var versions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 20, 0, 0) };
        var (from, _) = Reading("Versão atual", info.CurrentVersion.TrimStart('v'), null, 20, "MutedBrush");
        var arrow = GlyphIcon(Glyphs.ArrowRight, 20, "MutedBrush"); arrow.Margin = new Thickness(20, 0, 20, 5);
        var (to, _) = Reading("Nova versão", info.LatestVersion.TrimStart('v'), null, 30);
        from.VerticalAlignment = to.VerticalAlignment = arrow.VerticalAlignment = VerticalAlignment.Bottom;
        from.Margin = new Thickness(0, 0, 0, 4);
        versions.Children.Add(from); versions.Children.Add(arrow); versions.Children.Add(to);
        head.Children.Add(versions);
        body.Children.Add(head);

        // Novidades: um traço da régua por item, sem caixa
        if (info.Notes is { Count: > 0 } notes)
        {
            var news = new DockPanel { Margin = new Thickness(0, 24, 0, 0) };
            var newsTitle = Text("O que há de novo", 14, "TextBrush", FontWeights.SemiBold); newsTitle.Margin = new Thickness(0, 0, 0, 12);
            DockPanel.SetDock(newsTitle, Dock.Top); news.Children.Add(newsTitle);
            var list = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            foreach (var note in notes)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var tick = new Border { Width = 2, Height = 12, Margin = new Thickness(0, 4, 12, 0), VerticalAlignment = VerticalAlignment.Top };
                tick.SetResourceReference(Border.BackgroundProperty, "MutedBrush");
                DockPanel.SetDock(tick, Dock.Left); row.Children.Add(tick);
                var text = Text(note, 13, "TextSecondaryBrush", wrap: true); text.LineHeight = 20;
                row.Children.Add(text);
                list.Children.Add(row);
            }
            news.Children.Add(new ScrollViewer { Content = list, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalAlignment = VerticalAlignment.Top });
            Grid.SetRow(news, 1); body.Children.Add(news);
        }

        var foot = new StackPanel();
        // Progresso (aparece ao atualizar)
        var progressArea = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 20, 0, 0) };
        _updateStatus = Text("Baixando instalador...", 13, "TextSecondaryBrush", wrap: true);
        _updateProgress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8, IsIndeterminate = true, Margin = new Thickness(0, 10, 0, 0) };
        progressArea.Children.Add(_updateStatus); progressArea.Children.Add(_updateProgress);
        foot.Children.Add(progressArea);

        var safety = new DockPanel { Margin = new Thickness(0, 20, 0, 0) };
        var safetyIcon = GlyphIcon(auto ? Glyphs.Shield : Glyphs.OpenInNew, 16, auto ? "SuccessBrush" : "WarningBrush");
        safetyIcon.VerticalAlignment = VerticalAlignment.Top; safetyIcon.Margin = new Thickness(0, 1, 10, 0);
        DockPanel.SetDock(safetyIcon, Dock.Left); safety.Children.Add(safetyIcon);
        safety.Children.Add(Text(auto
            ? "O instalador é verificado por SHA256 e pela assinatura do Qrztweaks antes de rodar, e o app reabre sozinho ao terminar. Suas configurações e backups são mantidos."
            : "Download manual: a página oficial da release abre no navegador e você instala por lá.", 13, "MutedBrush", wrap: true));
        foot.Children.Add(safety);

        var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 24, 0, 0) };
        _updateNow = IconButton(Glyphs.Download, auto ? "Atualizar agora" : "Abrir download", primary: true);
        _updateNow.Margin = new Thickness(8, 0, 0, 0);
        _updateLater = new Button { Content = "Depois", Margin = new Thickness(0) };
        var page = GhostButton("Ver no GitHub", Glyphs.Github);
        page.Margin = new Thickness(-12, 0, 0, 0); // o texto do botão sem fundo alinha com o resto da janela
        page.Click += (_, _) => OpenUrl(info.DownloadUrl);
        DockPanel.SetDock(_updateNow, Dock.Right); DockPanel.SetDock(_updateLater, Dock.Right); DockPanel.SetDock(page, Dock.Left);
        actions.Children.Add(_updateNow); actions.Children.Add(_updateLater); actions.Children.Add(page);
        foot.Children.Add(actions);
        Grid.SetRow(foot, 2); body.Children.Add(foot);
        _updateLater.Click += (_, _) => CloseUpdateDialog();
        var now = _updateNow;
        now.Click += async (_, _) =>
        {
            if (!auto) { OpenUrl(info.DownloadUrl); CloseUpdateDialog(); return; }
            progressArea.Visibility = Visibility.Visible;
            _updateStatus?.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            await InstallUpdateAsync(info, now);
            // Só volta aqui se não deu certo (com sucesso o app fecha para instalar)
            if (!_updateFailed) return;
            _updateStatus?.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            if (now.Content is StackPanel { Children: [TextBlock glyph, TextBlock label] }) { glyph.Text = Glyphs.Refresh; label.Text = "Tentar de novo"; }
            now.Focus(); // desativado durante o download, ele tinha perdido o foco
        };

        var card = new Border { Width = 560, Margin = new Thickness(24), Padding = new Thickness(28, 24, 28, 24), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = body };
        card.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        card.SetResourceReference(Border.BackgroundProperty, "CardElevatedBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        WindowChrome.SetIsHitTestVisibleInChrome(card, true); // em janela baixa o card entra na faixa de arrastar
        UpdateLayer.Children.Add(card);
        UpdateLayer.Visibility = Visibility.Visible;
        UpdateLayer.PreviewKeyDown += UpdateLayerKey;
        now.Focus();
        NavAnnounce(Translator.Tr("Uma atualização está pronta") + ": " + info.LatestVersion, important: true);

        if (AppearanceService.AnimationsEnabled && IsVisible)
        {
            shade.BeginAnimation(OpacityProperty, new DoubleAnimation(0, shade.Opacity, TimeSpan.FromMilliseconds(200)));
            RiseIn(card, 12);
        }
    }

    private void UpdateLayerKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_installingUpdate) { CloseUpdateDialog(); e.Handled = true; }
    }

    private void CloseUpdateDialog()
    {
        UpdateLayer.PreviewKeyDown -= UpdateLayerKey;
        void Hide() { UpdateLayer.Visibility = Visibility.Collapsed; UpdateLayer.Children.Clear(); UpdateLayer.BeginAnimation(OpacityProperty, null); UpdateLayer.Opacity = 1; }
        if (IsActive && _updateReturnFocus is UIElement { IsVisible: true } back) back.Focus();
        _updateReturnFocus = null;
        _updateProgress = null; _updateStatus = null; _updateNow = null; _updateLater = null;
        if (!AppearanceService.AnimationsEnabled || !IsVisible) { Hide(); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => Hide();
        UpdateLayer.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Etapa e progresso do download dentro da janela (e na barra inferior).</summary>
    private void ReportUpdateProgress(string status, double? percent)
    {
        OperationStatus.Text = status;
        // O leitor de telas ouve as etapas, não cada ponto da porcentagem
        if (percent is null or 0d or 100d) NavAnnounce(Translator.Tr(status));
        if (_updateStatus != null) _updateStatus.Text = status;
        if (_updateProgress is null) return;
        _updateProgress.IsIndeterminate = percent is null;
        if (percent is { } p) _updateProgress.Value = p;
        if (_updateLater != null) _updateLater.IsEnabled = !_installingUpdate;
    }
}
