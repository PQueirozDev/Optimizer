using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.BiosAdvisor;
using PQueirozOptimizer.BiosAdvisor.Detector;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// QRZ Otimização inteligente: analisa o PC, lê o estado de cada ajuste, recomenda conforme o objetivo, deixa o usuário
/// revisar item a item e aplica pelo mesmo caminho das otimizações (backup, ponto de restauração, tela ao vivo).
/// Depois de aplicar, lê o estado de novo para confirmar o que mudou de verdade.
/// </summary>
public partial class MainWindow
{
    private OptimizationGoal _smartGoal = OptimizationGoal.CompetitiveGaming;
    private SmartAnalysis? _smartAnalysis;
    private (MachineSummary Machine, HardwareProfile Hardware, TweakContext Context)? _smartReading;
    private readonly HashSet<string> _smartSelection = new();
    private bool _smartShowAll, _smartShowMachine, _smartAnalyzing;
    // O que a análise está fazendo: a página pode ser redesenhada no meio dela
    private string _smartProgress = "";
    private TextBlock? _smartProgressText;

    internal static readonly (OptimizationGoal Goal, string Glyph, string Title, string Detail)[] Goals =
    {
        (OptimizationGoal.CompetitiveGaming, Glyphs.Game, "Jogos competitivos", "Frametime estável, responsividade e menos processos em segundo plano."),
        (OptimizationGoal.Laptop, Glyphs.Laptop, "Notebook", "Temperatura, autonomia, consumo e ruído."),
        (OptimizationGoal.Development, Glyphs.Code, "Programação", "Preserva Docker, WSL, Hyper-V e ferramentas de desenvolvimento."),
        (OptimizationGoal.DailyUse, Glyphs.Home, "Uso diário", "Inicialização, limpeza segura, privacidade e estabilidade."),
        (OptimizationGoal.Custom, Glyphs.Settings, "Personalizado", "Nada vem marcado: você escolhe cada ajuste."),
    };

    internal static (string Text, string Tone) StateLabel(TweakState state) => state switch
    {
        TweakState.Recommended => ("Recomendado", "Accent"),
        TweakState.Applied => ("Já aplicado", "Success"),
        TweakState.NotApplicable => ("Não aplicável", "Info"),
        TweakState.Incompatible => ("Incompatível", "Danger"),
        TweakState.NeedsReview => ("Requer revisão", "Warning"),
        _ => ("Falha na leitura", "Danger"),
    };

    private static (string Text, string Tone) RiskLabel(StepRisk risk) => risk switch
    {
        StepRisk.High => ("Avançado", "Danger"),
        StepRisk.Moderate => ("Moderado", "Warning"),
        _ => ("Seguro", "Success"),
    };

    private void ShowSmartOptimize()
    {
        PageTitle.Text = "Otimização inteligente";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        var analysis = _smartAnalysis;
        root.Children.Add(SmartSteps(_smartAnalyzing ? 2 : analysis is null ? 1 : 3));

        if (_smartAnalyzing || analysis != null)
        {
            // Objetivo já escolhido: vira uma linha compacta, para a revisão ficar com a tela
            var goal = Goals.First(g => g.Goal == _smartGoal);
            var chips = OptChips(Goals.Select(g => (g.Goal, g.Title)), _smartGoal, PickSmartGoal);
            chips.IsEnabled = !_smartAnalyzing;
            var bar = new DockPanel();
            var again = IconButton(Glyphs.Refresh, "Analisar de novo");
            again.IsEnabled = !_smartAnalyzing;
            again.Margin = new Thickness(12, 0, 0, 0); again.VerticalAlignment = VerticalAlignment.Top;
            again.Click += async (_, _) => await RunSmartAnalysisAsync(rereadSystem: true);
            DockPanel.SetDock(again, Dock.Right); bar.Children.Add(again); bar.Children.Add(chips);
            var panel = new StackPanel();
            panel.Children.Add(bar);
            var detail = Text(goal.Detail, 13, "MutedBrush", wrap: true); detail.Margin = new Thickness(12, 4, 0, 0);
            panel.Children.Add(detail);
            var card = HomeCard(panel); card.Padding = new Thickness(8, 12, 12, 12);
            root.Children.Add(Mark(card, "smart.goals"));
            if (_smartAnalyzing)
            {
                var loading = LoadingRows(_smartProgress);
                loading.Margin = new Thickness(0, 12, 0, 0);
                _smartProgressText = ((loading.Child as StackPanel)?.Children[0] as StackPanel)?.Children[0] as TextBlock;
                root.Children.Add(loading);
            }
            else if (analysis != null) RenderSmartResults(root, analysis);
        }
        else
        {
            root.Children.Add(OptGroupTitle("Escolha o objetivo deste PC", "O objetivo decide o que vem marcado. Você revisa item por item antes de aplicar."));
            root.Children.Add(Mark(RowList(Goals.Select(g => GoalRow(g.Goal, g.Glyph, g.Title, g.Detail))), "smart.goals"));
            var analyze = IconButton(Glyphs.Search, "Analisar este PC", primary: true);
            analyze.Click += async (_, _) => await RunSmartAnalysisAsync(rereadSystem: true);
            var note = Text("A análise só lê o hardware e o estado de cada ajuste. Nada é alterado.", 13, "TextSecondaryBrush", wrap: true);
            note.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(OptPin(ActionBar(note, analyze)));
        }
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
    }

