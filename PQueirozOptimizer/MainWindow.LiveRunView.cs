using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Marcação que o script emite no modo do app: o plano de etapas de uma atividade ou o início de uma etapa.</summary>
public sealed record LiveMarker(string Kind, string Activity, IReadOnlyList<string> Steps);

/// <summary>
/// Tela de execução: a etapa atual em destaque, o progresso real por etapa (feitas, em andamento e na fila) e,
/// recolhido, o registro detalhado do que o script escreveu.
/// </summary>
public partial class MainWindow
{
    private enum LiveStepState { Pending, Running, Done, Failed, NotRun }
    /// <summary>Como uma execução terminou (a Otimização inteligente para a sequência se o usuário cancelar).</summary>
    private enum LiveOutcome { NotStarted, Completed, CompletedWithFailures, Cancelled }

    private sealed class LiveStep
    {
        public required string Name { get; init; }
        /// <summary>Etapa de preparação (ponto de restauração): não entra na porcentagem.</summary>
        public required bool Prep { get; init; }
        public required Border Row { get; init; }
        public required Border Marker { get; init; }
        public required TextBlock Title { get; init; }
        public required TextBlock Status { get; init; }
        public LiveStepState State { get; set; }
        /// <summary>Última mensagem de falha da etapa, para o resultado final.</summary>
        public string Failure { get; set; } = "";
    }

    private const string PrepActivity = "Ponto de restauracao";

    /// <summary>Simula a execução sem chamar o script: só os testes preenchem.</summary>
    private Func<string, IReadOnlyList<string>?, IProgress<string>, CancellationToken, Task>? _liveSource = null;

