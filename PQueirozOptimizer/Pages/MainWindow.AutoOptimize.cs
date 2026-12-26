using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Telas do "Otimizar agora" e do "Desfazer tudo": leitura, lista para confirmar, andamento e resultado. As decisões
/// ficam em <see cref="AutoOptimizer"/> e <see cref="UndoAll"/>; aqui só se mostra o que eles devolvem.
/// </summary>
public partial class MainWindow
{
    private enum AutoStage { Idle, Reading, Ready, Running, Finished, Failed }

    private AutoStage _autoStage, _undoStage;
    private AutoPlan? _autoPlan;
    private AutoBlock? _autoBlock, _undoBlock;
    private AutoResult? _autoResult;
    private string _autoError = "", _undoError = "", _undoCurrent = "";
    private readonly Dictionary<string, AutoStepState> _autoSteps = new();
    private readonly Dictionary<string, Border> _autoMarks = new();
    private TextBlock? _undoCurrentText;
    private UndoPlan? _undoPlan;
    private UndoResult? _undoResult;
    private AutoOptimizer? _autoEngine;
    private UndoAll? _undoEngine;

    // Um por janela: é ele que recusa um segundo clique durante a execução
    private LiveAutoSystem LiveSystem() => new(_log, _powershell, _cleaner,
        ReadSnapshotAsync, ConfirmRefreshRateAsync);
    private AutoOptimizer AutoEngine => _autoEngine ??= new AutoOptimizer(LiveSystem());
    private UndoAll UndoEngine => _undoEngine ??= new UndoAll(LiveSystem());

    // ================= Otimizar agora =================

    /// <summary>Clique no Início: lê o PC de novo e mostra a lista. Nada muda até a confirmação.</summary>
    private void StartAutoOptimize()
    {
        if (_autoStage is not (AutoStage.Running or AutoStage.Reading)) _autoStage = AutoStage.Idle;
        NavigateTo("auto");
    }

    private void ShowAuto()
    {
        PageTitle.Text = "Otimizar agora";
        PageBadge.Visibility = Visibility.Collapsed;
        if (_autoStage == AutoStage.Idle) _ = ReadAutoAsync();
        else RenderAuto();
    }

    private void RefreshAuto() { if (_currentPage == "auto") RenderAuto(); }

    private async Task ReadAutoAsync()
    {
        _autoStage = AutoStage.Reading; _autoResult = null; _autoPlan = null; _autoBlock = null;
        RenderAuto();
        try
        {
            var engine = AutoEngine;
            _autoBlock = await Task.Run(engine.Blocked);
            if (_autoBlock is null) _autoPlan = await engine.PrepareAsync();
            _autoStage = AutoStage.Ready;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _log.Write("ERROR", "Otimizar agora: " + ex.Message); _autoError = ex.Message; _autoStage = AutoStage.Failed; }
        RefreshAuto();
    }

    private async Task RunAutoAsync()
    {
        if (_autoStage != AutoStage.Ready || _autoPlan is not { Items.Count: > 0 } plan) return;
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
        _autoStage = AutoStage.Running; _autoSteps.Clear();
        RenderAuto(); ContentScroll.ScrollToTop();
        var progress = new Progress<AutoProgress>(p => { _autoSteps[p.Id] = p.State; MarkAutoStep(p.Id); });
        var engine = AutoEngine;
        await ExecuteTrackedAsync("Otimizar agora", async token => _autoResult = await engine.RunAsync(plan, progress, token),
            () => _autoResult is { Clean: true } ? null : _autoResult is { Cancelled: true, Block: null } ? "Interrompido. Confira o que já mudou." : "Terminou com pendências. Confira o resultado.");
        if (_autoResult is null) { _autoError = OperationStatus.Text; _autoStage = AutoStage.Failed; }
        else _autoStage = AutoStage.Finished;
        // O que a Otimização inteligente e o Início leram antes já não vale
        _smartAnalysis = null; _smartReading = null; _snapshot = null;
        RefreshAuto();
        if (_currentPage == "auto") ContentScroll.ScrollToTop();
    }

    private void RenderAuto()
    {
        var root = new StackPanel();
        _autoMarks.Clear();
        switch (_autoStage)
        {
            case AutoStage.Reading: root.Children.Add(LoadingRows("Lendo o PC. Nada é alterado nesta etapa.")); break;
            case AutoStage.Failed: root.Children.Add(ErrorState("Não foi possível concluir", _autoError, StartAutoOptimize)); break;
            case AutoStage.Running when _autoPlan is { } plan: AutoRunning(root, plan); break;
            case AutoStage.Finished when _autoResult is { } result: AutoFinished(root, result); break;
            case AutoStage.Ready when _autoBlock is { } block: root.Children.Add(BlockLead(block, StartAutoOptimize)); break;
            case AutoStage.Ready when _autoPlan is { } plan: AutoPreview(root, plan); break;
        }
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
    }

