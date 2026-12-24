using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Saúde do hardware: erros de hardware, S.M.A.R.T. dos discos, bateria e o relatório do PC.</summary>
public partial class MainWindow
{
    private static string L(string pt, string en) => Translator.IsEnglish ? en : pt;

    private void ShowHardwareHealth()
    {
        PageTitle.Text = "Saúde do hardware";
        PageBadge.Visibility = Visibility.Collapsed;
        PageActions.Children.Clear();
        PageActions.Children.Add(RoundIcon(Glyphs.Refresh, "Ler de novo", () => NavigateTo("health")));
        var report = IconButton(Glyphs.Document, L("Exportar relatório", "Export report"));
        report.Margin = new Thickness(8, 0, 0, 0);
        report.Click += async (_, _) => await ExportReportAsync();
        PageActions.Children.Add(report);

        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        root.Children.Add(LoadingRows(L("Lendo o S.M.A.R.T. dos discos, a bateria e o log do sistema…", "Reading the disks' S.M.A.R.T., the battery and the system log…"), 4));
        _ = Task.Run(() => (Errors: HardwareHealthService.ErrorsSince(DateTime.Now.AddDays(-30)), Disks: HardwareHealthService.ReadDisks(), Batteries: HardwareHealthService.ReadBatteries())).ContinueWith(t =>
        {
            // A página pode ter sido trocada durante a leitura
            if (!ContentHost.Children.Contains(root)) return;
            root.Children.Clear();
            if (!t.IsCompletedSuccessfully)
            {
                root.Children.Add(ErrorState(L("Não foi possível ler o hardware", "Could not read the hardware"), t.Exception?.InnerException?.Message ?? "", () => NavigateTo("health")));
                return;
            }
            RenderHardwareHealth(root, t.Result.Errors, t.Result.Disks, t.Result.Batteries);
            AnimatePageIn();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>O veredito primeiro; depois uma lista só, com o que tem problema no topo e aberto e o normal recolhido.</summary>
    private void RenderHardwareHealth(StackPanel root, HardwareErrors errors, List<HealthCard> disks, List<HealthCard> batteries)
    {
        var parts = new List<(HealthVerdict Verdict, Func<bool, UIElement> Row)> { (ErrorsVerdict(errors), open => HardwareErrorsRow(errors, 30, open)) };
        parts.AddRange(disks.Select(d => (d.Verdict, (Func<bool, UIElement>)(open => HealthRow(d, Glyphs.Drive, open)))));
        parts.AddRange(batteries.Select(b => (b.Verdict, (Func<bool, UIElement>)(open => HealthRow(b, Glyphs.Battery, open)))));

        var critical = parts.Count(p => p.Verdict == HealthVerdict.Critical);
        var warning = parts.Count(p => p.Verdict == HealthVerdict.Warning);
        var unknown = parts.Count(p => p.Verdict == HealthVerdict.Unknown);
        var problems = critical + warning;
        var title = problems == 0
            ? unknown == parts.Count ? L("O hardware não informou dados de saúde", "The hardware reported no health data") : L("Nenhum problema no hardware", "No hardware problems")
            : problems == 1 ? L("1 componente pede atenção", "1 component needs attention") : L($"{problems} componentes pedem atenção", $"{problems} components need attention");
        var text = critical > 0 ? L("Comece pelo item crítico: ele aparece aberto no topo da lista, com o motivo e o que fazer.", "Start with the critical item: it is open at the top of the list, with the reason and what to do.")
            : warning > 0 ? L("Os itens com aviso estão abertos no topo da lista, com o motivo.", "Items with a warning are open at the top of the list, with the reason.")
            : L("Discos, bateria e log do Windows não mostram falhas nas leituras disponíveis.", "Disks, battery and the Windows log show no failures in the available readings.");
        if (unknown > 0 && unknown < parts.Count) text += " " + (unknown == 1 ? L("1 item não informou dados.", "1 item reported no data.") : L($"{unknown} itens não informaram dados.", $"{unknown} items reported no data."));
        var mark = GlyphIcon(critical > 0 ? Glyphs.Error : warning > 0 ? Glyphs.Warning : unknown == parts.Count ? Glyphs.Question : Glyphs.CheckCircle, 40,
            critical > 0 ? "DangerBrush" : warning > 0 ? "WarningBrush" : unknown == parts.Count ? "MutedBrush" : "SuccessBrush");
        root.Children.Add(Lead(title, text, mark));
        root.Children.Add(GroupTitle(L("Componentes", "Components")));
        ((FrameworkElement)root.Children[^1]).Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(10));
        var order = new[] { HealthVerdict.Critical, HealthVerdict.Warning, HealthVerdict.Good, HealthVerdict.Unknown };
        root.Children.Add(RowList(parts.OrderBy(p => Array.IndexOf(order, p.Verdict)).Select(p => p.Row(p.Verdict is HealthVerdict.Critical or HealthVerdict.Warning))));
    }

    private static HealthVerdict ErrorsVerdict(HardwareErrors errors) => errors.Error != null ? HealthVerdict.Unknown : errors.Whea > 0 ? HealthVerdict.Critical : errors.GpuResets > 0 ? HealthVerdict.Warning : HealthVerdict.Good;

    private Border LoadingCard(string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 80, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
        var label = Label(text, 12.5, true); label.Margin = new Thickness(0); row.Children.Add(label);
        return Surface(row);
    }

    /// <summary>
    /// Linha que abre e fecha: o resumo fica sempre à vista e o detalhe aparece embaixo. O clique vale na linha toda; pelo
    /// teclado, a seta à direita recebe o foco.
    /// </summary>
    private static StackPanel HealthExpander(string? glyph, string title, string detail, UIElement body, bool open, string openTip, string closeTip, params FrameworkElement[] right)
    {
        var block = new StackPanel();
        var host = new Border { Child = body, Padding = new Thickness(glyph is null ? 0 : 34, 0, 0, AppearanceService.Space(16)) };
        var toggle = QuietIcon(Glyphs.ChevronDown, openTip);
        void Show(bool visible)
        {
            host.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)toggle.Content).Text = visible ? Glyphs.ChevronUp : Glyphs.ChevronDown;
            toggle.ToolTip = visible ? closeTip : openTip;
            System.Windows.Automation.AutomationProperties.SetName(toggle, title + ": " + (visible ? closeTip : openTip));
        }
        toggle.Click += (_, _) => Show(host.Visibility != Visibility.Visible);
        var row = HomeAsData(BenchRow(glyph, title, detail, right.Append(toggle).ToArray()));
        row.Cursor = System.Windows.Input.Cursors.Hand;
        // O botão trata o próprio clique; aqui chega só o clique no resto da linha
        row.MouseLeftButtonUp += (_, e) => { if (!e.Handled) Show(host.Visibility != Visibility.Visible); };
        block.Children.Add(row); block.Children.Add(host);
        Show(open);
        return block;
    }

