using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.BiosAdvisor;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Assistente de BIOS: detecta o hardware, analisa com o motor de regras e mostra o que conferir/alterar na BIOS.
/// Só leitura: nada aqui grava na BIOS, faz flash ou muda tensões. A lógica fica em BiosAdvisor/; esta página só desenha.
/// </summary>
public partial class MainWindow
{
    private BiosAdvisorService? _advisor;
    private BiosAdvisorService Advisor => _advisor ??= new BiosAdvisorService(_log);
    private AdvisorReport? _advisorReport;

    private string L(LocalizedText text) => text.Get(_loc.IsEnglish);
    private string T(string pt, string en) => _loc.T(pt, en);

    private void ShowBiosAdvisor()
    {
        PageTitle.Text = "Assistente de BIOS"; PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        root.Children.Add(AdvisorHero());

        var detection = Advisor.DetectAsync();
        if (!detection.IsCompleted)
        {
            root.Children.Add(LoadingRows(T("Lendo placa-mãe, BIOS, processador, memória e placa de vídeo pelo Windows. Leva alguns segundos.",
                "Reading motherboard, BIOS, CPU, memory and graphics card from Windows. Takes a few seconds.")));
            _ = RedrawWhenDetectedAsync(detection);
            return;
        }
        if (detection.IsFaulted || detection.IsCanceled)
        {
            root.Children.Add(ErrorState(T("Não foi possível detectar o hardware", "Couldn't detect the hardware"),
                detection.Exception?.GetBaseException().Message ?? T("Detecção cancelada.", "Detection canceled."),
                () => { Advisor.DetectAsync(refresh: true); _biosUpdateCheck = null; ShowBiosAdvisor(); }));
            return;
        }

        var report = _advisorReport = Advisor.Analyze(detection.Result);
        // Avisos primeiro: valem para tudo o que vem abaixo
        if (report.Warnings.Count > 0)
        {
            var warnings = GamesSection(null);
            foreach (var w in report.Warnings) { var n = Notice(L(w), "Warning"); n.Margin = new Thickness(0, 0, 0, 8); warnings.Children.Add(n); }
            root.Children.Add(warnings);
        }
        root.Children.Add(AdvisorHardwareCard(report));
        root.Children.Add(AdvisorPresetTabs(report));
        root.Children.Add(AdvisorScoreCard(report));
        root.Children.Add(AdvisorBiosReadCard(report));
        _ = RefreshAdvisorDatabaseAsync();
        root.Children.Add(AdvisorRecommendations(report));
        root.Children.Add(TwoColumns(AdvisorBiosVersionCard(report), AdvisorMemoryCard(report)));
        root.Children.Add(AdvisorMonitorCard(report));
        root.Children.Add(AdvisorBenchmarkCard(report));
        var disclaimer = Text(T("O Assistente de BIOS fornece recomendações baseadas no hardware detectado. Configurações disponíveis podem variar conforme versão da BIOS. Nada é alterado automaticamente: o app não grava na BIOS, não faz atualização (flash) e não muda tensões.",
            "BIOS Advisor gives recommendations based on the detected hardware. Available settings may vary with the BIOS version. Nothing is changed automatically: the app never writes to the BIOS, never flashes it and never changes voltages."), 13, "MutedBrush", wrap: true);
        disclaimer.Margin = new Thickness(4, 4, 4, 8);
        root.Children.Add(disclaimer);
    }

    private async Task RedrawWhenDetectedAsync(Task<HardwareProfile> detection)
    {
        try { await detection; }
        catch (Exception ex) { _log.Write("ERROR", "Assistente de BIOS: falha na detecção: " + ex.GetBaseException().Message); }
        if (_currentPage == "biosadvisor" && IsLoaded) KeepScroll(ShowBiosAdvisor);
    }