    /// <summary>Por que não começou, com o caminho para resolver.</summary>
    private Border BlockLead(AutoBlock block, Action retry)
    {
        var again = IconButton(Glyphs.Refresh, "Tentar de novo", primary: block.Page is null);
        again.Click += (_, _) => retry();
        if (block.Page is not { } page) return Lead(block.Title, block.Detail, null, again);
        var open = IconButton(BlockGlyph(page), "Abrir " + PageTitles.GetValueOrDefault(page, page), primary: true);
        open.Click += (_, _) => NavigateTo(page);
        return Lead(block.Title, block.Detail, null, open, again);
    }

    private static string BlockGlyph(string page) => page switch { "history" => Glyphs.History, "turbo" => Glyphs.Speed, _ => Glyphs.Shield };

    private void AutoPreview(StackPanel root, AutoPlan plan)
    {
        if (plan.Items.Count == 0)
        {
            var again = IconButton(Glyphs.Refresh, "Ler de novo"); again.Click += (_, _) => StartAutoOptimize();
            root.Children.Add(Lead("Nada a fazer agora", "Os ajustes seguros que se aplicam a este PC já estão certos. Nenhum ponto de restauração foi criado.", null, again));
        }
        else
        {
            root.Children.Add(Lead(OptFmt(plan.Items.Count == 1 ? "{0} item para otimizar neste PC" : "{0} itens para otimizar neste PC", plan.Items.Count),
                "Primeiro o app cria e confere um ponto de restauração. Se ele falhar, nada muda.", null));
            root.Children.Add(OptGroupTitle("O que será feito"));
            root.Children.Add(RowList(plan.Items.Select(i => BenchRow(AutoGlyph(i.Id), i.Name, i.Detail))));
        }
        AutoExtras(root, plan.Suggestions, plan.Preserved);
        if (plan.AlreadyRight.Count > 0) { root.Children.Add(OptGroupTitle("Já estava certo")); root.Children.Add(OutcomeList(plan.AlreadyRight, Glyphs.Check, "SuccessBrush")); }
        if (plan.Items.Count == 0) return;
        var go = IconButton(Glyphs.Lightning, "Otimizar agora", primary: true); go.Click += async (_, _) => await RunAutoAsync();
        var cancel = GhostButton("Cancelar"); cancel.Click += (_, _) => NavigateTo("dashboard");
        root.Children.Add(OptPin(ActionBar(BarText("Dá para desfazer depois, menos os arquivos apagados."), cancel, go)));
    }

    private static TextBlock BarText(string text)
    {
        var block = Text(text, 13, "TextSecondaryBrush", wrap: true);
        block.VerticalAlignment = VerticalAlignment.Center;
        return block;
    }

    private static string AutoGlyph(string id) => id switch
    {
        AutoOptimizer.CleanId => Glyphs.Broom, AutoOptimizer.DisplayId => Glyphs.Monitor, AutoOptimizer.LatencyId or AutoOptimizer.CacheId => Glyphs.Game, "power.qrz" => Glyphs.Battery, _ => Glyphs.Sliders,
    };

    private void AutoRunning(StackPanel root, AutoPlan plan)
    {
        var cancel = new Button { Content = "Cancelar" }; cancel.Click += (_, _) => ConfirmCancelOperation();
        root.Children.Add(Lead("Otimizando", "Pode continuar usando o PC. Cancelar para antes do próximo item.", null, cancel));
        var tweaks = plan.Items.Where(i => TweakCatalog.Find(i.Id) != null).ToList();
        var ids = new List<string> { AutoOptimizer.RestoreStep };
        ids.AddRange(tweaks.Select(i => i.Id));
        if (tweaks.Count > 0) ids.Add(AutoOptimizer.VerifyStep);
        ids.AddRange(plan.Items.Except(tweaks).Select(i => i.Id));
        var list = RowList(ids.Select(id =>
        {
            var mark = new Border { Width = 20, Height = 20 };
            _autoMarks[id] = mark;
            return BenchRow(null, AutoOptimizer.NameOf(id), null, mark);
        }));
        list.Margin = new Thickness(0, AppearanceService.Space(16), 0, 0);
        root.Children.Add(list);
        foreach (var id in ids) MarkAutoStep(id);
    }

