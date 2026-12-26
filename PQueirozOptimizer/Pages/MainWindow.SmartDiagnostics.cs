using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Diagnóstico inteligente (fase 8): gargalos, memória, temperatura, disco, processos, energia e drivers, com evidência.</summary>
public partial class MainWindow
{
    private DiagnosticsEngine.Report? _lastDiagnosis;

    /// <summary>Abre a página de diagnóstico: a explicação com o botão principal e, embaixo, o resultado.</summary>
    private void AddSmartDiagnostics(StackPanel root)
    {
        var run = IconButton(Glyphs.Diagnostic, "Analisar desempenho", primary: true);
        root.Children.Add(Lead("Diagnóstico inteligente",
            "Analisa o último teste do Laboratório de desempenho, o monitor ao vivo, discos, processos, energia e drivers. Cada conclusão mostra a evidência e o grau de confiança; sem dados suficientes, nada é afirmado.",
            null, run));
        var results = new StackPanel();
        root.Children.Add(results);
        if (_lastDiagnosis is { } last) RenderDiagnosis(results, last);
        run.Click += async (_, _) =>
        {
            SetBusy(run, true);
            results.Children.Clear();
            var loading = LoadingRows("Coletando dados (alguns segundos)...", 3);
            loading.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
            results.Children.Add(loading);
            // O monitor ao vivo precisa estar rodando para haver histórico de uso
            HardwareMonitorService.Shared.Sampled += KeepMonitorAlive;
            try
            {
                var snapshot = await ReadSnapshotAsync();
                // Só um teste recente e gravado neste PC: um teste antigo ou importado não descreve o PC de hoje
                var recent = await Task.Run(() => PerfLabStore.Default.List().FirstOrDefault(r => r.Source != "CSV importado" && (DateTime.Now - r.StartedAt).TotalDays <= DiagnosticsEngine.CaptureMaxAgeDays));
                var inputs = await DiagnosticsCollector.CollectAsync(snapshot, _smartReading?.Machine, recent);
                _lastDiagnosis = DiagnosticsEngine.Run(inputs);
                _log.Write("INFO", $"Diagnóstico inteligente: {_lastDiagnosis.Findings.Count} achado(s)");
                results.Children.Clear();
                RenderDiagnosis(results, _lastDiagnosis);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                results.Children.Clear();
                var error = ErrorState("Não foi possível concluir o diagnóstico", ex.Message);
                error.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
                results.Children.Add(error);
            }
            finally { HardwareMonitorService.Shared.Sampled -= KeepMonitorAlive; SetBusy(run, false); }
        };
    }

    /// <summary>Conclusões da mais grave para a mais leve, numa lista só; no fim, o que não pôde ser avaliado.</summary>
    private void RenderDiagnosis(StackPanel host, DiagnosticsEngine.Report report)
    {
        var findings = report.Findings.Count == 0
            ? new List<UIElement> { BenchRow(Glyphs.CheckCircle, "Nenhum problema encontrado", "Com os dados disponíveis, nada indica gargalo ou problema. Veja abaixo o que não pôde ser avaliado.") }
            : report.Findings.OrderByDescending(d => d.Severity).Select(d => (UIElement)DiagnosisRow(d)).ToList();
        var list = RowList(findings);
        list.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        host.Children.Add(list);
        if (report.MissingData.Count == 0) return;

        Button? go = null;
        if (report.MissingData.Any(m => m.Contains("Laboratório de desempenho", StringComparison.Ordinal)))
        {
            go = IconButton(Glyphs.Speed, "Abrir o Laboratório de desempenho");
            go.Margin = new Thickness(12, 0, 0, 0);
            go.Click += (_, _) => NavigateTo("perflab");
        }
        var head = GroupTitle("Não avaliado por falta de dados", null, go);
        head.Margin = new Thickness(0, AppearanceService.Space(20), 0, AppearanceService.Space(8));
        host.Children.Add(head);
        foreach (var missing in report.MissingData)
        {
            var line = Text(missing, 13, "MutedBrush", wrap: true);
            line.Margin = new Thickness(0, 0, 0, 6);
            host.Children.Add(line);
        }
    }