    /// <summary>Estado de um item, em texto: cor só quando foge do normal.</summary>
    private static TextBlock VerdictLabel(HealthVerdict verdict) => HomeText(SystemReportService.VerdictText(verdict), 13, verdict switch
    {
        HealthVerdict.Critical => "DangerBrush", HealthVerdict.Warning => "WarningBrush", HealthVerdict.Good => "TextSecondaryBrush", _ => "MutedBrush",
    }, FontWeights.Medium);

    /// <summary>Leituras em colunas de rótulo e valor, sem caixa em volta.</summary>
    private static Controls.QrzGrid HealthMetrics(IEnumerable<(string Key, string Value)> metrics)
    {
        var grid = new Controls.QrzGrid { MinColumnWidth = 170, MaxColumns = 4, ColumnGap = 16, RowGap = 12, Margin = new Thickness(0, AppearanceService.Space(12), 0, 0) };
        foreach (var (key, value) in metrics)
        {
            var cell = new StackPanel();
            cell.Children.Add(HomeText(key, 12, "MutedBrush", wrap: true));
            var number = HomeText(value, 13, wrap: true, mono: true); number.Margin = new Thickness(0, 2, 0, 0);
            cell.Children.Add(number);
            grid.Children.Add(cell);
        }
        return grid;
    }