    private void MarkAutoStep(string id)
    {
        if (!_autoMarks.TryGetValue(id, out var mark)) return;
        StopSpinner(mark.Child);
        AutoStepState? state = _autoSteps.TryGetValue(id, out var known) ? known : null;
        mark.Child = state switch
        {
            AutoStepState.Running => Spinner(16, "TextBrush"),
            AutoStepState.Done => GlyphIcon(Glyphs.Check, 16, "SuccessBrush"),
            AutoStepState.Failed => GlyphIcon(Glyphs.Warning, 16, "WarningBrush"),
            _ => null,
        };
        System.Windows.Automation.AutomationProperties.SetName(mark, Tr(AutoOptimizer.NameOf(id)) + ": " + Tr(state switch { AutoStepState.Running => "Em andamento", AutoStepState.Done => "Concluído", AutoStepState.Failed => "Não confirmado", _ => "Na fila" }));
    }

    private void AutoFinished(StackPanel root, AutoResult result)
    {
        if (result.Block is { } block) { root.Children.Add(BlockLead(block, StartAutoOptimize)); return; }
        var facts = new List<string>();
        if (result.FreedBytes > 0) facts.Add(OptFmt("{0} MB liberados", AutoOptimizer.Megabytes(result.FreedBytes)));
        if (result.RestorePointCreated) facts.Add(Tr("Ponto de restauração criado"));
        if (result.RebootNeeded) facts.Add(Tr("Reinicie o PC para concluir"));
        var history = IconButton(Glyphs.History, "Ver no Histórico", primary: true); history.Click += (_, _) => NavigateTo("history");
        var undo = SecondaryButton(Glyphs.Undo, "Desfazer tudo"); undo.Click += (_, _) => StartUndoAll();
        var title = result.Cancelled ? Tr("Otimização interrompida")
            : result.Clean ? OptFmt(result.Confirmed.Count == 1 ? "Pronto: {0} item confirmado" : "Pronto: {0} itens confirmados", result.Confirmed.Count)
            : OptFmt("{0} de {1} itens confirmados", result.Confirmed.Count, result.Confirmed.Count + result.NotConfirmed.Count + result.NotExecuted.Count);
        root.Children.Add(Lead(title, facts.Count == 0 ? Tr("Estado lido de novo no Windows.") : string.Join(" · ", facts), null, history, undo));
        void Group(string name, IReadOnlyList<AutoOutcome> list, string glyph, string brush)
        {
            if (list.Count == 0) return;
            root.Children.Add(OptGroupTitle(name)); root.Children.Add(OutcomeList(list, glyph, brush));
        }
        Group("Não confirmados", result.NotConfirmed, Glyphs.Warning, "WarningBrush");
        Group("Não executados", result.NotExecuted, Glyphs.Info, "TextSecondaryBrush");
        Group("Confirmados", result.Confirmed, Glyphs.Check, "SuccessBrush");
        Group("Já estava certo", result.AlreadyRight, Glyphs.Check, "TextSecondaryBrush");
        AutoExtras(root, result.Suggestions, result.Preserved);
    }

    private static Border OutcomeList(IEnumerable<AutoOutcome> list, string glyph, string brush) => RowList(list.Select(o => IconRow(glyph, brush, o.Name, o.Detail)));

    private static Grid IconRow(string glyph, string brush, string title, string? detail, params FrameworkElement[] right)
    {
        var row = BenchRow(glyph, title, detail, right);
        if (row.Children[0] is TextBlock icon) icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return row;
    }

    /// <summary>Sugestões (nada é feito por elas) e o que foi preservado.</summary>
    private void AutoExtras(StackPanel root, IReadOnlyList<AutoSuggestion> suggestions, IReadOnlyList<string> preserved)
    {
        if (suggestions.Count > 0)
        {
            root.Children.Add(OptGroupTitle("Sugestões", "O app não muda estes itens sozinho."));
            root.Children.Add(RowList(suggestions.Select(s =>
            {
                var open = GhostButton("Abrir"); open.Click += (_, _) => OpenSuggestion(s.Target);
                System.Windows.Automation.AutomationProperties.SetName(open, Tr("Abrir") + ": " + Tr(s.Title));
                return BenchRow(Glyphs.Info, s.Title, s.Detail, open);
            })));
        }
        if (preserved.Count == 0) return;
        var kept = NoticeCard(OptFmt("{0}: nada foi mexido", string.Join(", ", preserved)), "Virtualização, integridade de memória e segurança do Windows ficam como estão.", "Info");
        kept.Margin = new Thickness(0, AppearanceService.Space(16), 0, 0);
        root.Children.Add(kept);
    }