    /// <summary>
    /// Uma conclusão: gravidade e confiança em texto, a evidência ao lado do que fazer, e os riscos sempre à vista. Causas
    /// possíveis e como confirmar ficam a um clique.
    /// </summary>
    private StackPanel DiagnosisRow(Diagnosis d)
    {
        var tone = d.Severity switch { DiagnosisSeverity.Critical => "Danger", DiagnosisSeverity.Warning => "Warning", _ => "Muted" };
        var severity = Tr(d.Severity switch { DiagnosisSeverity.Critical => "Crítico", DiagnosisSeverity.Warning => "Atenção", _ => "Informativo" });
        var confidence = Tr("Confiança " + d.Confidence switch { DiagnosisConfidence.High => "alta", DiagnosisConfidence.Medium => "média", _ => "baixa" });
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, AppearanceService.Space(16)) };
        var row = BenchRow(d.Severity == DiagnosisSeverity.Info ? Glyphs.Info : Glyphs.Warning, d.Title, null,
            HomeText(confidence, 12, "MutedBrush"), HomeText(severity, 13, tone + "Brush", FontWeights.Medium));
        if (row.Children[0] is TextBlock icon) icon.SetResourceReference(TextBlock.ForegroundProperty, tone + "Brush");
        block.Children.Add(row);

        var body = new StackPanel { Margin = new Thickness(34, 0, 0, 0) };
        block.Children.Add(body);
        StackPanel Section(string title, IEnumerable<string> lines)
        {
            var section = new StackPanel();
            section.Children.Add(Text(title, 12, "MutedBrush"));
            foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                var text = Text(line, 13, "TextSecondaryBrush", wrap: true); text.Margin = new Thickness(0, 4, 0, 0);
                section.Children.Add(text);
            }
            return section;
        }
        Controls.QrzGrid Pair(params StackPanel[] sections)
        {
            var grid = new Controls.QrzGrid { MinColumnWidth = 260, MaxColumns = 2, ColumnGap = 32, RowGap = 12 };
            foreach (var section in sections) grid.Children.Add(section);
            return grid;
        }
        body.Children.Add(Pair(Section("Evidências", d.Evidence), Section("Recomendações", d.Recommendations)));
        var risks = Section("Riscos", new[] { d.Risks }); risks.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(risks);
        var more = Pair(Section("Possíveis causas", d.Causes), Section("Como confirmar", new[] { d.HowToConfirm }));
        more.Margin = new Thickness(0, 12, 0, 0); more.Visibility = Visibility.Collapsed;
        body.Children.Add(more);

        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        if (d.RelatedPage is { } page && page != "dashboard")
        {
            var go = new Button { Content = "Abrir " + PageTitles.GetValueOrDefault(page, page), Margin = new Thickness(0, 0, 8, 0) };
            go.Click += (_, _) => NavigateTo(page);
            actions.Children.Add(go);
        }
        if (d.Id == "memory.pagefile-off")
        {
            var options = new Button { Content = "Abrir Opções de Desempenho", Margin = new Thickness(0, 0, 8, 0) };
            options.Click += (_, _) => OpenPerformanceOptions();
            actions.Children.Add(options);
        }
        var toggleText = new TextBlock { Text = Tr("Ver causas e como confirmar"), Tag = Translator.SystemDataTag };
        var toggle = new Button { Content = toggleText };
        toggle.SetResourceReference(StyleProperty, "GhostButton");
        toggle.Margin = new Thickness(0);
        toggle.Click += (_, _) =>
        {
            var open = more.Visibility != Visibility.Visible;
            more.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            toggleText.Text = Tr(open ? "Ocultar causas e como confirmar" : "Ver causas e como confirmar");
        };
        actions.Children.Add(toggle);
        body.Children.Add(actions);
        return block;
    }
}