    /// <summary>Onde a pessoa está: objetivo, análise e revisão. O traço aceso marca o que já passou e o passo atual.</summary>
    private static UniformGrid SmartSteps(int current)
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -8, 20) };
        foreach (var (number, title) in new[] { (1, "Objetivo"), (2, "Análise"), (3, "Revisão") })
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            var rule = new Border { Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 0, 0, 8) };
            rule.SetResourceReference(Border.BackgroundProperty, number <= current ? "AccentBrush" : "BorderBrush");
            stack.Children.Add(rule);
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var mark = Text(number.ToString(), 13, "MutedBrush"); mark.Margin = new Thickness(0, 0, 8, 0);
            mark.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            line.Children.Add(mark);
            line.Children.Add(Text(title, 13, number == current ? "TextBrush" : "MutedBrush", number == current ? FontWeights.SemiBold : FontWeights.Normal));
            stack.Children.Add(line);
            System.Windows.Automation.AutomationProperties.SetName(stack, OptFmt("Passo {0} de 3", number) + ": " + Tr(title));
            if (number == current) System.Windows.Automation.AutomationProperties.SetItemStatus(stack, Tr("Em andamento"));
            grid.Children.Add(stack);
        }
        return grid;
    }

    /// <summary>Objetivo numa linha inteira clicável; o escolhido tem a marca à direita e o fundo um degrau acima.</summary>
    private Button GoalRow(OptimizationGoal goal, string glyph, string title, string detail)
    {
        var selected = goal == _smartGoal;
        var mark = GlyphIcon(selected ? Glyphs.CheckCircle : Glyphs.ChevronRight, selected ? 20 : 14, selected ? "AccentBrush" : "MutedBrush");
        mark.Width = 20;
        var row = BenchRow(glyph, title, detail, mark);
        row.Margin = new Thickness(0);
        // Dentro do botão o texto seguiria a cor dele: as cores da linha já vêm dos tokens
        var button = new Button { Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.SetResourceReference(StyleProperty, selected ? "SecondaryButton" : "GhostButton");
        button.Padding = new Thickness(12, 11, 12, 11); button.Margin = new Thickness(-12, 4, -12, 4);
        AutomationProperties(button, Tr(title), selected);
        button.Click += (_, _) => PickSmartGoal(goal);
        return button;
    }

    private async void PickSmartGoal(OptimizationGoal goal)
    {
        if (_smartAnalyzing) return;
        // Com outra operação em andamento a análise não roda: o objetivo não pode mudar sem ela
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
        _smartGoal = goal;
        _smartProfileSelection = null; // escolher um objetivo desiste do perfil que não chegou a ser analisado
        if (_smartAnalysis is null) { KeepScroll(ShowSmartOptimize); return; }
        await RunSmartAnalysisAsync(rereadSystem: false);
    }

    /// <summary>Nome e estado para leitores de tela (a seleção não depende só da cor da borda).</summary>
    private static void AutomationProperties(FrameworkElement element, string name, bool selected) =>
        System.Windows.Automation.AutomationProperties.SetName(element, selected ? name + " (" + Tr("Selecionado") + ")" : name);

    private async Task RunSmartAnalysisAsync(bool rereadSystem)
    {
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
        if (_smartAnalyzing) return;
        // Se a análise nova falhar, a anterior e o que estava marcado continuam na tela
        var previous = _smartAnalysis;
        var previousSelection = _smartSelection.ToList();
        try
        {
            _smartAnalyzing = true;
            _smartProgress = rereadSystem || _smartReading is null ? "Detectando hardware e lendo o estado dos ajustes..." : "Recalculando para o novo objetivo...";
            ShowSmartOptimize();
            if (rereadSystem || _smartReading is null)
            {
                var snapshot = await ReadSnapshotAsync();
                var hardware = await Task.Run(() => new HardwareDetector().Detect());
                _smartProgress = "Conferindo apps da Loja e tarefas agendadas...";
                if (_smartProgressText != null) _smartProgressText.Text = _smartProgress;
                var state = await LiveSystemState.LoadAsync();
                var machine = await Task.Run(() => MachineReader.Read(hardware, snapshot));
                _smartReading = (machine, hardware, MachineReader.Context(state, machine, hardware));
            }
            var reading = _smartReading.Value;
            var steps = SmartOptimizer.OperationOrder.ToDictionary(op => op, op => (IReadOnlyCollection<string>)_powershell.GetSteps(op).Select(s => s.Name).ToHashSet());
            var analysis = SmartOptimizer.Analyze(reading.Machine, reading.Context, _smartGoal, op => steps[op]);
            _smartAnalysis = analysis;
            _smartSelection.Clear();
            // Perfil aplicado: os ajustes dele (que ainda fazem sentido neste PC) no lugar da recomendação do objetivo
            var chosen = _smartProfileSelection;
            _smartProfileSelection = null;
            foreach (var item in analysis.Items.Where(i => chosen is null ? i.Preselected : chosen.Contains(i.Tweak.Id) && i.Selectable)) _smartSelection.Add(item.Tweak.Id);
            SmartHistory.Default.RecordAnalysis(analysis);
            _log.Write("INFO", $"Otimização inteligente: análise concluída ({analysis.Count(TweakState.Recommended)} recomendados, {analysis.Count(TweakState.Applied)} já aplicados)");
            _smartAnalyzing = false;
            if (_currentPage != "smart") return;
            ShowSmartOptimize();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.Write("ERROR", "Otimização inteligente: " + ex.Message);
            _smartAnalyzing = false;
            // Mantém a análise anterior, com o objetivo dela; sem nenhuma, volta ao passo 1. O motivo fica no topo
            var wanted = _smartGoal;
            _smartAnalysis = previous;
            _smartSelection.Clear();
            foreach (var id in previousSelection) _smartSelection.Add(id);
            if (previous != null) _smartGoal = previous.Goal;
            if (_currentPage != "smart") return;
            ShowSmartOptimize();
            var error = ErrorState("Não foi possível concluir a análise", ex.Message, () =>
            {
                if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
                if (_smartAnalyzing) return;
                _smartGoal = wanted;
                _ = RunSmartAnalysisAsync(rereadSystem: true);
            });
            error.Margin = new Thickness(0, 0, 0, 4);
            ((StackPanel)ContentHost.Children[0]).Children.Insert(1, error);
        }
        finally { _smartAnalyzing = false; }
    }

    private void RenderSmartResults(StackPanel results, SmartAnalysis analysis)
    {
        var m = analysis.Machine;
        // ---------- Resumo: quantos ajustes em cada estado ----------
        var summary = new StackPanel();
        summary.Children.Add(SectionHeader("Recomendações para " + Goals.First(g => g.Goal == analysis.Goal).Title.ToLowerInvariant(),
            "Os itens marcados são os recomendados para o objetivo. Um ponto de restauração é criado antes, e a volta fica no Histórico."));
        var counts = Responsive(new UniformGrid { Columns = 6 }, 130, 6);
        foreach (var (state, label) in new[]
        {
            (TweakState.Recommended, "Recomendados"), (TweakState.NeedsReview, "Requerem revisão"), (TweakState.Applied, "Já aplicados"),
            (TweakState.NotApplicable, "Não aplicáveis"), (TweakState.Incompatible, "Incompatíveis"), (TweakState.ReadFailed, "Falhas na leitura"),
        })
        {
            var n = analysis.Count(state);
            if (n == 0 && state != TweakState.Recommended) continue;
            var reading = Reading(label, n.ToString(), null, 24, state == TweakState.Recommended ? "AccentBrush" : state is TweakState.Incompatible or TweakState.ReadFailed ? "DangerBrush" : "TextBrush").Panel;
            reading.Margin = new Thickness(0, 0, 12, 12);
            counts.Children.Add(reading);
        }
        summary.Children.Add(counts);

        var options = new DockPanel();
        var machine = GhostButton(_smartShowMachine ? "Ocultar dados do PC" : "Ver dados do PC", Glyphs.Chip);
        machine.Margin = new Thickness(12, 0, -12, 0);
        machine.Click += (_, _) => { _smartShowMachine = !_smartShowMachine; KeepScroll(ShowSmartOptimize); };
        DockPanel.SetDock(machine, Dock.Right); options.Children.Add(machine);
        var showAll = new CheckBox { Content = Text("Mostrar também já aplicados, não aplicáveis e incompatíveis", 13, "TextBrush", wrap: true), IsChecked = _smartShowAll, VerticalAlignment = VerticalAlignment.Center };
        showAll.Checked += (_, _) => { _smartShowAll = true; KeepScroll(ShowSmartOptimize); };
        showAll.Unchecked += (_, _) => { _smartShowAll = false; KeepScroll(ShowSmartOptimize); };
        options.Children.Add(showAll);
        summary.Children.Add(options);
        if (_smartShowMachine) summary.Children.Add(SmartMachine(analysis));
        var summaryCard = HomeCard(summary); summaryCard.Margin = new Thickness(0, 12, 0, 0);
        results.Children.Add(summaryCard);

        var notices = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var notice in analysis.Notices) notices.Children.Add(NoticeCard(notice.Title, notice.Detail, "Info"));
        var conflictHost = new StackPanel();
        notices.Children.Add(conflictHost);
        results.Children.Add(notices);

        // ---------- Ajustes por categoria ----------
        var visible = analysis.Items.Where(i => _smartShowAll || i.Selectable).ToList();
        var selectedLabel = Text("", 14, "TextBrush", FontWeights.Medium, wrap: true); selectedLabel.VerticalAlignment = VerticalAlignment.Center;
        var apply = IconButton(Glyphs.Lightning, "Revisar e aplicar", primary: true);
        void Refresh()
        {
            var conflicts = SmartOptimizer.SelectionConflicts(_smartSelection, m);
            conflictHost.Children.Clear();
            foreach (var c in conflicts) conflictHost.Children.Add(NoticeCard(c.Title, c.Detail, c.Blocking ? "Danger" : "Warning"));
            var count = _smartSelection.Count;
            apply.IsEnabled = count > 0 && !conflicts.Any(c => c.Blocking);
            selectedLabel.Text = count == 0 ? "Nenhum ajuste selecionado" : conflicts.Any(c => c.Blocking) ? $"{count} selecionados · resolva o conflito para aplicar" : $"{count} ajustes selecionados";
        }
        if (visible.Count == 0)
            results.Children.Add(HomeCard(BenchRow(Glyphs.CheckCircle, "Nada a recomendar para este objetivo", "Os ajustes já estão aplicados ou não se aplicam a este PC.")));
        foreach (var group in visible.GroupBy(i => i.Tweak.Category))
        {
            results.Children.Add(OptGroupTitle(group.Key));
            results.Children.Add(RowList(group.Select(item => SmartRow(item, Refresh))));
        }
        apply.Click += async (_, _) => await ApplySmartAsync(analysis);
        var lab = IconButton(Glyphs.Flask, "Medir antes e depois");
        lab.ToolTip = "Medir o efeito de um ajuste por vez, com gravações antes e depois.";
        lab.Click += (_, _) => { _perfTab = "lab"; NavigateTo("perflab"); };
        results.Children.Add(OptPin(ActionBar(selectedLabel, lab, apply)));
        Refresh();
    }

    /// <summary>O que a análise leu deste PC, em duas colunas.</summary>
    private StackPanel SmartMachine(SmartAnalysis analysis)
    {
        var m = analysis.Machine;
        var panel = new StackPanel();
        panel.Children.Add(Hairline(12));
        var grid = Responsive(new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -24, 0) }, 290, 2);
        void Add(string label, string value)
        {
            var row = DetailRow("", label, value); row.Margin = new Thickness(0, 0, 24, 10);
            grid.Children.Add(row);
        }
        Add("Processador", m.Cpu);
        Add("Placa de vídeo", m.Gpu + (m.GpuDriver.Length > 0 ? $" · driver {m.GpuDriver}" : ""));
        Add("Memória", $"{m.RamGb:0.#} GB");
        Add("Armazenamento", Tr(m.Storage) + (m.SystemDiskType is { } disk ? " · " + disk : ""));
        Add("Placa-mãe", m.Board);
        Add("Windows", $"{m.Windows} · build {m.Build}");
        Add("Plano de energia", Tr(m.PowerPlan));
        Add("Tipo", Tr(m.IsLaptop ? "Notebook" : "Desktop"));
        Add("Virtualização", string.Join(", ", new[] { m.HypervisorPresent ? "Hipervisor ativo" : null, m.WslInstalled ? "WSL" : null, m.DockerInstalled ? "Docker" : null, m.HyperVInstalled ? "Hyper-V" : null }
            .OfType<string>().DefaultIfEmpty("Não detectada").Select(Tr)));
        panel.Children.Add(grid);
        panel.Children.Add(Text($"Análise de {analysis.At:dd/MM/yyyy HH:mm}. Dados lidos do Windows (WMI e registro).", 12, "MutedBrush", wrap: true));
        return panel;
    }

    private Border NoticeCard(string title, string detail, string tone)
    {
        var card = HomeCard(BenchRow(tone == "Info" ? Glyphs.Info : Glyphs.Warning, title, detail));
        if (((Grid)card.Child).Children[0] is TextBlock icon)
        {
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.SetResourceReference(TextBlock.ForegroundProperty, tone == "Info" ? "TextSecondaryBrush" : tone + "Brush");
        }
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(4), AppearanceService.Space(20), AppearanceService.Space(4));
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(8));
        return card;
    }

    private DockPanel SmartRow(TweakAssessment item, Action changed)
    {
        var t = item.Tweak;
        var row = new DockPanel { Margin = new Thickness(0, 12, 0, 12), Background = System.Windows.Media.Brushes.Transparent };
        var check = new CheckBox { IsChecked = _smartSelection.Contains(t.Id), IsEnabled = item.Selectable, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 2, 0) };
        System.Windows.Automation.AutomationProperties.SetName(check, Tr(t.Name));
        check.Checked += (_, _) => { _smartSelection.Add(t.Id); changed(); };
        check.Unchecked += (_, _) => { _smartSelection.Remove(t.Id); changed(); };
        DockPanel.SetDock(check, Dock.Left); row.Children.Add(check);

        var details = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
        var toggle = QuietIcon(Glyphs.ChevronDown, "Detalhes");
        toggle.VerticalAlignment = VerticalAlignment.Top; toggle.Margin = new Thickness(8, -6, -8, 0);
        System.Windows.Automation.AutomationProperties.SetName(toggle, Tr("Detalhes") + ": " + Tr(t.Name));
        toggle.Click += (_, _) =>
        {
            var open = details.Visibility != Visibility.Visible;
            details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)toggle.Content).Text = open ? Glyphs.ChevronUp : Glyphs.ChevronDown;
        };
        DockPanel.SetDock(toggle, Dock.Right); row.Children.Add(toggle);

        // Selo só para o que foge do normal: recomendado, seguro e reversível é o esperado
        var pills = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        void AddPill(string text, string tone) { var p = Pill(text, tone); p.Margin = new Thickness(0, 0, 6, 4); pills.Children.Add(p); }
        var (stateText, stateTone) = StateLabel(item.State);
        if (item.State != TweakState.Recommended) AddPill(stateText, stateTone);
        var (riskText, riskTone) = RiskLabel(t.Risk);
        if (t.Risk != StepRisk.Safe) AddPill(riskText, riskTone);
        if (t.RequiresReboot) AddPill("Requer reiniciar", "Info");
        if (t.OneOff) AddPill("Ação pontual", "Info");
        if (t.Revert.StartsWith("Não reversível", StringComparison.Ordinal) || t.Revert.StartsWith("Reinstale", StringComparison.Ordinal)) AddPill("Não reversível", "Warning");

        var body = new StackPanel();
        body.Children.Add(Text(t.Name, 14, "TextBrush", FontWeights.Medium, wrap: true));
        var desc = Text(t.Description, 13, "MutedBrush", wrap: true); desc.Margin = new Thickness(0, 2, 0, 0);
        body.Children.Add(desc);
        if (item.GoalNote is { } note) { var n = Text("Não recomendado para este objetivo: " + note, 13, "TextSecondaryBrush", wrap: true); n.Margin = new Thickness(0, 4, 0, 0); body.Children.Add(n); }
        if (item.State != TweakState.Recommended) { var now = Text("Leitura atual: " + item.Detail, 13, "TextSecondaryBrush", wrap: true); now.Margin = new Thickness(0, 4, 0, 0); body.Children.Add(now); }
        if (pills.Children.Count > 0) body.Children.Add(pills);

        // Texto simples "Rótulo: valor" (o tradutor traduz as duas partes; Runs não seriam traduzidos)
        void Detail(string label, string value)
        {
            var line = new TextBlock { Text = label + ": " + value, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 0, 0, 6) };
            line.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            details.Children.Add(line);
        }
        if (item.State == TweakState.Recommended) Detail("Leitura atual", item.Detail);
        Detail("Risco", riskText);
        Detail("Efeitos colaterais", t.SideEffects);
        Detail("Como é verificado", t.Verification);
        Detail("Como reverter", t.Revert);
        Detail("Evidência do benefício", t.Evidence);
        Detail("Identificador", t.Id);
        body.Children.Add(details);
        row.Children.Add(body);

        if (!item.Selectable) body.Opacity = 0.7;
        return row;
    }

    private async Task ApplySmartAsync(SmartAnalysis analysis)
    {
        var selected = _smartSelection.ToList();
        var blocking = SmartOptimizer.SelectionConflicts(selected, analysis.Machine).Where(c => c.Blocking).ToList();
        if (blocking.Count > 0) { Msg(string.Join("\n\n", blocking.Select(b => b.Title + ": " + b.Detail)), "Conflito", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var plan = SmartOptimizer.Plan(selected);
        // Confirmação extra para arriscados e não reversíveis (mesma regra da tela de revisão)
        var scriptSteps = plan.SelectMany(p => _powershell.GetSteps(p.Operation).Where(s => p.Steps.Contains(s.Name))).ToList();
        var reboot = selected.Select(TweakCatalog.Find).OfType<TweakDefinition>().Where(t => t.RequiresReboot).Select(t => t.Name).ToList();
        var message = $"Aplicar {selected.Count} ajustes em {plan.Count} etapa(s)? Um ponto de restauração é criado antes, e cada alteração fica no backup.";
        if (reboot.Count > 0) message += "\n\nPrecisam reiniciar para valer:\n• " + string.Join("\n• ", reboot);
        if (ConfirmationSummary(scriptSteps) is { } extra) message += "\n\n" + extra;
        else message += "\n\nContinuar?";
        if (Msg(message, "Otimização inteligente", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        var outcomes = new List<(string Operation, string Outcome)>();
        foreach (var (operation, steps) in plan)
        {
            var outcome = await RunLiveAsync(operation, steps);
            outcomes.Add((operation, outcome.ToString()));
            if (outcome is LiveOutcome.Cancelled or LiveOutcome.NotStarted) break;
        }
        // Verificação: o estado é lido de novo; um ajuste só conta como aplicado se o Windows confirmar
        var ran = plan.Where(p => outcomes.Any(o => o.Operation == p.Operation && o.Outcome is nameof(LiveOutcome.Completed) or nameof(LiveOutcome.CompletedWithFailures)))
            .SelectMany(p => TweakCatalog.All.Where(t => t.Operation == p.Operation && p.Steps.Contains(t.Step)).Select(t => t.Id)).ToList();
        var clean = outcomes.Where(o => o.Outcome == nameof(LiveOutcome.Completed)).Select(o => o.Operation).ToHashSet();
        List<(TweakDefinition Tweak, bool Verified, string Detail)> verification;
        string? readError = null;
        try
        {
            var reading = _smartReading!.Value;
            var after = MachineReader.Context(await LiveSystemState.LoadAsync(), reading.Machine, reading.Hardware);
            verification = SmartOptimizer.Verify(ran, after, clean);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Os ajustes já rodaram: sem a leitura, a execução entra no Histórico como não confirmada
            readError = ex.Message;
            _log.Write("ERROR", "Otimização inteligente: a conferência falhou depois de aplicar: " + ex.Message);
            verification = ran.Select(TweakCatalog.Find).OfType<TweakDefinition>().Select(t => (t, false, "Não conferido: o estado do Windows não pôde ser lido.")).ToList();
        }
        SmartHistory.Default.RecordRun(new SmartHistory.Run(DateTime.Now, analysis.Goal, selected.ToArray(),
            verification.Where(v => v.Verified).Select(v => v.Tweak.Id).ToArray(), verification.Where(v => !v.Verified).Select(v => v.Tweak.Id).ToArray()));
        _log.Write(verification.All(v => v.Verified) ? "SUCCESS" : "WARN", $"Otimização inteligente: {verification.Count(v => v.Verified)} de {verification.Count} ajustes confirmados pelo Windows");
        _smartAnalysis = null;
        ShowSmartVerification(verification, selected.Count - ran.Count, readError);
    }

    private void ShowSmartVerification(List<(TweakDefinition Tweak, bool Verified, string Detail)> results, int notRun, string? readError = null)
    {
        PageTitle.Text = "Resultado verificado";
        var root = new StackPanel();
        var ok = results.Count(r => r.Verified);
        var ruler = Reading("Confirmados", results.Count == 0 ? "--" : $"{ok}/{results.Count}", null, 30).Panel;
        root.Children.Add(Lead(readError is null ? $"{ok} de {results.Count} ajustes confirmados" : "Os ajustes rodaram, mas não foram conferidos",
            Tr(readError != null ? "O Windows não pôde ser lido de novo depois da execução. Ela está no Histórico como não confirmada, e o backup continua valendo. Analise de novo para conferir." : "Cada ajuste foi conferido lendo o estado do Windows depois da execução; a saída do script não basta.") + (notRun > 0 ? " " + OptFmt("Não rodaram, porque a execução foi cancelada ou não começou: {0}.", notRun) : ""), ruler));
        if (readError != null)
        {
            var failed = NoticeCard("Não foi possível conferir o resultado", readError, "Warning");
            failed.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(failed);
        }
        // Sem conferência não dá para saber quais valeram: na dúvida, o aviso de reiniciar aparece
        if (results.Any(r => (r.Verified || readError != null) && r.Tweak.RequiresReboot))
        {
            var reboot = NoticeCard("Reinicie o PC", "Alguns ajustes só passam a valer depois de reiniciar o Windows.", "Warning");
            reboot.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(reboot);
        }
        // O que não foi confirmado vem primeiro, com o motivo
        foreach (var (verified, title) in new[] { (false, "Não confirmados"), (true, "Confirmados") })
        {
            var items = results.Where(r => r.Verified == verified).ToList();
            if (items.Count == 0) continue;
            root.Children.Add(OptGroupTitle(title));
            root.Children.Add(RowList(items.Select(r =>
            {
                var row = BenchRow(verified ? Glyphs.Check : Glyphs.Warning, r.Tweak.Name, r.Detail);
                ((TextBlock)row.Children[0]).SetResourceReference(TextBlock.ForegroundProperty, verified ? "SuccessBrush" : "WarningBrush");
                return row;
            })));
        }
        var history = IconButton(Glyphs.History, "Ver backup e reversão"); history.Click += History_Click;
        var again = IconButton(Glyphs.Refresh, "Analisar de novo", primary: true); again.Click += async (_, _) => { NavigateTo("smart"); await RunSmartAnalysisAsync(rereadSystem: true); };
        var backup = Text("O backup de cada item está no Histórico.", 13, "TextSecondaryBrush", wrap: true); backup.VerticalAlignment = VerticalAlignment.Center;
        root.Children.Add(OptPin(ActionBar(backup, history, again)));
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        ContentScroll.ScrollToTop();
    }
}