    private Border AdvisorHero()
    {
        var restart = IconButton(Glyphs.Power, T("Reiniciar na BIOS/UEFI", "Restart into BIOS/UEFI"), primary: true);
        restart.Click += (_, _) => RestartIntoFirmware();
        var detect = SecondaryButton(Glyphs.Refresh, T("Detectar de novo", "Detect again"));
        detect.Click += (_, _) => { Advisor.DetectAsync(refresh: true); _advisorReport = null; _biosUpdateCheck = null; ShowBiosAdvisor(); };
        return GamesLead(T("Onde ainda existe margem de desempenho na sua BIOS", "Where your BIOS still has performance headroom"),
            T("Analisa placa, processador, memória e vídeo e mostra exatamente o que conferir ou mudar na BIOS — com o caminho, o risco e como desfazer. Você aplica à mão; o app não altera a BIOS.",
                "Analyzes board, CPU, memory and graphics and shows exactly what to check or change in the BIOS — with the path, the risk and how to undo it. You apply it by hand; the app never changes the BIOS."),
            null, null, restart, detect);
    }

    private void RestartIntoFirmware()
    {
        var answer = Msg(
            "O computador será reiniciado AGORA e abrirá diretamente as configurações de firmware (BIOS/UEFI).\n\nSalve seus trabalhos e feche outros programas antes de continuar.\n\nDeseja reiniciar agora?",
            "Reiniciar na BIOS/UEFI", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento terminar antes de reiniciar."; return; }
        try
        {
            _log.Write("INFO", "Reinício para a BIOS/UEFI solicitado pelo usuário.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /fw /t 5") { UseShellExecute = true, CreateNoWindow = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Msg("Não foi possível reiniciar na BIOS: " + ex.Message, "BIOS / UEFI", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // ================= Hardware detectado =================
    private Border AdvisorHardwareCard(AdvisorReport report)
    {
        var p = report.Profile;
        var panel = new StackPanel();
        panel.Children.Add(GamesHead(T("Hardware detectado", "Detected hardware"), report.SpecificProfileAvailable
            ? T("Perfil específico: ", "Specific profile: ") + report.SpecificProfileName
            : T("Perfil específico ainda não disponível", "Specific profile not available yet")));

        var gb = p.Memory.TotalBytes / 1024d / 1024 / 1024;
        var memType = p.Memory.Type switch { MemoryType.Ddr5 => "DDR5", MemoryType.Ddr4 => "DDR4", MemoryType.Ddr3 => "DDR3", _ => "" };
        var memory = MemoryAnalyzer.Analyze(p.Memory, report.Platform);
        var channel = memory.Channels switch { ChannelMode.Dual => "Dual Channel", ChannelMode.Single => "Single Channel", ChannelMode.Multi => "Multi Channel", _ => "" };
        var gpu = p.PrimaryGpu;
        var cells = new (string Label, string Value, string? Detail)[]
        {
            (T("Placa-mãe", "Motherboard"), $"{BrandName(p.Motherboard.Manufacturer)} {p.Motherboard.Product}".Trim(), report.Platform.Chipset is { } cs ? T($"Chipset {cs}", $"{cs} chipset") : null),
            (T("Processador", "Processor"), CleanCpuName(p.Cpu.Name), p.Cpu.Cores > 0 ? T($"{p.Cpu.Cores} núcleos · {p.Cpu.Threads} threads · base {(p.Cpu.BaseClockMhz / 1000d).ToString("0.0#", new System.Globalization.CultureInfo("pt-BR"))} GHz", $"{p.Cpu.Cores} cores · {p.Cpu.Threads} threads · {(p.Cpu.BaseClockMhz / 1000d).ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)} GHz base") : null),
            (T("Memória", "Memory"), gb > 0 ? $"{gb:0.#} GB {memType}".Trim() : "", string.Join(" · ", new[] { channel, p.Memory.ConfiguredMhz > 0 ? $"{p.Memory.ConfiguredMhz} MHz" : "", T($"{p.Memory.Modules.Count} pente(s)", $"{p.Memory.Modules.Count} module(s)") }.Where(s => s.Length > 0))),
            (T("Placa de vídeo", "Graphics card"), gpu?.Name ?? "", gpu is null ? null : string.Join(" · ", new[] { gpu.VramBytes is { } v ? $"{v / 1024d / 1024 / 1024:0.#} GB VRAM" : "", gpu.DriverVersion.Length > 0 ? "Driver " + gpu.DriverVersion : "" }.Where(s => s.Length > 0))),
            ("BIOS", p.Bios.Version.Length > 0 ? "BIOS " + p.Bios.Version : "", string.Join(" · ", new[] { p.Bios.ReleaseDate?.ToString(_loc.IsEnglish ? "yyyy-MM-dd" : "dd/MM/yyyy") ?? "", p.Bios.Firmware switch { FirmwareMode.Uefi => "UEFI", FirmwareMode.Legacy => "Legacy (CSM)", _ => "" } }.Where(s => s.Length > 0))),
        };
        var grid = HomeGrid(180);
        grid.AllowedColumns = null; grid.MaxColumns = 5; grid.ColumnGap = 24; grid.Margin = new Thickness(0, 16, 0, 0);
        foreach (var (label, value, detail) in cells) grid.Children.Add(AdvisorFact(label, string.IsNullOrWhiteSpace(value) ? null : value, detail));
        panel.Children.Add(grid);
        if (BiosDatabase.Current.BoardFor(p.Motherboard) is { } board && board.Facts.Any())
        {
            panel.Children.Add(Hairline(16));
            foreach (var fact in board.Facts) { var f = Text(L(fact), 13, "TextSecondaryBrush", wrap: true); f.Margin = new Thickness(0, 0, 0, 4); panel.Children.Add(f); }
        }
        var card = Surface(panel); card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        return card;
    }

    /// <summary>Dado da máquina: rótulo, valor e detalhe, sem caixa própria. Valor nulo = não identificado.</summary>
    private StackPanel AdvisorFact(string label, string? value, string? detail)
    {
        var cell = new StackPanel();
        cell.Children.Add(Text(label, 12, "MutedBrush"));
        var v = Text(value ?? T("Não identificado", "Not identified"), 14, value is null ? "MutedBrush" : "TextBrush", FontWeights.Medium, wrap: true);
        v.Margin = new Thickness(0, 4, 0, 0); if (value != null) v.Tag = Translator.SystemDataTag;
        cell.Children.Add(v);
        if (!string.IsNullOrWhiteSpace(detail)) { var d = Text(detail, 13, "MutedBrush", wrap: true); d.Margin = new Thickness(0, 2, 0, 0); d.Tag = Translator.SystemDataTag; cell.Children.Add(d); }
        return cell;
    }

    private static string BrandName(string manufacturer) => manufacturer.Trim() switch
    {
        var m when m.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase) => "ASUS",
        var m when m.StartsWith("Micro-Star", StringComparison.OrdinalIgnoreCase) => "MSI",
        var m when m.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase) => "GIGABYTE",
        var m => m,
    };

    private static string CleanCpuName(string name) => System.Text.RegularExpressions.Regex.Replace(name.Replace("(R)", "").Replace("(TM)", ""), @"\s+(CPU\s*)?@.*$|\s+\d+-Core Processor$", "").Replace("  ", " ").Trim();

    // ================= Presets =================
    private Border AdvisorPresetTabs(AdvisorReport report)
    {
        var tabs = new[]
        {
            (Glyphs.Shield, T("Seguro", "Safe")),
            (Glyphs.Lightning, T("Desempenho", "Performance")),
            (Glyphs.Game, T("Competitivo", "Competitive")),
        };
        var bar = Tabs(tabs, (int)report.Preset, i =>
        {
            Advisor.SetPreset((AdvisorPreset)i);
            KeepScroll(ShowBiosAdvisor);
        });
        var description = report.Preset switch
        {
            AdvisorPreset.Safe => T("Estabilidade e baixo risco: perfil de memória, Turbo, Speed Shift e o básico.", "Stability and low risk: memory profile, Turbo, Speed Shift and the basics."),
            AdvisorPreset.Performance => T("Máximo desempenho razoável: inclui limites de energia, PBO e ajustes adicionais de memória.", "Maximum reasonable performance: adds power limits, PBO and extra memory settings."),
            _ => T("Jogos competitivos: foco em FPS, 1% lows, frametime e latência. Inclui opções com troca de consumo por resposta.", "Competitive gaming: focused on FPS, 1% lows, frametime and latency. Adds options that trade power for responsiveness."),
        };
        var wrap = new StackPanel { Margin = new Thickness(0, 0, 0, AppearanceService.Space(12)) };
        bar.Margin = new Thickness(0, 0, 0, 8);
        wrap.Children.Add(bar);
        wrap.Children.Add(Text(description, 13, "MutedBrush", wrap: true));
        return new Border { Child = wrap };
    }

    // ================= Nota =================
    private Border AdvisorScoreCard(AdvisorReport report)
    {
        var s = report.Score;
        var gauge = new StackPanel();
        if (s.Overall is { } overall) { var ring = ScoreRing(overall, "/ 100", 140); ring.HorizontalAlignment = HorizontalAlignment.Left; gauge.Children.Add(ring); }
        else gauge.Children.Add(Reading(T("Nota", "Score"), "--", "/ 100", 30, "MutedBrush").Panel);
        var coverage = Text(T($"Baseado em {s.Verifiable} de {s.Total} itens com evidência", $"Based on {s.Verifiable} of {s.Total} items with evidence"), 13, "MutedBrush", wrap: true);
        coverage.Margin = new Thickness(0, 10, 0, 0); coverage.MaxWidth = 180; coverage.HorizontalAlignment = HorizontalAlignment.Left;
        gauge.Children.Add(coverage);

        var main = new StackPanel();
        main.Children.Add(GamesHead(T("Nota da BIOS", "BIOS score"),
            T("A nota só conta o que tem evidência: lido do Windows, lido da BIOS (SCEWIN) e conferido por você valem inteiro; deduzido vale metade. O que só dá para ver na BIOS fica fora da nota até ser lido ou conferido.",
            "The score only counts what has evidence: read from Windows, read from the BIOS (SCEWIN) and checked by you count fully; inferred counts half. What can only be seen in the BIOS stays out of the score until it is read or checked.")));
        var grid = HomeGrid(180);
        grid.AllowedColumns = null; grid.MaxColumns = 3; grid.ColumnGap = 24; grid.Margin = new Thickness(0, 16, 0, 12);
        foreach (var cat in s.Categories)
        {
            var cell = new StackPanel();
            var row = new DockPanel();
            var value = Text(cat.Score is { } v ? $"{v}" : "--", 14, cat.Score is null ? "MutedBrush" : cat.Score >= 80 ? "TextBrush" : cat.Score >= 50 ? "WarningBrush" : "DangerBrush", FontWeights.Medium);
            value.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            DockPanel.SetDock(value, Dock.Right); row.Children.Add(value);
            row.Children.Add(Text(CategoryName(cat.Category), 13, "TextBrush", FontWeights.Medium));
            cell.Children.Add(row);
            // Sem nota não há régua: uma barra vazia pareceria zero
            if (cat.Score is { } score) { var bar = Gauge(score, score >= 80 ? "ChartLineBrush" : score >= 50 ? "WarningBrush" : "DangerBrush"); bar.Margin = new Thickness(0, 8, 0, 0); cell.Children.Add(bar); }
            var detail = Text(cat.Score is null ? T("Verifique na BIOS", "Check in the BIOS") : T($"{cat.Verifiable} de {cat.Total} com evidência", $"{cat.Verifiable} of {cat.Total} with evidence"), 12, "MutedBrush", wrap: true);
            detail.Margin = new Thickness(0, 6, 0, 0);
            cell.Children.Add(detail);
            grid.Children.Add(cell);
        }
        main.Children.Add(grid);
        var legend = new WrapPanel();
        foreach (var e in new[] { Evidence.Detected, Evidence.ReadFromBios, Evidence.Inferred, Evidence.NeedsBiosCheck, Evidence.UserConfirmed })
        {
            var (text, tone) = EvidenceLabel(e);
            var pill = Pill(text, tone); pill.Margin = new Thickness(0, 0, 6, 6);
            legend.Children.Add(pill);
        }
        main.Children.Add(legend);
        var card = Surface(GamesSplit(main, gauge, 700, 32, 0, 16)); card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        return card;
    }

    private string CategoryName(AdvisorCategory c) => c switch
    {
        AdvisorCategory.Cpu => "CPU",
        AdvisorCategory.Ram => T("Memória", "Memory"),
        AdvisorCategory.Power => T("Energia", "Power"),
        AdvisorCategory.Latency => T("Latência", "Latency"),
        AdvisorCategory.Pcie => "PCIe",
        AdvisorCategory.Security => T("Segurança", "Security"),
        AdvisorCategory.Virtualization => T("Virtualização", "Virtualization"),
        AdvisorCategory.Boot => T("Inicialização", "Boot"),
        AdvisorCategory.Thermal => T("Térmico", "Thermal"),
        _ => c.ToString(),
    };

    private (string Text, string Tone) EvidenceLabel(Evidence e) => e switch
    {
        Evidence.Detected => (T("Detectado", "Detected"), "Success"),
        Evidence.ReadFromBios => (T("Lido da BIOS", "Read from BIOS"), "Success"),
        Evidence.Inferred => (T("Deduzido", "Inferred"), "Info"),
        Evidence.NeedsBiosCheck => (T("Verifique na BIOS", "Check in the BIOS"), "Warning"),
        Evidence.UserConfirmed => (T("Conferido por você", "Checked by you"), "Accent"),
        _ => (T("Não se aplica", "Not applicable"), "Info"),
    };

    private string LevelName(Level level) => level switch { Level.Low => T("Baixo", "Low"), Level.Medium => T("Médio", "Medium"), _ => T("Alto", "High") };
    private string ThermalName(ThermalImpact t) => t switch { ThermalImpact.None => T("Nenhum", "None"), ThermalImpact.Low => T("Baixo", "Low"), ThermalImpact.Medium => T("Médio", "Medium"), _ => T("Alto", "High") };

    // ================= Recomendações =================
    private StackPanel AdvisorRecommendations(AdvisorReport report)
    {
        var applicable = report.Recommendations.Where(r => r.Evidence != Evidence.NotApplicable).ToList();
        List<UIElement> Rows(Compliance compliance) => applicable.Where(r => r.Compliance == compliance).OrderBy(r => r.Category).Select(r => (UIElement)AdvisorRecommendationRow(report, r)).ToList();
        var check = applicable.Count(r => r.Evidence == Evidence.NeedsBiosCheck);
        var attention = Rows(Compliance.Attention);
        var host = GamesSection(GamesHead(T("Recomendações", "Recommendations"),
            T($"{applicable.Count} itens para este hardware · {attention.Count} pedem ajuste · {check} precisam ser vistos na BIOS.",
              $"{applicable.Count} items for this hardware · {attention.Count} need changes · {check} must be checked in the BIOS.")));

        // Primeiro o que precisa de ajuste, depois o que falta conferir; o que já está certo fica recolhido
        void Group(string title, List<UIElement> rows)
        {
            if (rows.Count == 0) return;
            var head = GroupTitle(title, rows.Count.ToString()); head.Margin = new Thickness(0, 16, 0, 12);
            host.Children.Add(head); host.Children.Add(RowList(rows));
        }
        void Folded(string key, string what, List<UIElement> rows)
        {
            if (rows.Count > 0) host.Children.Add(GamesDisclosure(key, $"{T("Mostrar", "Show")} {what} ({rows.Count})", $"{T("Ocultar", "Hide")} {what} ({rows.Count})", RowList(rows)));
        }
        Group(T("Pedem ajuste", "Need changes"), attention);
        Group(T("Falta conferir", "Still to check"), Rows(Compliance.Unknown));
        Folded("bios.info", T("itens informativos", "informational items"), Rows(Compliance.Info));
        Folded("bios.ok", T("itens que já estão certos", "items that are already right"), Rows(Compliance.Ok));
        Folded("bios.na", T("itens que não se aplicam a este PC", "items that don't apply to this PC"),
            report.Recommendations.Where(r => r.Evidence == Evidence.NotApplicable).Select(r => (UIElement)BenchRow(null, L(r.Name), L(r.Description))).ToList());
        return host;
    }

    /// <summary>Uma recomendação: o que é, de onde vem a informação, atual e recomendado lado a lado, risco e como configurar.</summary>
    private StackPanel AdvisorRecommendationRow(AdvisorReport report, AdvisorRecommendation rec)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 16) };
        var badges = new WrapPanel { VerticalAlignment = VerticalAlignment.Top };
        void Badge(string text, string tone) { var p = Pill(text, tone); p.Margin = new Thickness(0, 0, 6, 4); badges.Children.Add(p); }
        var (evText, evTone) = EvidenceLabel(rec.Evidence);
        Badge(evText, evTone);
        if (rec.Risk != Level.Low) Badge(T("Risco ", "Risk: ") + LevelName(rec.Risk).ToLowerInvariant(), rec.Risk == Level.High ? "Danger" : "Warning");
        var titles = new StackPanel();
        titles.Children.Add(Text(L(rec.Name), 14, "TextBrush", FontWeights.SemiBold, wrap: true));
        titles.Children.Add(Text(CategoryName(rec.Category), 12, "MutedBrush"));
        panel.Children.Add(GamesSplit(titles, badges, 520, 16, 0, 8));
        var description = Text(L(rec.Description), 13, "TextSecondaryBrush", wrap: true); description.Margin = new Thickness(0, 8, 0, 0); description.LineHeight = 19;
        panel.Children.Add(description);

        var facts = HomeGrid(200);
        facts.AllowedColumns = null; facts.MaxColumns = 3; facts.ColumnGap = 24; facts.RowGap = 12; facts.Margin = new Thickness(0, 12, 0, 0);
        void Field(string label, string value, bool systemData = false)
        {
            var cell = new StackPanel();
            cell.Children.Add(Text(label, 12, "MutedBrush"));
            var v = Text(value, 13, "TextBrush", FontWeights.Medium, wrap: true); v.Margin = new Thickness(0, 2, 0, 0); if (systemData) v.Tag = Translator.SystemDataTag;
            cell.Children.Add(v); facts.Children.Add(cell);
        }
        if (rec.CurrentValue is { } current) Field(T("Atual", "Current"), L(current));
        Field(T("Recomendado", "Recommended"), L(rec.RecommendedValue));
        if (rec.BiosValue is { } bv && rec.Evidence == Evidence.Detected) Field(T("Na BIOS", "In the BIOS"), $"{bv.Question}: {bv.Value}", systemData: true);
        Field(T("Benefício", "Benefit"), L(rec.ExpectedBenefit));
        panel.Children.Add(facts);
        var levels = Text(T($"Ganho {LevelName(rec.Gain)} · Risco {LevelName(rec.Risk)} · Impacto térmico {ThermalName(rec.Thermal)}", $"Gain {LevelName(rec.Gain)} · Risk {LevelName(rec.Risk)} · Thermal impact {ThermalName(rec.Thermal)}"), 13,
            rec.Risk == Level.High || rec.Thermal is ThermalImpact.High ? "WarningBrush" : "MutedBrush", wrap: true);
        levels.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(levels);

        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        if (rec.SettingId != null)
        {
            var guide = new Button { Content = T("Ver como configurar", "See how to configure"), Margin = new Thickness(0, 0, 8, 0) };
            System.Windows.Automation.AutomationProperties.SetName(guide, T("Ver como configurar", "See how to configure") + ": " + L(rec.Name));
            guide.Click += (_, _) => ShowAdvisorGuide(report, rec);
            actions.Children.Add(guide);
        }
        if (rec.Evidence is Evidence.NeedsBiosCheck or Evidence.UserConfirmed && rec.Compliance is Compliance.Unknown or Compliance.Ok)
        {
            var confirmed = rec.Evidence == Evidence.UserConfirmed;
            var mark = GhostButton(confirmed ? T("Desmarcar conferido", "Unmark as checked") : T("Já conferi na BIOS", "I checked it in the BIOS"), confirmed ? Glyphs.Undo : Glyphs.Check);
            mark.Margin = new Thickness(0);
            mark.ToolTip = T("Marque só depois de ver na BIOS que a opção está no valor recomendado. Vale para esta versão de BIOS.",
                "Only mark it after seeing in the BIOS that the option has the recommended value. Valid for this BIOS version.");
            mark.Click += (_, _) => { Advisor.SetConfirmed(report.Profile, rec.Id, !confirmed); KeepScroll(ShowBiosAdvisor); };
            actions.Children.Add(mark);
        }
        if (actions.Children.Count > 0) panel.Children.Add(actions);
        return panel;
    }
}