    /// <summary>Erros WHEA e reinícios do driver de vídeo em um período: zero é o esperado num PC estável.</summary>
    private UIElement HardwareErrorsRow(HardwareErrors errors, int days, bool open)
    {
        var total = errors.Whea + errors.GpuResets;
        var body = new StackPanel();
        body.Children.Add(HomeText(errors.Error ?? (total == 0
            ? L("O Windows não registrou erros de CPU, memória ou PCIe (WHEA) nem reinícios do driver de vídeo. É o esperado num PC estável, inclusive depois de overclock ou undervolt.",
                "Windows logged no CPU, memory or PCIe errors (WHEA) and no graphics driver resets. That's what a stable PC looks like, including after an overclock or undervolt.")
            : L("Erros WHEA e reinícios do driver de vídeo indicam instabilidade mesmo sem tela azul: overclock, undervolt ou XMP/EXPO agressivos, temperatura alta ou fonte no limite. Volte o último ajuste e rode o Stress test de novo.",
                "WHEA errors and graphics driver resets point to instability even without a blue screen: aggressive overclock, undervolt or XMP/EXPO, high temperature or a PSU at its limit. Undo the last change and run the Stress test again.")), 13, "TextSecondaryBrush", wrap: true));
        if (errors.Error is null)
        {
            var metrics = new List<(string, string)>
            {
                (L("Erros WHEA (CPU, memória, PCIe)", "WHEA errors (CPU, memory, PCIe)"), errors.Whea.ToString()),
                (L("Reinícios do driver de vídeo", "Graphics driver resets"), errors.GpuResets.ToString()),
            };
            if (errors.Last is { } last) metrics.Add((L("Último registro", "Last entry"), last));
            body.Children.Add(HealthMetrics(metrics));
        }
        var events = IconButton(Glyphs.Document, L("Abrir o Visualizador de Eventos", "Open Event Viewer"));
        events.HorizontalAlignment = HorizontalAlignment.Left; events.Margin = new Thickness(0, AppearanceService.Space(14), 0, 0);
        events.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SystemTools.Resolve("eventvwr.exe")) { UseShellExecute = false }); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.FileNotFoundException) { ShowToast(L("Visualizador de Eventos", "Event Viewer"), ex.Message, "Danger"); } };
        body.Children.Add(events);
        var summary = errors.Error != null ? L("O log do sistema não pôde ser lido", "The system log could not be read")
            : total == 0 ? L($"Nenhum erro de hardware em {days} dias", $"No hardware errors in {days} days")
            : L($"{total} registro(s) em {days} dias", $"{total} entr(ies) in {days} days");
        return HealthExpander(Glyphs.Shield, L("Estabilidade", "Stability"), summary, body, open, L("Ver detalhes", "Show details"), L("Ocultar detalhes", "Hide details"), VerdictLabel(ErrorsVerdict(errors)));
    }

    /// <summary>Disco ou bateria: nome, resumo e veredito na linha; motivos e leituras no detalhe.</summary>
    private static UIElement HealthRow(HealthCard card, string glyph, bool open)
    {
        var body = new StackPanel();
        body.Children.Add(HomeText(string.Join(" ", card.Reasons), 13, "TextSecondaryBrush", wrap: true));
        if (card.Metrics.Count > 0) body.Children.Add(HealthMetrics(card.Metrics));
        // Com problema, o motivo já aparece na linha; a leitura mais útil fica ao lado do veredito
        var right = new List<FrameworkElement>();
        var quick = card.Metrics.FirstOrDefault(m => m.Key == L("Temperatura", "Temperature") || m.Key == L("Carga atual", "Current charge"));
        if (quick.Value is { Length: > 0 } reading) right.Add(HomeText(reading, 13, "MutedBrush", mono: true));
        right.Add(VerdictLabel(card.Verdict));
        return HealthExpander(glyph, card.Title, card.Meta, body, open, L("Ver detalhes", "Show details"), L("Ocultar detalhes", "Hide details"), right.ToArray());
    }

    private async Task ExportReportAsync()
    {
        OperationStatus.Text = L("Montando o relatório do PC…", "Building the PC report…");
        try
        {
            var path = await Task.Run(() => SystemReportService.Save(AppVersion));
            OperationStatus.Text = L("Relatório salvo em ", "Report saved to ") + path;
            ShowToast(L("Relatório do PC", "PC report"), L("Salvo em Documentos\\Qrztweaks.", "Saved to Documents\\Qrztweaks."));
            // Abre pelo Explorer: o navegador sobe com as permissões normais do usuário, não como administrador
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{path}\"") { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            ShowToast(L("Relatório do PC", "PC report"), ex.Message, "Danger");
        }
    }
}