    /// <summary>Reconhece "[PLANO] {json}" e "[ETAPA] nome". Retorna null para as demais linhas.</summary>
    public static LiveMarker? ParseLiveMarker(string raw)
    {
        var text = raw.Trim();
        if (text.StartsWith("[ETAPA] ", StringComparison.Ordinal))
            return new LiveMarker("step", "", new[] { text[8..].Trim() });
        if (!text.StartsWith("[PLANO] ", StringComparison.Ordinal)) return null;
        try
        {
            using var json = JsonDocument.Parse(text[8..]);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var activity = root.TryGetProperty("Atividade", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() ?? "" : "";
            var steps = !root.TryGetProperty("Etapas", out var e) ? new List<string>()
                : e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(s => s.ToString()).Where(s => s.Length > 0).ToList()
                : e.ValueKind == JsonValueKind.String ? new List<string> { e.GetString()! } : new List<string>();
            return new LiveMarker("plan", activity, steps);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>Nome de exibição das atividades que o script anuncia no plano.</summary>
    private static string ActivityTitle(string activity) => activity switch
    {
        PrepActivity => "Ponto de restauração",
        "Otimizacao Padrao" => "Otimização padrão",
        "Otimizacao Avancada" => "Otimização avançada",
        "Otimizacao Inteligente" => "Otimização inteligente",
        "Limpeza de temporarios" => "Limpeza de temporários",
        _ => activity,
    };

    /// <summary>Motivo depois do nome da etapa: ": erro" ou " (motivo)", sem os parênteses de fora.</summary>
    private static string FailureReason(string rest)
    {
        var text = rest.TrimStart(':', ' ').TrimEnd();
        return rest.StartsWith(" (", StringComparison.Ordinal) && text.EndsWith(')') ? text[1..^1].Trim() : text;
    }

    private static TextBlock LiveText(string text, double size, string brush, bool bold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (bold) block.FontWeight = FontWeights.SemiBold;
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    /// <summary>Ícone que gira enquanto algo está em andamento (parado se as animações estiverem desligadas).</summary>
    private static TextBlock Spinner(double size, string brush)
    {
        var icon = GlyphIcon(Glyphs.Refresh, size, brush);
        icon.RenderTransformOrigin = new Point(0.5, 0.5);
        var rotate = new RotateTransform();
        icon.RenderTransform = rotate;
        if (AppearanceService.AnimationsEnabled)
            rotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        return icon;
    }

    /// <summary>Para o giro de um ícone que vai sair da tela (a animação infinita continuaria rodando).</summary>
    private static void StopSpinner(UIElement? icon)
    {
        if (icon is FrameworkElement { RenderTransform: RotateTransform rotate }) rotate.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (FindVisualChild<T>(child) is { } nested) return nested;
        }
        return null;
    }

    /// <summary>Executa uma operação do script mostrando as etapas ao vivo e o registro completo.</summary>
    private async Task<LiveOutcome> RunLiveAsync(string operation, IReadOnlyList<string>? selectedSteps = null)
    {
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return LiveOutcome.NotStarted; }
        var (title, icon, description) = OperationInfo(operation);
        PageTitle.Text = title;
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        // O catálogo tem nomes mais claros que os do script; a execução continua casando pelo nome original
        string StepTitle(string name) => OptTweak(operation, name)?.Name ?? name;

        // ---------- Agora: a etapa atual em destaque, quanto falta e há quanto tempo roda ----------
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        // SFC/DISM podem levar muito tempo ou travar: a operação pode ser interrompida
        var cancel = IconButton(Glyphs.Cancel, "Cancelar");
        cancel.Margin = new Thickness(16, 0, 0, 0); cancel.VerticalAlignment = VerticalAlignment.Top;
        cancel.Click += (_, _) => { if (ConfirmCancelOperation()) cancel.IsEnabled = false; };
        DockPanel.SetDock(cancel, Dock.Right); top.Children.Add(cancel);
        var chip = OutlineChip(icon, 36); chip.VerticalAlignment = VerticalAlignment.Top; chip.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(chip, Dock.Left); top.Children.Add(chip);
        top.Children.Add(LiveText(selectedSteps is null ? description
            : operation == "reverter" ? "Desfazendo só este ajuste: " + string.Join(", ", selectedSteps) + ". O restante do backup continua guardado."
            : $"{selectedSteps.Count} ajustes selecionados. Um ponto de restauração é criado antes de qualquer alteração.", 13, "MutedBrush"));

        var now = new Grid();
        now.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        now.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var nowPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var status = Text("Em execução", 13, "TextSecondaryBrush", FontWeights.Medium);
        nowPanel.Children.Add(status);
        var current = Text("Iniciando…", 24, "TextBrush", FontWeights.SemiBold, wrap: true);
        current.Margin = new Thickness(0, 4, 0, 0); current.MaxHeight = 66; current.TextTrimming = TextTrimming.CharacterEllipsis;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(current, System.Windows.Automation.AutomationLiveSetting.Polite);
        nowPanel.Children.Add(current);
        var summary = Text("Preparando a execução", 13, "MutedBrush", wrap: true); summary.Margin = new Thickness(0, 6, 0, 0);
        nowPanel.Children.Add(summary);
        now.Children.Add(nowPanel);
        var readings = new StackPanel { Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
        var percent = Text("", 48, "TextBrush", FontWeights.Medium);
        percent.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        percent.HorizontalAlignment = HorizontalAlignment.Right; percent.Visibility = Visibility.Collapsed;
        readings.Children.Add(percent);
        var elapsed = Text("00:00", 13, "MutedBrush");
        elapsed.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        elapsed.HorizontalAlignment = HorizontalAlignment.Right;
        readings.Children.Add(elapsed);
        Grid.SetColumn(readings, 1); now.Children.Add(readings);
        var progress = new ProgressBar { IsIndeterminate = true, Height = 16, Maximum = 100, Margin = new Thickness(0, 16, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(progress, title);

        // Contadores: avisos e falhas só aparecem quando existem
        var okCount = 0; var failCount = 0; var warnCount = 0;
        var counters = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var okPill = Pill("Concluídos: 0", "Success"); var failPill = Pill("Falhas: 0", "Danger"); var warnPill = Pill("Avisos: 0", "Warning");
        foreach (var p in new[] { failPill, warnPill, okPill }) { p.Margin = new Thickness(0, 0, 8, 0); p.Visibility = Visibility.Collapsed; counters.Children.Add(p); }
        void UpdateCounters()
        {
            foreach (var (pill, label, count) in new[] { (okPill, "Concluídos", okCount), (failPill, "Falhas", failCount), (warnPill, "Avisos", warnCount) })
            {
                ((TextBlock)pill.Child).Text = $"{label}: {count}";
                pill.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        var headPanel = new StackPanel();
        headPanel.Children.Add(top); headPanel.Children.Add(now); headPanel.Children.Add(progress); headPanel.Children.Add(counters);
        var headCard = HomeCard(headPanel, "HeroBrush"); headCard.Padding = new Thickness(AppearanceService.Space(24));
        root.Children.Add(headCard);

        // Resultado: preenchido no fim, com as falhas primeiro
        var resultHost = new StackPanel();
        root.Children.Add(resultHost);

        // ---------- Etapas: feito, em andamento e o que falta ----------
        var steps = new List<LiveStep>();
        var stepsList = new StackPanel();
        var stepsScroll = new ScrollViewer { Content = stepsList, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var emptySteps = LiveText("As etapas aparecem aqui assim que a execução começa.", 13, "MutedBrush");
        emptySteps.Margin = new Thickness(0, 4, 0, 4);
        var remaining = Text("Aguardando", 13, "MutedBrush");
        var stepsPanel = new StackPanel();
        stepsPanel.Children.Add(emptySteps); stepsPanel.Children.Add(stepsScroll);
        var stepsCard = HomeCard(stepsPanel); stepsCard.Padding = new Thickness(12);
        var stepsSection = new StackPanel();
        stepsSection.Children.Add(OptGroupTitle("Etapas", null, remaining)); stepsSection.Children.Add(stepsCard);
        root.Children.Add(stepsSection);

        // ---------- Registro detalhado: tudo o que o script escreveu, recolhido até alguém pedir ----------
        var lines = new ObservableCollection<OutputLine>();
        var output = new ListBox { ItemsSource = lines, Height = 380, ItemTemplate = OutputLineTemplate() };
        VirtualizingPanel.SetIsVirtualizing(output, true);
        var logCard = HomeCard(output); logCard.Padding = new Thickness(8); logCard.Margin = new Thickness(0, 0, 0, 16); logCard.Visibility = Visibility.Collapsed;
        var logActions = new StackPanel { Orientation = Orientation.Horizontal };
        var copy = GhostButton("Copiar resultado", Glyphs.Copy); copy.Margin = new Thickness(0, 0, 4, 0);
        copy.Click += (_, _) => CopyText(string.Join(Environment.NewLine, lines.Select(l => l.Text)), "Resultado copiado para a área de transferência.");
        var toggleLog = GhostButton("Mostrar", Glyphs.ChevronDown); toggleLog.Margin = new Thickness(0);
        logActions.Children.Add(copy); logActions.Children.Add(toggleLog);
        root.Children.Add(OptGroupTitle("Registro detalhado", null, logActions));
        root.Children.Add(logCard);
        void ShowLog(bool open)
        {
            logCard.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (toggleLog.Content is StackPanel { Children: [TextBlock arrow, TextBlock label] })
            {
                arrow.Text = open ? Glyphs.ChevronUp : Glyphs.ChevronDown;
                label.Text = open ? "Ocultar" : "Mostrar";
            }
            System.Windows.Automation.AutomationProperties.SetName(toggleLog, Tr(open ? "Ocultar" : "Mostrar") + ": " + Tr("Registro detalhado"));
            if (open) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ScrollLogToEnd(force: true));
        }
        toggleLog.Click += (_, _) => ShowLog(logCard.Visibility != Visibility.Visible);
        ShowLog(false);

        // Rola só a lista interna: ScrollIntoView/BringIntoView também rolariam a página inteira
        void ScrollLogToEnd(bool force = false)
        {
            if (logCard.Visibility != Visibility.Visible || FindVisualChild<ScrollViewer>(output) is not { } viewer) return;
            if (force || viewer.VerticalOffset >= viewer.ScrollableHeight - 40) viewer.ScrollToEnd();
        }
        void ScrollToStep(LiveStep step) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!stepsList.IsAncestorOf(step.Row) || stepsSection.Visibility != Visibility.Visible || stepsScroll.ViewportHeight <= 0) return;
            var y = step.Row.TranslatePoint(new Point(0, 0), stepsList).Y;
            stepsScroll.ScrollToVerticalOffset(Math.Max(0, y - stepsScroll.ViewportHeight / 3));
        });

        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        ContentScroll.ScrollToTop();

        // ---------- Estado das etapas ----------
        void SetState(LiveStep step, LiveStepState state, string? label = null)
        {
            step.State = state;
            var (tone, glyph, text) = state switch
            {
                LiveStepState.Running => ("Accent", null, "Em andamento"),
                LiveStepState.Done => ("Success", Glyphs.Check, "Concluída"),
                LiveStepState.Failed => ("Danger", Glyphs.Cancel, "Falhou"),
                LiveStepState.NotRun => ("Muted", Glyphs.Stop, "Não executada"),
                _ => ("Muted", (string?)null, "Na fila"),
            };
            StopSpinner(step.Marker.Child);
            step.Marker.Child = state == LiveStepState.Running ? Spinner(11, "AccentBrush") : glyph is null ? null : GlyphIcon(glyph, 10, tone + "Brush");
            step.Marker.SetResourceReference(Border.BorderBrushProperty, state == LiveStepState.Pending ? "BorderBrush" : tone + "Brush");
            if (state is LiveStepState.Pending or LiveStepState.NotRun) step.Marker.Background = Brushes.Transparent;
            else step.Marker.SetResourceReference(Border.BackgroundProperty, tone + "SoftBrush");
            step.Title.SetResourceReference(TextBlock.ForegroundProperty, state is LiveStepState.Pending or LiveStepState.NotRun ? "MutedBrush" : "TextBrush");
            step.Title.FontWeight = state == LiveStepState.Running ? FontWeights.SemiBold : FontWeights.Normal;
            step.Status.Text = label ?? text;
            step.Status.SetResourceReference(TextBlock.ForegroundProperty, tone + "Brush");
            if (state == LiveStepState.Running) { step.Row.SetResourceReference(Border.BackgroundProperty, "PanelHoverBrush"); ScrollToStep(step); }
            else step.Row.Background = Brushes.Transparent;
        }

        LiveStep AddStep(string name, bool prep)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var marker = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center };
            grid.Children.Add(marker);
            var nameText = LiveText(StepTitle(name), 13, "MutedBrush"); nameText.Margin = new Thickness(12, 0, 12, 0);
            Grid.SetColumn(nameText, 1); grid.Children.Add(nameText);
            var state = LiveText("", 12, "MutedBrush");
            Grid.SetColumn(state, 2); grid.Children.Add(state);
            var row = new Border { Child = grid, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 2) };
            stepsList.Children.Add(row);
            var step = new LiveStep { Name = name, Prep = prep, Row = row, Marker = marker, Title = nameText, Status = state };
            steps.Add(step);
            SetState(step, LiveStepState.Pending);
            emptySteps.Visibility = Visibility.Collapsed;
            return step;
        }

        void AddGroup(string activity)
        {
            var label = LiveText(ActivityTitle(activity), 12, "MutedBrush", bold: true);
            label.Margin = new Thickness(2, stepsList.Children.Count == 0 ? 2 : 14, 0, 6);
            stepsList.Children.Add(label);
        }

        var hasPlan = false;
        var lastLine = "";
        LiveStep? Running() => steps.FirstOrDefault(s => s.State == LiveStepState.Running);
        void UpdateProgress()
        {
            var main = steps.Where(s => !s.Prep).ToList();
            var finished = main.Count(s => s.State is LiveStepState.Done or LiveStepState.Failed);
            var left = main.Count - finished;
            var running = Running();
            current.Text = running is null ? (lastLine.Length > 0 ? lastLine : current.Text) : StepTitle(running.Name);
            if (hasPlan && main.Count > 0)
            {
                var value = finished * 100.0 / main.Count;
                progress.IsIndeterminate = false;
                progress.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(value, TimeSpan.FromMilliseconds(AppearanceService.AnimationsEnabled ? 350 : 0)) { EasingFunction = Motion.Ease });
                percent.Visibility = Visibility.Visible;
                percent.Text = $"{(int)Math.Round(value)}%";
                summary.Text = $"{finished} de {main.Count} etapas · faltam {left}";
                remaining.Text = left == 0 ? "Nada na fila" : left == 1 ? "Falta 1" : $"Faltam {left}";
            }
            else if (main.Count > 0)
            {
                summary.Text = finished == 1 ? "1 etapa concluída" : $"{finished} etapas concluídas";
                remaining.Text = summary.Text;
            }
            else if (running is { Prep: true }) summary.Text = "Preparando: ponto de restauração antes de qualquer alteração";
        }

        void HandleMarker(LiveMarker marker)
        {
            if (marker.Kind == "plan")
            {
                var prep = marker.Activity == PrepActivity;
                if (!prep) hasPlan = true;
                if (marker.Steps.Count == 0) return;
                AddGroup(marker.Activity);
                foreach (var name in marker.Steps) AddStep(name, prep);
            }
            else
            {
                var name = marker.Steps[0];
                // Etapa anterior sem linha de resultado: terminou sem falha
                if (Running() is { } previous) SetState(previous, LiveStepState.Done);
                var step = steps.FirstOrDefault(s => s.State == LiveStepState.Pending && s.Name == name) ?? AddStep(name, prep: false);
                SetState(step, LiveStepState.Running);
                if (_operationCts is not { IsCancellationRequested: true }) OperationStatus.Text = name;
            }
            UpdateProgress();
        }

        void HandleLine(OutputLine line)
        {
            lines.Add(line);
            if (line.Tone == "Success") okCount++;
            else if (line.Tone == "Danger") failCount++;
            else if (line.Tone == "Warning") warnCount++;
            UpdateCounters();
            ScrollLogToEnd();
            lastLine = line.Text;
            // Resultado da etapa em andamento: "[OK] nome", "[!!] nome (falhou...)" ou "[FALHA] nome: erro"
            if (Running() is { } running && (line.Text == running.Name || line.Text.StartsWith(running.Name + " (", StringComparison.Ordinal) || line.Text.StartsWith(running.Name + ":", StringComparison.Ordinal)))
            {
                if (line.Tone == "Success") SetState(running, LiveStepState.Done);
                else if (line.Tone == "Danger") { running.Failure = FailureReason(line.Text[running.Name.Length..]); SetState(running, LiveStepState.Failed); }
            }
            UpdateProgress();
        }

        var clock = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => elapsed.Text = clock.Elapsed.ToString(@"mm\:ss");
        timer.Start();

        var failed = false;
        var failure = "";
        var cancelled = false;
        var report = new Progress<string>(raw =>
        {
            if (ParseLiveMarker(raw) is { } marker) { HandleMarker(marker); return; }
            if (ClassifyLine(raw) is not { } line) return;
            if (!cancelled) OperationStatus.Text = line.Text;
            HandleLine(line);
        });
        try
        {
            await ExecuteTrackedAsync(title, async token =>
            {
                try
                {
                    await (_liveSource is { } simulated ? simulated(operation, selectedSteps, report, token) : _powershell.RunAsync(operation, selectedSteps, report, token));
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    throw;
                }
                catch (Exception ex)
                {
                    failed = true;
                    failure = ex.Message;
                    throw;
                }
            });
        }
        finally { timer.Stop(); clock.Stop(); }
        cancel.Visibility = Visibility.Collapsed;
        elapsed.Text = clock.Elapsed.ToString(@"mm\:ss");

        // Fecha a lista: o que estava rodando e o que ficou na fila
        foreach (var step in steps.Where(s => s.State is LiveStepState.Running or LiveStepState.Pending).ToList())
        {
            if (step.State == LiveStepState.Running)
                SetState(step, cancelled ? LiveStepState.NotRun : failed ? LiveStepState.Failed : LiveStepState.Done, cancelled ? "Interrompida" : null);
            else SetState(step, LiveStepState.NotRun);
        }
        var stepFailures = steps.Count(s => s.State == LiveStepState.Failed);
        var tone = cancelled || failed || failCount > 0 || stepFailures > 0 ? "Warning" : "Success";
        var finalText = cancelled ? "Cancelado" : failed || failCount > 0 || stepFailures > 0 ? "Concluído com falhas" : "Concluído";
        UpdateProgress();
        var mainSteps = steps.Where(s => !s.Prep).ToList();
        var reached = mainSteps.Count == 0 ? 0 : mainSteps.Count(s => s.State is LiveStepState.Done or LiveStepState.Failed) * 100.0 / mainSteps.Count;
        progress.BeginAnimation(RangeBase.ValueProperty, null);
        progress.IsIndeterminate = false;
        progress.Value = !cancelled && !failed ? 100 : reached;
        if (percent.Visibility == Visibility.Visible) percent.Text = $"{(int)Math.Round(progress.Value)}%";
        current.Text = finalText;
        var done = steps.Count(s => s.State == LiveStepState.Done);
        summary.Text = steps.Count == 0 ? $"Tempo total: {elapsed.Text}"
            : $"{done} concluídas · {stepFailures} com falha · {steps.Count(s => s.State == LiveStepState.NotRun)} não executadas · {elapsed.Text}";
        remaining.Text = finalText;
        status.Text = tone == "Success" ? "Terminou sem falhas" : cancelled ? "Interrompida por você" : "Terminou, mas confira as falhas";
        status.SetResourceReference(TextBlock.ForegroundProperty, tone + "Brush");
        progress.SetResourceReference(ForegroundProperty, tone == "Success" ? "AccentBrush" : "WarningBrush");
        // Sem etapas anunciadas (diagnósticos, verificação de corrupção), o registro é o resultado
        if (steps.Count == 0) { stepsSection.Visibility = Visibility.Collapsed; ShowLog(true); }

        // Falhas primeiro, com o motivo; sem etapa identificada, valem as linhas de falha do registro
        var problems = steps.Where(s => s.State == LiveStepState.Failed).Select(s => (Title: StepTitle(s.Name), Reason: s.Failure)).ToList();
        if (problems.Count == 0) problems = lines.Where(l => l.Tone == "Danger").Take(5).Select(l => (Title: l.Text, Reason: "")).ToList();
        if (problems.Count == 0 && failed) problems.Add((title, failure));
        if (problems.Count > 0)
        {
            resultHost.Children.Add(OptGroupTitle("O que falhou", "O motivo completo está no registro detalhado."));
            resultHost.Children.Add(RowList(problems.Select(problem =>
            {
                var row = BenchRow(Glyphs.Error, problem.Title, problem.Reason);
                ((TextBlock)row.Children[0]).SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                return row;
            })));
            RiseIn(resultHost);
        }

        // Ação seguinte. A principal é tentar de novo só o que falhou (o script aceita a lista de etapas); sem falha, voltar
        var next = new List<Button>();
        if (operation is "padrao" or "gamer" or "gamerservicos" or "debloat" or "reverter")
        {
            var history = IconButton(Glyphs.History, "Ver backup e reversão"); history.Click += History_Click;
            next.Add(history);
        }
        // Se a execução inteira parou, o que ficou na fila também roda de novo. Sem etapa para repetir (falhou antes de
        // começar, ou uma ferramenta sem etapas), repete o pedido original; a reversão recomeça pelo Histórico, que relê o backup
        var failedSteps = mainSteps.Where(s => s.State == LiveStepState.Failed || (failed && s.State == LiveStepState.NotRun)).Select(s => s.Name).ToList();
        var retrySteps = !cancelled && failedSteps.Count > 0 && operation is "padrao" or "gamer" or "gamerservicos" or "debloat" or "inteligente";
        var retryAll = !cancelled && !retrySteps && failed && operation != "reverter" && mainSteps.All(s => s.State != LiveStepState.Done);
        var canRetry = retrySteps || retryAll;
        var back = IconButton(Glyphs.ArrowLeft, "Voltar às otimizações", primary: !canRetry);
        back.Click += (_, _) => NavigateTo("optimization");
        next.Add(back);
        if (canRetry)
        {
            var retry = IconButton(Glyphs.Refresh, retryAll ? "Tentar de novo" : "Tentar as falhas de novo", primary: true);
            retry.Click += async (_, _) => await RunLiveAsync(operation, retryAll ? selectedSteps : failedSteps);
            next.Add(retry);
        }
        var nextText = Text(retryAll ? "A execução parou antes de concluir uma etapa. Tentar de novo repete o mesmo pedido."
            : retrySteps ? failed ? "Rodam de novo as etapas que falharam e as que não chegaram a rodar." : "Só as etapas que falharam rodam de novo."
            : tone == "Success" ? "Tudo pronto."
            : failed && operation == "reverter" ? "A reversão não terminou. Abra o Histórico para tentar de novo com o que ficou no backup."
            : "Confira o registro antes de continuar.", 13, "TextSecondaryBrush", wrap: true);
        nextText.VerticalAlignment = VerticalAlignment.Center;
        root.Children.Add(OptPin(ActionBar(nextText, next.ToArray())));
        // Verificação: o que o catálogo sabe ler é conferido no Windows, não só pela saída do script
        if (!cancelled && selectedSteps is { Count: > 0 } && operation is "padrao" or "gamer" or "debloat")
            await AppendLiveVerificationAsync(root, operation, selectedSteps);
        return cancelled ? LiveOutcome.Cancelled : failed || failCount > 0 || stepFailures > 0 ? LiveOutcome.CompletedWithFailures : LiveOutcome.Completed;
    }
}