    private void OpenSuggestion(string target)
    {
        if (target == "pagefile") OpenPerformanceOptions();
        else if (target.StartsWith("ms-settings:", StringComparison.Ordinal)) OpenUrl(target);
        else NavigateTo(target);
    }

    /// <summary>Opções de Desempenho do Windows (Avançado → Memória virtual), sempre a do System32.</summary>
    private void OpenPerformanceOptions()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "SystemPropertiesPerformance.exe")) { UseShellExecute = false }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { _log.Write("WARN", "Opções de Desempenho: " + ex.Message); OperationStatus.Text = ex.Message; }
    }

    // ================= Desfazer tudo =================

    private void StartUndoAll()
    {
        if (_undoStage is not (AutoStage.Running or AutoStage.Reading)) _undoStage = AutoStage.Idle;
        NavigateTo("undo");
    }

    private void ShowUndoAll()
    {
        PageTitle.Text = "Desfazer tudo";
        PageBadge.Visibility = Visibility.Collapsed;
        if (_undoStage == AutoStage.Idle) _ = ReadUndoAsync();
        else RenderUndo();
    }

    private void RefreshUndo() { if (_currentPage == "undo") RenderUndo(); }

    private async Task ReadUndoAsync()
    {
        _undoStage = AutoStage.Reading; _undoPlan = null; _undoResult = null; _undoBlock = null;
        RenderUndo();
        try
        {
            var engine = UndoEngine;
            _undoPlan = await Task.Run(engine.Read);
            if (_undoPlan.HasWork) _undoBlock = await Task.Run(engine.Blocked);
            _undoStage = AutoStage.Ready;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _log.Write("ERROR", "Desfazer tudo: " + ex.Message); _undoError = ex.Message; _undoStage = AutoStage.Failed; }
        RefreshUndo();
    }

    private async Task RunUndoAsync()
    {
        if (_undoStage != AutoStage.Ready || _undoPlan is not { HasWork: true } plan) return;
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
        _undoStage = AutoStage.Running; _undoCurrent = "";
        RenderUndo(); ContentScroll.ScrollToTop();
        var progress = new Progress<string>(title => { _undoCurrent = title; if (_undoCurrentText is { } text) text.Text = Tr(title); });
        var engine = UndoEngine;
        await ExecuteTrackedAsync("Desfazer tudo", async token => _undoResult = await engine.RunAsync(plan, progress, token),
            () => _undoResult is { Everything: true } ? null : "Nem tudo voltou. Confira o resultado.");
        if (_undoResult is { } done)
        {
            _undoStage = AutoStage.Finished;
            _log.Write(done.Everything ? "SUCCESS" : "WARN", $"Desfazer tudo: {done.Restored.Count} restaurados, {done.NotRestored.Count} não restaurados");
        }
        else { _undoError = OperationStatus.Text; _undoStage = AutoStage.Failed; }
        _smartAnalysis = null; _smartReading = null; _snapshot = null;
        RefreshUndo();
        if (_currentPage == "undo") ContentScroll.ScrollToTop();
    }

    private void RenderUndo()
    {
        var root = new StackPanel();
        _undoCurrentText = null;
        switch (_undoStage)
        {
            case AutoStage.Reading: root.Children.Add(LoadingRows("Lendo os backups. Nada é alterado nesta etapa.")); break;
            case AutoStage.Failed: root.Children.Add(ErrorState("Não foi possível concluir", _undoError, StartUndoAll)); break;
            case AutoStage.Running: UndoRunning(root); break;
            case AutoStage.Finished when _undoResult is { } result: UndoFinished(root, result); break;
            case AutoStage.Ready when _undoBlock is { } block: root.Children.Add(BlockLead(block, StartUndoAll)); break;
            case AutoStage.Ready when _undoPlan is { } plan: UndoPreview(root, plan); break;
        }
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
    }

    private void UndoPreview(StackPanel root, UndoPlan plan)
    {
        if (!plan.HasWork)
        {
            var back = IconButton(Glyphs.History, "Abrir Histórico"); back.Click += (_, _) => NavigateTo("history");
            root.Children.Add(Lead("Nada para desfazer", "Não há backup pendente que o app possa restaurar.", null, back));
        }
        else
        {
            root.Children.Add(Lead("Confira o que vai voltar", "Cada item volta ao valor guardado antes da mudança e é conferido em seguida. Uma falha não impede os outros.", null));
            root.Children.Add(OptGroupTitle("O que volta", "Inclui tudo o que o app mudou e ainda tem backup, mesmo antes da última otimização."));
            var rows = plan.Sources.Select(s => (UIElement)BenchRow(Glyphs.Undo, s.Title, s.Detail)).Concat(plan.ScriptRows.Select(r => BenchRow(Glyphs.Undo, r.Title, r.Detail))).ToList();
            if (plan.Script.State == ScriptBackupState.Unreadable) rows.Add(IconRow(Glyphs.Warning, "WarningBrush", "Backup das otimizações", "O backup não pôde ser lido e não será usado."));
            root.Children.Add(RowList(rows));
        }
        UndoLeftovers(root, plan.Permanent, plan.Elsewhere);
        if (!plan.HasWork) return;
        var go = IconButton(Glyphs.Undo, "Desfazer tudo", primary: true); go.Click += async (_, _) => await RunUndoAsync();
        var cancel = GhostButton("Cancelar"); cancel.Click += (_, _) => NavigateTo("history");
        root.Children.Add(OptPin(ActionBar(BarText(plan.ReinstallsOneDrive ? "Arquivos apagados não voltam. Aplicativos removidos também não, exceto o OneDrive, que será reinstalado." : "Arquivos temporários apagados e aplicativos removidos não voltam."), cancel, go)));
    }

    private void UndoRunning(StackPanel root)
    {
        var cancel = new Button { Content = "Cancelar" }; cancel.Click += (_, _) => ConfirmCancelOperation();
        root.Children.Add(Lead("Desfazendo", "Cancelar para antes do próximo item; o que já voltou continua como está.", Spinner(20, "TextBrush"), cancel));
        _undoCurrentText = Text(_undoCurrent, 13, "MutedBrush", wrap: true);
        _undoCurrentText.Margin = new Thickness(0, AppearanceService.Space(16), 0, 0);
        root.Children.Add(_undoCurrentText);
    }

    private void UndoFinished(StackPanel root, UndoResult result)
    {
        if (result.Block is { } block) { root.Children.Add(BlockLead(block, StartUndoAll)); return; }
        var history = IconButton(Glyphs.History, "Ver no Histórico", primary: true); history.Click += (_, _) => NavigateTo("history");
        root.Children.Add(Lead(result.Everything ? "Tudo voltou" : result.Cancelled ? "Reversão interrompida" : "Nem tudo voltou",
            result.Everything ? "Todos os itens foram conferidos no Windows." : OptFmt("{0} restaurados. Veja abaixo o que ficou.", result.Restored.Count), null, history));
        void Group(string name, IReadOnlyList<UndoRow> list, string glyph, string brush)
        {
            if (list.Count == 0) return;
            root.Children.Add(OptGroupTitle(name));
            root.Children.Add(RowList(list.Select(r => r.Page is { } page && page != "history" ? IconRow(glyph, brush, r.Title, r.Detail, PageLink(page, r.Title)) : IconRow(glyph, brush, r.Title, r.Detail))));
        }
        Group("Não restaurados", result.NotRestored, Glyphs.Warning, "WarningBrush");
        Group("Mantidos como estão", result.Informed, Glyphs.Info, "TextSecondaryBrush");
        Group("Restaurados", result.Restored, Glyphs.Check, "SuccessBrush");
        UndoLeftovers(root, result.Permanent, result.Elsewhere);
    }

    private void UndoLeftovers(StackPanel root, IReadOnlyList<string> permanent, IReadOnlyList<UndoElsewhere> elsewhere)
    {
        if (elsewhere.Count > 0)
        {
            root.Children.Add(OptGroupTitle("Desfaça na página de cada um", "Estes continuam ligados até você desfazer lá."));
            root.Children.Add(RowList(elsewhere.Select(e => BenchRow(Glyphs.Info, e.Title, Tr("Desfazer em " + e.Where), PageLink(e.Page, e.Title)))));
        }
        if (permanent.Count == 0) return;
        root.Children.Add(OptGroupTitle("Não volta"));
        root.Children.Add(RowList(permanent.Select(p => BenchRow(Glyphs.Info, p, null))));
    }

    private Button PageLink(string page, string about)
    {
        var open = GhostButton("Abrir"); open.Click += (_, _) => NavigateTo(page);
        System.Windows.Automation.AutomationProperties.SetName(open, Tr("Abrir " + PageTitles.GetValueOrDefault(page, page)) + ": " + Tr(about));
        return open;
    }
}
