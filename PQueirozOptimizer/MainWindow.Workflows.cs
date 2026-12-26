using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;
using PQueirozOptimizer.Models;

namespace PQueirozOptimizer;

/// <summary>Operações: execução com progresso, interruptores ligados a ações, revisão das etapas e prévia da limpeza.</summary>
public partial class MainWindow
{
    private readonly ObservableCollection<string> _activity = new();
    private static string AppVersion => "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");
    private static readonly string SnapshotDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OtimizadorPC", "Snapshots");

    private CancellationTokenSource? _operationCts;
    /// <summary>
    /// Uma alteração de sistema por vez (Personalizar, Apps), compartilhada entre redesenhos da página:
    /// uma página recriada não pode gravar o mesmo ajuste enquanto a gravação anterior ainda roda.
    /// </summary>
    private static readonly SemaphoreSlim _systemTweakGate = new(1, 1);
    private static int _pendingSystemMutations;
    private static int PendingSystemMutations => Volatile.Read(ref _pendingSystemMutations);
    private bool _closeAfterOperation;

    /// <summary>
    /// Liga um interruptor a uma ação (true = ligou, false = desligou). A ação roda uma vez por clique e o
    /// interruptor fica bloqueado enquanto ela roda. Se falhar (ou outra operação estiver em andamento), ele
    /// volta ao estado anterior SEM disparar a ação de novo — antes, a volta disparava a ação oposta, que
    /// também falhava e voltava de novo, até o app fechar com estouro de pilha.
    /// </summary>
    private void BindActionToggle(CheckBox check, Func<bool, Task<bool>> apply, Action? after = null)
    {
        var busy = false;
        async void Changed(bool value)
        {
            if (busy) return; // a própria volta abaixo: ignora
            busy = true;
            var wasFocusable = check.Focusable;
            check.IsHitTestVisible = false;
            check.Focusable = false;
            Interlocked.Increment(ref _pendingSystemMutations);
            var ok = false;
            try { ok = await apply(value); }
            catch (Exception ex) { _log.Write("ERROR", "Não foi possível concluir a ação: " + ex.Message); }
            finally
            {
                if (!ok) check.IsChecked = !value;
                busy = false;
                check.Focusable = wasFocusable;
                check.IsHitTestVisible = true;
                Interlocked.Decrement(ref _pendingSystemMutations);
            }
            if (after != null) AfterToggleAnimation(after);
        }
        check.Checked += (_, _) => Changed(true);
        check.Unchecked += (_, _) => Changed(false);
    }

    /// <summary>Redesenha a página só depois da animação do interruptor; antes, ele era trocado por um novo sem animar.</summary>
    private void AfterToggleAnimation(Action action)
    {
        if (!AppearanceService.AnimationsEnabled) { action(); return; }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    /// <summary>Redesenha parte da página mantendo a posição da rolagem (sem isso ela volta ao topo).</summary>
    private void KeepScroll(Action rebuild)
    {
        var offset = ContentScroll.VerticalOffset;
        rebuild();
        ContentScroll.UpdateLayout();
        ContentScroll.ScrollToVerticalOffset(offset);
    }

    /// <summary>Troca a etiqueta de estado de uma linha do <see cref="ChoiceRow"/> no lugar, sem redesenhar a página.</summary>
    private static void SetChoiceRowPill(CheckBox check, string text, string tone)
    {
        if (check.Content is not Grid grid || grid.Children.OfType<StackPanel>().FirstOrDefault(p => Grid.GetColumn(p) == 1) is not { Children.Count: > 0 } badges) return;
        var last = badges.Children.Count - 1;
        var pill = Pill(text, tone);
        if (text.Length == 0) pill.Visibility = Visibility.Collapsed;
        pill.Margin = ((FrameworkElement)badges.Children[last]).Margin;
        // Remover e inserir: a troca direta pelo índice dispara "o índice especificado já está em uso" no WPF
        badges.Children.RemoveAt(last);
        badges.Children.Insert(last, pill);
    }

    /// <summary>Executa com progresso, cancelamento e notificação. Retorna true só se terminou sem erro.</summary>
    /// <param name="pending">Depois de terminar: null = tudo certo; texto = terminou, mas com algo a conferir (nunca vira "Concluído").</param>
    private async Task<bool> ExecuteTrackedAsync(string title, Func<CancellationToken, Task> action, Func<string?>? pending = null)
    {
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return false; }
        _operationRunning = true;
        BeginShutdownGuard(title);
        using var cts = new CancellationTokenSource();
        _operationCts = cts;
        OperationProgress.Visibility = Visibility.Visible;
        OperationStatus.Text = title;
        ShowOperationChip("Em execução");
        try
        {
            await action(cts.Token);
            _snapshot = null;
            if (pending?.Invoke() is { } note)
            {
                OperationStatus.Text = note;
                ShowOperationChip("Verificar resultado");
                ShowToast(title, note, "Warning");
                return true;
            }
            OperationStatus.Text = title + " — concluído. Confira os resultados na atividade.";
            ShowOperationChip("Concluído");
            ShowToast(title, "Concluído", "Success");
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            _snapshot = null;
            OperationStatus.Text = title + " — cancelado. O que já foi aplicado aparece no Histórico.";
            ShowOperationChip("Cancelado");
            ShowToast(title, "Cancelado", "Warning");
        }
        catch (Exception ex)
        {
            _log.Write("ERROR", ex.Message);
            OperationStatus.Text = ex.Message;
            ShowOperationChip("Verificar resultado");
            ShowToast(title, ex.Message, "Danger");
        }
        finally
        {
            _operationRunning = false; _operationCts = null; OperationProgress.Visibility = Visibility.Collapsed;
            EndShutdownGuard();
            // O usuário pediu para fechar durante a operação: fecha assim que ela termina de ser cancelada
            if (_closeAfterOperation) Close();
        }
        return false;
    }

    /// <summary>Confirma com o usuário e cancela a operação em andamento.</summary>
    private bool ConfirmCancelOperation()
    {
        if (_operationCts is not { IsCancellationRequested: false } cts) return false;
        if (Msg("Cancelar a operação agora? O que já foi aplicado continua registrado no backup e pode ser revertido no Histórico.",
                "Cancelar operação", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
        // A operação pode ter terminado enquanto a pergunta estava aberta
        if (_operationCts != cts) return false;
        OperationStatus.Text = "Cancelando...";
        cts.Cancel();
        return true;
    }

    /// <summary>Linha selecionável (checkbox) com título, descrição e etiqueta de impacto (vazia = sem etiqueta).</summary>
    private Border ChoiceRow(CheckBox check, string title, string detail, string pill, string tone, string? riskPill = null, string riskTone = "Success")
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel();
        var t = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        text.Children.Add(t);
        if (!string.IsNullOrWhiteSpace(detail))
        {
            var d = new TextBlock { Text = detail, FontSize = 13, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            d.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            text.Children.Add(d);
        }
        grid.Children.Add(text);
        var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        if (riskPill != null) { var risk = Pill(riskPill, riskTone); risk.Margin = new Thickness(0, 0, 6, 0); badges.Children.Add(risk); }
        // Texto vazio = sem selo; o lugar continua reservado para SetChoiceRowPill
        var state = Pill(pill, tone);
        if (pill.Length == 0) state.Visibility = Visibility.Collapsed;
        badges.Children.Add(state);
        Grid.SetColumn(badges, 1); grid.Children.Add(badges);
        check.Content = grid;
        check.SetResourceReference(StyleProperty, "SwitchCheckBox");
        check.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        check.Margin = new Thickness(0);

        var row = new Border { Child = check, Padding = new Thickness(20, 12, 20, 12), Margin = new Thickness(0, 0, 0, 2) };
        row.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        // Linhas coladas (2 px entre elas) leem como uma lista só; a marcada fica um degrau acima
        void Highlight()
        {
            var on = check.IsChecked == true;
            row.SetResourceReference(Border.BackgroundProperty, on ? "PanelHoverBrush" : "CardBgBrush");
        }
        check.Checked += (_, _) => Highlight();
        check.Unchecked += (_, _) => Highlight();
        // A linha inteira funciona como área de clique
        row.MouseLeftButtonUp += (_, e) => { if (check.IsEnabled && e.OriginalSource == row) check.IsChecked = check.IsChecked != true; };
        Highlight();
        return row;
    }

    /// <summary>Barra fixa no rodapé da lista com resumo à esquerda e ações à direita.</summary>
    private Border ActionBar(UIElement summary, params Button[] buttons)
    {
        var dock = new DockPanel { LastChildFill = true };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in buttons) { b.Margin = new Thickness(8, 0, 0, 0); actions.Children.Add(b); }
        DockPanel.SetDock(actions, Dock.Right);
        // Em janela estreita os botões descem para a linha de baixo, em vez de espremer o resumo ou sair da tela
        dock.SizeChanged += (_, _) =>
        {
            var stacked = buttons.Length > 0 && buttons.Sum(b => b.DesiredSize.Width) + 200 > dock.ActualWidth;
            DockPanel.SetDock(actions, stacked ? Dock.Bottom : Dock.Right);
            actions.Margin = new Thickness(0, stacked ? 8 : 0, 0, 0);
        };
        dock.Children.Add(actions);
        dock.Children.Add(summary);
        var bar = new Border { Child = dock, Padding = new Thickness(20, 12, 12, 12), Margin = new Thickness(0, 12, 0, 8) };
        bar.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        bar.SetResourceReference(Border.BackgroundProperty, "HeroBrush");
        bar.BorderThickness = new Thickness(1);
        bar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return bar;
    }

    /// <summary>A mesma barra no pé de um card: um fio em cima no lugar da caixa (nada de caixa dentro de caixa).</summary>
    private Border CardActions(UIElement summary, params Button[] buttons)
    {
        var bar = ActionBar(summary, buttons);
        bar.Background = null;
        bar.CornerRadius = new CornerRadius(0);
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        bar.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        bar.Padding = new Thickness(0, AppearanceService.Space(16), 0, 0); bar.Margin = new Thickness(0, AppearanceService.Space(8), 0, 0);
        return bar;
    }

    // ================= Peças das telas de Otimizar =================
    // Mais de uma quando uma tela assíncrona termina depois de a pessoa sair dela: só vale a que está na página
    private readonly List<(FrameworkElement Bar, Action Place)> _optPins = new();
    private bool _optPinHooked;

    /// <summary>Texto com partes variáveis: traduz o modelo ("{0} de {1}") e só depois preenche.</summary>
    private static string OptFmt(string pattern, params object[] args) => string.Format(Tr(pattern), args);

    /// <summary>
    /// Prende uma barra ao pé da área visível enquanto a lista rola; no fim da página ela fica no lugar normal.
    /// Quem recebe o foco pelo teclado rola até aparecer acima da barra, nunca atrás dela.
    /// </summary>
    private Border OptPin(FrameworkElement bar)
    {
        var shift = new TranslateTransform();
        var inner = new Border { Child = bar, RenderTransform = shift };
        inner.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
        // O bloco de fora fica livre para a animação de entrada da página, que troca o RenderTransform
        var outer = new Border { Child = inner };
        Panel.SetZIndex(outer, 10);
        void Place()
        {
            if (!ContentHost.IsAncestorOf(outer)) return;
            var entering = (outer.RenderTransform as TranslateTransform)?.Y ?? 0;
            var bottom = outer.TranslatePoint(new Point(0, outer.ActualHeight), ContentHost).Y - entering;
            shift.Y = ContentScroll.ViewportHeight <= 0 ? 0 : Math.Min(0, ContentScroll.VerticalOffset + ContentScroll.ViewportHeight - bottom);
        }
        outer.SizeChanged += (_, _) => Place();
        outer.Loaded += (_, _) => Place();
        _optPins.RemoveAll(p => !ContentHost.IsAncestorOf(p.Bar));
        _optPins.Add((outer, Place));
        if (!_optPinHooked)
        {
            _optPinHooked = true;
            ContentScroll.ScrollChanged += (_, _) => { foreach (var pin in _optPins) pin.Place(); };
            ContentHost.AddHandler(RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler((_, e) =>
            {
                if (e.TargetObject is not FrameworkElement target || _optPins.FirstOrDefault(p => ContentHost.IsAncestorOf(p.Bar)).Bar is not { } pinned) return;
                if (pinned.IsAncestorOf(target)) { e.Handled = true; return; } // a barra já está na tela
                if (!e.TargetRect.IsEmpty) return;
                e.Handled = true;
                target.BringIntoView(new Rect(0, -8, Math.Max(1, target.ActualWidth), target.ActualHeight + pinned.ActualHeight + 16));
            }));
        }
        return outer;
    }

    /// <summary>Título de grupo com a explicação embaixo (quebra em telas estreitas) e uma ação opcional à direita.</summary>
    private static DockPanel OptGroupTitle(string title, string? note = null, FrameworkElement? right = null)
    {
        var dock = new DockPanel { Margin = new Thickness(0, AppearanceService.Space(20), 0, AppearanceService.Space(10)) };
        if (right != null) { right.VerticalAlignment = VerticalAlignment.Center; right.Margin = new Thickness(16, 0, 0, 0); DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text(title, 16, "TextBrush", FontWeights.SemiBold, wrap: true));
        if (note != null) { var n = Text(note, 13, "MutedBrush", wrap: true); n.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(n); }
        dock.Children.Add(texts);
        return dock;
    }

    /// <summary>Filtros em texto; o escolhido ganha fundo. Não usam o botão principal, que é um só por tela.</summary>
    private static WrapPanel OptChips<T>(IEnumerable<(T Key, string Text)> items, T selected, Action<T> pick)
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (key, text) in items)
        {
            var active = EqualityComparer<T>.Default.Equals(key, selected);
            var chip = new Button { Content = text };
            chip.SetResourceReference(StyleProperty, active ? "SecondaryButton" : "GhostButton");
            chip.Margin = new Thickness(0, 0, 4, 4); chip.Padding = new Thickness(12, 7, 12, 7);
            if (active) System.Windows.Automation.AutomationProperties.SetItemStatus(chip, Tr("Selecionado"));
            chip.Click += (_, _) => pick(key);
            row.Children.Add(chip);
        }
        return row;
    }

    /// <summary>Campo de busca com lupa e dica.</summary>
    private static Grid OptSearch(string value, string hint, Action<string> changed)
    {
        var field = new Grid();
        var box = new TextBox { Text = value, Height = 36, Padding = new Thickness(36, 0, 12, 0), VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, Tr(hint));
        var icon = GlyphIcon(Glyphs.Search, 16, "MutedBrush");
        icon.HorizontalAlignment = HorizontalAlignment.Left; icon.Margin = new Thickness(12, 0, 0, 0); icon.IsHitTestVisible = false;
        var label = Text(hint, 13, "MutedBrush");
        label.Margin = new Thickness(39, 0, 12, 0); label.VerticalAlignment = VerticalAlignment.Center; label.IsHitTestVisible = false;
        label.Visibility = value.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => { label.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; changed(box.Text); };
        field.Children.Add(box); field.Children.Add(icon); field.Children.Add(label);
        return field;
    }

    /// <summary>Topo das listas: filtros à esquerda (quebram em linhas) e busca à direita.</summary>
    private static DockPanel OptToolbar(FrameworkElement filters, FrameworkElement search)
    {
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        search.Width = 280; search.VerticalAlignment = VerticalAlignment.Top; search.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(search, Dock.Right); bar.Children.Add(search);
        bar.Children.Add(filters);
        return bar;
    }

    /// <summary>Coluna de textos de uma <see cref="BenchRow"/> (título e detalhe).</summary>
    private static StackPanel OptRowTexts(Grid row) => row.Children.OfType<StackPanel>().First(p => Grid.GetColumn(p) == 1);

    /// <summary>Marca o título (e o detalhe) da linha como dado do sistema, que o tradutor não toca.</summary>
    private static Grid OptSystemRow(Grid row, bool detail = false)
    {
        var texts = OptRowTexts(row).Children.OfType<TextBlock>().ToList();
        texts[0].Tag = Translator.SystemDataTag;
        if (detail && texts.Count > 1) texts[1].Tag = Translator.SystemDataTag;
        return row;
    }

    /// <summary>Troca o ícone da linha por um número de passo em fonte mono.</summary>
    private static Grid OptNumberedRow(int number, string title, string detail, params FrameworkElement[] right)
    {
        var row = BenchRow(Glyphs.Check, title, detail, right);
        if (row.Children[0] is TextBlock mark)
        {
            mark.Text = number.ToString(); mark.FontSize = 14; mark.TextAlignment = TextAlignment.Center; mark.Tag = Translator.SystemDataTag;
            mark.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            mark.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        }
        return row;
    }

    /// <summary>Informação curta com ícone, título e texto que quebra (risco, backup, reversão).</summary>
    private static Grid OptFact(string glyph, string brush, string title, string text)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 16, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = GlyphIcon(glyph, 18, brush); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 1, 10, 0);
        grid.Children.Add(icon);
        var texts = new StackPanel();
        texts.Children.Add(Text(title, 13, "TextBrush", FontWeights.Medium, wrap: true));
        var body = Text(text, 13, "MutedBrush", wrap: true); body.Margin = new Thickness(0, 2, 0, 0);
        texts.Children.Add(body);
        Grid.SetColumn(texts, 1); grid.Children.Add(texts);
        return grid;
    }

    /// <summary>Grupo de uma lista com busca: título, card e as linhas com o texto em que a busca procura.</summary>
    private sealed record OptListGroup(FrameworkElement Title, FrameworkElement Body, List<(StackPanel Host, Border? Rule, string Text)> Rows);

    /// <summary>Monta um grupo filtrável. Com fio, as linhas ficam num card só; sem fio, ficam soltas (ChoiceRow).</summary>
    private static OptListGroup OptGroup(FrameworkElement title, IEnumerable<(UIElement Row, string Text)> rows, bool ruled = true)
    {
        var stack = new StackPanel();
        var list = new List<(StackPanel, Border?, string)>();
        foreach (var (row, text) in rows)
        {
            var host = new StackPanel();
            var rule = ruled ? Hairline() : null;
            if (rule != null) { rule.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible; host.Children.Add(rule); }
            host.Children.Add(row);
            stack.Children.Add(host);
            list.Add((host, rule, text));
        }
        if (!ruled) return new OptListGroup(title, stack, list);
        var card = HomeCard(stack);
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(4), AppearanceService.Space(20), AppearanceService.Space(4));
        return new OptListGroup(title, card, list);
    }

    /// <summary>Aplica a busca aos grupos (sem diferenciar acentos) e devolve quantas linhas sobraram.</summary>
    private static int OptFilter(IEnumerable<OptListGroup> groups, string query)
    {
        var total = 0;
        foreach (var group in groups)
        {
            var shown = 0;
            foreach (var (host, rule, text) in group.Rows)
            {
                var match = MatchesSearch(text, query);
                host.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (!match) continue;
                if (rule != null) rule.Visibility = shown == 0 ? Visibility.Collapsed : Visibility.Visible;
                shown++;
            }
            group.Title.Visibility = group.Body.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
            total += shown;
        }
        return total;
    }

    /// <summary>Ajuste do catálogo que corresponde a uma etapa do script (nome claro, efeitos e reversão), se houver.</summary>
    private static TweakDefinition? OptTweak(string operation, string step)
    {
        var catalog = operation == "gamerservicos" ? "gamer" : operation;
        return TweakCatalog.All.FirstOrDefault(t => t.Operation == catalog && t.Step == step) ?? TweakCatalog.All.FirstOrDefault(t => t.Step == step);
    }

    private async Task PrepareOperationAsync(string operation)
    {
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
        try
        {
            if (operation == "quickclean") { await ShowCleanPreviewAsync(); return; }
            if (operation == "reverter") { NavigateTo("history"); return; }
            var steps = _powershell.GetSteps(operation);
            if (steps.Count == 0)
            {
                await RunLiveAsync(operation);
                return;
            }
            PageTitle.Text = "Revisar ajustes";
            PageBadge.Visibility = Visibility.Visible;
            PageBadgeText.Text = $"{steps.Count} ajustes disponíveis";
            var root = new StackPanel();

            var back = GhostButton("Voltar às otimizações", Glyphs.ArrowLeft);
            back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(-12, 0, 0, 8);
            back.Click += (_, _) => NavigateTo("optimization");
            root.Children.Add(back);

            // Risco, backup e reversão antes da lista
            var intro = new StackPanel();
            intro.Children.Add(SectionHeader(OperationInfo(operation).Title, "Marque só o que quer mudar. Nada é aplicado até você clicar em Aplicar selecionados."));
            var facts = Responsive(new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -16, 0) }, 190, 3);
            facts.Children.Add(OptFact(Glyphs.Shield, "TextSecondaryBrush", "Antes de mudar", "Um ponto de restauração é criado primeiro. Se ele falhar, nada é alterado."));
            facts.Children.Add(OptFact(Glyphs.Undo, "TextSecondaryBrush", "Para desfazer", "Energia, registro e serviços têm backup: use a reversão no Histórico."));
            facts.Children.Add(OptFact(Glyphs.Warning, "WarningBrush", "O que não volta", "Aplicativos e arquivos removidos não são desfeitos pelo backup. Eles têm o selo Não reversível."));
            intro.Children.Add(facts);
            var hidden = Text("Alguns ajustes só valem depois de reiniciar o Windows. Os que não se aplicam a este PC ficam ocultos.", 13, "MutedBrush", wrap: true);
            hidden.Margin = new Thickness(0, 4, 0, 0);
            intro.Children.Add(hidden);
            root.Children.Add(HomeCard(intro));

            var checks = new List<CheckBox>();
            foreach (var (risk, groupTitle, note) in new[]
            {
                (StepRisk.Safe, "Seguros", "Mudanças pequenas, com pouca chance de efeito colateral."),
                (StepRisk.Moderate, "Moderados", "Pode mudar algum comportamento do Windows; revise antes."),
                (StepRisk.High, "Arriscados", "Pode desligar algo que você usa; aplique só se souber que não precisa."),
            })
            {
                var group = steps.Where(s => s.Risk == risk).ToList();
                if (group.Count == 0) continue;
                var groupChecks = new List<CheckBox>();
                var rows = new StackPanel();
                foreach (var step in group)
                {
                    var tweak = OptTweak(operation, step.Name);
                    var detail = new List<string>();
                    if (tweak != null)
                    {
                        detail.Add(Tr(tweak.Description));
                        if (!tweak.SideEffects.StartsWith("Nenhum", StringComparison.Ordinal)) detail.Add(Tr("Efeitos colaterais") + ": " + Tr(tweak.SideEffects));
                    }
                    if (step.Effect == StepEffect.Irreversible) detail.Add(Tr("Remove arquivos ou aplicativos: não é desfeito pela reversão."));
                    else if (step.Effect == StepEffect.OneOff) detail.Add(Tr("Não altera configurações, então não precisa de backup."));
                    var (pill, tone) = step.Effect switch
                    {
                        StepEffect.Irreversible => ("Não reversível", "Warning"),
                        StepEffect.OneOff => ("Ação pontual", "Info"),
                        _ => ("", "Info"),
                    };
                    var check = new CheckBox { Tag = step.Name, IsChecked = false };
                    checks.Add(check); groupChecks.Add(check);
                    rows.Children.Add(ChoiceRow(check, tweak?.Name ?? step.Name, string.Join("\n", detail), pill, tone, tweak?.RequiresReboot == true ? "Requer reiniciar" : null, "Info"));
                }
                var mark = GhostButton("Marcar grupo");
                mark.Click += (_, _) => { var all = groupChecks.All(c => c.IsChecked == true); foreach (var c in groupChecks) c.IsChecked = !all; };
                System.Windows.Automation.AutomationProperties.SetName(mark, Tr("Marcar grupo") + ": " + Tr(groupTitle));
                root.Children.Add(OptGroupTitle(groupTitle, note, mark));
                root.Children.Add(rows);
            }

            var selectedLabel = Text("Nenhum ajuste selecionado", 14, "TextBrush", FontWeights.Medium, wrap: true);
            var selectedNote = Text("", 13, "MutedBrush", wrap: true);
            selectedNote.Margin = new Thickness(0, 2, 0, 0);
            var summaryPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            summaryPanel.Children.Add(selectedLabel); summaryPanel.Children.Add(selectedNote);
            var selectAll = IconButton(Glyphs.Check, "Selecionar todos");
            var apply = IconButton(Glyphs.Lightning, "Aplicar selecionados", primary: true);
            // Na ordem do script, não na dos grupos da tela
            List<OperationStep> Selected()
            {
                var names = checks.Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToHashSet();
                return steps.Where(s => names.Contains(s.Name)).ToList();
            }
            void Refresh()
            {
                var selected = Selected();
                apply.IsEnabled = selected.Count > 0;
                selectedLabel.Text = selected.Count == 0 ? "Nenhum ajuste selecionado" : $"{selected.Count} de {checks.Count} ajustes selecionados";
                var parts = new List<string>();
                void Count(string pattern, int n) { if (n > 0) parts.Add(OptFmt(pattern, n)); }
                Count("arriscados: {0}", selected.Count(s => s.Risk == StepRisk.High));
                Count("não reversíveis: {0}", selected.Count(s => s.Effect == StepEffect.Irreversible));
                Count("pedem reinício: {0}", selected.Count(s => OptTweak(operation, s.Name)?.RequiresReboot == true));
                selectedNote.Text = string.Join(" · ", parts);
                selectedNote.Visibility = parts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            foreach (var check in checks) { check.Checked += (_, _) => Refresh(); check.Unchecked += (_, _) => Refresh(); }
            Refresh();
            selectAll.Click += (_, _) => { var all = checks.All(c => c.IsChecked == true); foreach (var c in checks) c.IsChecked = !all; };
            apply.Click += async (_, _) =>
            {
                var selected = Selected();
                // Arriscados e não reversíveis pedem confirmação própria, mesmo vindo de "Selecionar todos"
                if (ConfirmationSummary(selected) is { } summary &&
                    Msg(summary, "Confirmar ajustes", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                await RunLiveAsync(operation, selected.Select(s => s.Name).ToArray());
            };
            root.Children.Add(OptPin(ActionBar(summaryPanel, selectAll, apply)));
            ContentHost.Children.Clear(); ContentHost.Children.Add(root);
            ContentScroll.ScrollToTop();
        }
        catch (Exception ex) { _log.Write("ERROR", ex.Message); OperationStatus.Text = ex.Message; }
    }

    /// <summary>Texto da confirmação extra, ou null se nenhum ajuste escolhido é arriscado ou sem volta.</summary>
    internal static string? ConfirmationSummary(IEnumerable<OperationStep> selected)
    {
        var list = selected.ToList();
        var risky = list.Where(s => s.Risk == StepRisk.High).Select(s => s.Name).ToList();
        var permanent = list.Where(s => s.Effect == StepEffect.Irreversible).Select(s => s.Name).ToList();
        if (risky.Count == 0 && permanent.Count == 0) return null;
        var parts = new List<string>();
        if (risky.Count > 0) parts.Add("Arriscados (podem desligar algo que você usa):\n• " + string.Join("\n• ", risky));
        if (permanent.Count > 0) parts.Add("Não reversíveis (a reversão não desfaz):\n• " + string.Join("\n• ", permanent));
        return string.Join("\n\n", parts) + "\n\nAplicar mesmo assim?";
    }

    private async Task ShowCleanPreviewAsync()
    {
        PageTitle.Text = "Limpeza rápida";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        root.Children.Add(LoadingRows("Analisando arquivos temporários..."));
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        ContentScroll.ScrollToTop();
        var analyzed = await ExecuteTrackedAsync("Analisar temporários", async token =>
        {
            var categories = await _cleaner.AnalyzeAsync(token);
            root.Children.Clear();

            var totalBytes = categories.Sum(c => c.Bytes);
            var (reading, readingValue) = Reading("Pode ser liberado", $"{totalBytes / 1048576d:N1}", "MB", 30);
            var hero = Lead("Escolha o que apagar", "Arquivos alterados nas últimas 48 horas, links e itens sem acesso são preservados. A exclusão é permanente.", reading);
            root.Children.Add(hero);

            var choices = new List<(CheckBox Check, CleanCategory Category)>();
            var rows = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var category in categories)
            {
                var check = new CheckBox { IsChecked = category.Count > 0 && !category.OptIn, IsEnabled = category.Count > 0 };
                var detail = category.IsRecycleBin ? $"{category.Count} itens · esvaziada de uma vez, em todas as unidades" : $"{category.Count} arquivos · {category.Root}";
                rows.Children.Add(ChoiceRow(check, category.Name, detail, $"{category.Bytes / 1048576d:N1} MB", category.Count > 0 ? "Accent" : "Muted"));
                choices.Add((check, category));
            }
            root.Children.Add(rows);
            var total = Text("", 14, "TextBrush", FontWeights.Medium, wrap: true);
            total.VerticalAlignment = VerticalAlignment.Center;
            var clean = DangerButton(Glyphs.Delete, "Excluir selecionados");
            void Refresh()
            {
                var selected = choices.Where(c => c.Check.IsChecked == true).ToList();
                total.Text = $"Selecionado: {selected.Sum(c => c.Category.Bytes) / 1048576d:N1} MB";
                clean.IsEnabled = selected.Any(c => c.Category.Count > 0);
            }
            foreach (var (check, _) in choices) { check.Checked += (_, _) => Refresh(); check.Unchecked += (_, _) => Refresh(); }
            Refresh();
            clean.Click += async (_, _) =>
            {
                if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
                var chosen = choices.Where(c => c.Check.IsChecked == true).Select(c => c.Category).ToList();
                if (Msg(OptFmt("Excluir {0} itens ({1} MB)?", chosen.Sum(c => c.Count).ToString("N0"), (chosen.Sum(c => c.Bytes) / 1048576d).ToString("N1")) + "\n\n• " + string.Join("\n• ", chosen.Select(c => Tr(c.Name))) +
                        "\n\n" + Tr("A exclusão é permanente: não dá para desfazer."), "Limpeza rápida", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                SetBusy(clean, true);
                foreach (var (check, _) in choices) check.IsEnabled = false;
                try
                {
                    await ExecuteTrackedAsync("Limpeza de temporários", async token =>
                    {
                        var selected = choices.Where(c => c.Check.IsChecked == true).Select(c => c.Category).ToArray();
                        var before = selected.Sum(c => c.Bytes);
                        var result = await _cleaner.CleanAsync(selected, new Progress<string>(s => OperationStatus.Text = s), token);
                        total.Text = $"Previsto: {before / 1048576d:N1} MB → liberado: {result.BytesFreed / 1048576d:N1} MB · {result.Removed} removidos · {result.Ignored} preservados";
                        if (reading.Children[0] is TextBlock caption) caption.Text = "Liberado";
                        readingValue.Text = $"{result.BytesFreed / 1048576d:N1}";
                        _log.Write("INFO", total.Text);
                    });
                }
                finally
                {
                    // A análise ficou velha: para limpar de novo é preciso analisar outra vez
                    SetBusy(clean, false);
                    clean.IsEnabled = false;
                }
            };
            var again = IconButton(Glyphs.Refresh, "Analisar de novo");
            again.Click += async (_, _) => { if (!_operationRunning) await ShowCleanPreviewAsync(); };
            root.Children.Add(OptPin(ActionBar(total, again, clean)));
        });
        // Falha ou cancelamento: a tela não pode ficar carregando para sempre
        if (!analyzed && ContentHost.Children.Contains(root) && root.Children.Count == 1)
        {
            root.Children.Clear();
            root.Children.Add(ErrorState("A análise não terminou", "Nada foi apagado. O motivo está na barra de estado e no Histórico.", () => _ = ShowCleanPreviewAsync()));
        }
    }
}
