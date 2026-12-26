using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Modo Turbo: analisa o segundo plano (só leitura), mostra o que será aliviado e quanto usa, liga com um clique e
/// devolve tudo. As regras de proteção estão em <see cref="TurboGuard"/>; a restauração, em <see cref="TurboService"/>.
/// </summary>
public partial class MainWindow
{
    private TurboAnalysis? _turboAnalysis;
    private IReadOnlyList<XrayFinding>? _turboXray;
    private bool _turboServicesReady, _turboLoading, _turboShowAll, _turboShowProtected;
    private string? _turboError;
    private readonly Dictionary<string, TurboAction> _turboPrograms = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _turboServices = new(StringComparer.OrdinalIgnoreCase);
    private bool _turboPlan = true, _turboForce, _turboReopen = true, _turboEndWithGame = true;
    private TurboService Turbo => TurboService.Default(_log);

    private void ShowTurbo()
    {
        PageTitle.Text = "Modo Turbo";
        var journal = Turbo.Load();
        PageBadge.Visibility = journal is null ? Visibility.Collapsed : Visibility.Visible;
        PageBadgeText.Text = journal?.RecoveryPending == true ? "Restauração pendente" : "Turbo ligado";
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        root.Children.Add(journal is null ? TurboStartCard() : TurboActiveCard(journal));
        if (journal is null && _turboAnalysis is { } analysis)
        {
            root.Children.Add(TurboProgramsCard(analysis));
            root.Children.Add(TurboOptionsCard(analysis));
        }
        if (_turboXray is { } xray) root.Children.Add(TurboXrayCard(xray));
        if (journal is null && _turboAnalysis is { } a) root.Children.Add(TurboProtectedCard(a));

        void OnChanged() => Dispatcher.BeginInvoke(() => { if (_currentPage == "turbo" && root.IsLoaded) { _turboAnalysis = null; ShowTurbo(); } });
        TurboSession.Changed += OnChanged;
        root.Unloaded += (_, _) => TurboSession.Changed -= OnChanged;
        if (journal is null && _turboAnalysis is null && !_turboLoading && _turboError is null) _ = AnalyzeTurboAsync();
    }

    private async Task AnalyzeTurboAsync()
    {
        _turboLoading = true; _turboError = null;
        if (_currentPage == "turbo") KeepScroll(ShowTurbo);
        try
        {
            var service = Turbo;
            var (analysis, xray) = await Task.Run(() => { var a = service.Analyze(); return (a, GameXray.Evaluate(GameXray.Read(a.Measure, a.EcoDisabledBySystem))); });
            // Quem o usuário já tinha escolhido continua como ele deixou; só os novos recebem a sugestão
            foreach (var item in analysis.Items) _turboPrograms.TryAdd(item.Key, item.Suggested ? TurboAction.Eco : TurboAction.None);
            if (!_turboServicesReady) foreach (var s in analysis.Services.Where(s => s.Service.Default && !s.HasRunningDependents)) _turboServices.Add(s.Service.Name);
            _turboServicesReady = true;
            _turboAnalysis = analysis; _turboXray = xray;
        }
        catch (Exception ex) { _log.Write("ERROR", "Modo Turbo: a análise falhou: " + ex); _turboError = ex.Message; }
        finally { _turboLoading = false; }
        if (_currentPage == "turbo") KeepScroll(ShowTurbo);
    }

    private static string Mb(double mb) => mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0} MB";

    private (int Programs, double Mb, double Cpu) TurboSelection()
    {
        var chosen = _turboAnalysis?.Items.Where(i => _turboPrograms.GetValueOrDefault(i.Key) != TurboAction.None).ToList() ?? new();
        return (chosen.Count, chosen.Sum(i => i.Mb), chosen.Sum(i => i.Cpu));
    }

    /// <summary>Leituras do PC lado a lado, no mesmo formato do Início.</summary>
    private static WrapPanel TurboReadings(params (string Label, string Value, string? Unit)[] items)
    {
        var row = new WrapPanel { Margin = new Thickness(0, AppearanceService.Space(4), 0, AppearanceService.Space(16)) };
        foreach (var (label, value, unit) in items)
        {
            var reading = Reading(label, value, unit, 30).Panel;
            reading.MinWidth = 180; reading.Margin = new Thickness(0, 0, 32, 8);
            foreach (var text in reading.Children.OfType<TextBlock>().Concat(reading.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<TextBlock>()))) text.Tag = Translator.SystemDataTag;
            row.Children.Add(reading);
        }
        return row;
    }

    // ================= Topo =================
    private Border TurboStartCard()
    {
        var panel = new StackPanel();
        var refresh = RoundIcon(Glyphs.Refresh, "Analisar de novo", () => { _turboError = null; if (!_turboLoading) _ = AnalyzeTurboAsync(); });
        refresh.IsEnabled = !_turboLoading;
        panel.Children.Add(CardHeader(Glyphs.Speed, "", L("O PC só para o jogo", "Your PC, just for the game"), refresh, titleIsData: false));
        var intro = Raw(Label(L("Põe o segundo plano em economia, pausa serviços que podem esperar e troca o plano de energia. Ao desligar, ao fechar o jogo ou depois de uma queda, tudo volta como estava.",
            "Puts the background in efficiency mode, pauses services that can wait and switches the power plan. When you turn it off, close the game or after a crash, everything goes back as it was."), 13, true));
        intro.Margin = new Thickness(0, 10, 0, 14); intro.MaxWidth = 760; intro.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(intro);
        if (TurboSession.LastNotice is { } notice) panel.Children.Add(TurboNotice("Success", Tr(notice)));
        if (_turboError is { } error) panel.Children.Add(TurboNotice("Danger", L("A análise falhou: ", "The analysis failed: ") + error));

        if (_turboAnalysis is { } a)
        {
            panel.Children.Add(TurboReadings(
                (L("Memória em uso", "Memory in use"), $"{a.Measure.RamUsedGb:0.0}", $"/ {a.Measure.RamTotalGb:0} GB"),
                ("CPU", $"{a.Measure.CpuPercent:0}", "%"),
                (L("Processos", "Processes"), a.Measure.Processes.ToString(), null)));
        }
        var start = IconButton(Glyphs.Rocket2, L("Ligar Turbo", "Turn Turbo on"), primary: true);
        start.IsEnabled = _turboAnalysis is not null && !_turboLoading;
        start.Click += async (_, _) => await StartTurboAsync();
        _turboSummary = Raw(Label("", 12.5, true)); _turboSummary.Margin = new Thickness(0); _turboSummary.VerticalAlignment = VerticalAlignment.Center;
        UpdateTurboSummary();
        panel.Children.Add(CardActions(_turboSummary, start));
        return Surface(panel);
    }

    private TextBlock? _turboSummary;

    private void UpdateTurboSummary()
    {
        if (_turboSummary is null) return;
        if (_turboAnalysis is null) { _turboSummary.Text = _turboLoading ? L("Analisando o que roda em segundo plano (só leitura)…", "Analyzing what runs in the background (read-only)…") : ""; return; }
        var (programs, mb, cpu) = TurboSelection();
        _turboSummary.Text = L($"{programs} {(programs == 1 ? "programa" : "programas")} usando {Mb(mb)} e {cpu:0.0}% da CPU · {_turboServices.Count} {(_turboServices.Count == 1 ? "serviço" : "serviços")}", $"{programs} {(programs == 1 ? "program" : "programs")} using {Mb(mb)} and {cpu:0.0}% CPU · {_turboServices.Count} {(_turboServices.Count == 1 ? "service" : "services")}");
    }

    private FrameworkElement TurboNotice(string tone, string text)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var dot = StatusDot(tone); dot.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
        var label = Raw(Label(text, 12.5)); label.Margin = new Thickness(0); row.Children.Add(label);
        return row;
    }

    private async Task StartTurboAsync()
    {
        var closing = _turboAnalysis!.Items.Where(i => i.Verdict == TurboVerdict.Allowed && _turboPrograms.GetValueOrDefault(i.Key) == TurboAction.Close).ToList();
        if (closing.Count > 0 && MessageBox.Show(L("Estes programas serão fechados:", "These programs will be closed:") + "\n\n" + string.Join("\n", closing.Select(c => "• " + c.Name)) + "\n\n" + L("Salve o que precisar antes. Continuar?", "Save what you need first. Continue?"),
                "Turbo", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        // Só o que está na tela agora: uma escolha antiga de um programa que saiu da lista não vale
        var shown = _turboAnalysis;
        var programs = shown.Items.Where(i => _turboPrograms.GetValueOrDefault(i.Key) != TurboAction.None).ToDictionary(i => i.Key, i => _turboPrograms[i.Key], StringComparer.OrdinalIgnoreCase);
        var services = shown.Services.Select(s => s.Service.Name).Where(_turboServices.Contains).ToList();
        var choice = new TurboChoice(programs, services, _turboPlan, _turboForce, _turboReopen, _turboEndWithGame);
        var progress = new Progress<string>(line => { OperationStatus.Text = Tr(line); _log.Write("INFO", line); });
        var service = Turbo;
        var ok = await ExecuteTrackedAsync("Ligando o Modo Turbo", async token => await Task.Run(() => service.Start(choice, progress, token), token));
        // Observa mesmo sem desligar sozinho: um jogo aberto por um programa em economia precisa sair da prioridade baixa
        var endWithGame = _turboEndWithGame;
        if (ok && service.Native is LiveTurboSystem live) TurboSession.Watch(service, () => endWithGame && live.AnyGameRunning());
        if (_currentPage == "turbo") ShowTurbo();
    }

    private async Task StopTurboAsync()
    {
        TurboSession.StopWatching();
        var service = Turbo;
        var progress = new Progress<string>(line => { OperationStatus.Text = Tr(line); _log.Write("INFO", line); });
        await ExecuteTrackedAsync("Devolvendo tudo como estava", async _ =>
        {
            var pending = await Task.Run(() => service.Stop(progress));
            if (pending.Count > 0) throw new InvalidOperationException("Parte do que o Turbo mudou ainda não voltou. Tente devolver de novo.");
        });
        _turboAnalysis = null;
        if (_currentPage == "turbo") ShowTurbo();
    }

    private Border TurboActiveCard(TurboJournal journal)
    {
        var panel = new StackPanel();
        panel.Children.Add(CardHeader(Glyphs.Speed, "", journal.RecoveryPending ? L("Falta devolver uma parte", "Something still needs restoring") : L("Ligado", "On"),
            Pill(journal.RecoveryPending ? "Restauração pendente" : L("Ativo", "Active"), journal.RecoveryPending ? "Warning" : "Success"), titleIsData: false));
        var since = Raw(Label(L("Desde ", "Since ") + journal.StartedAtUtc.ToLocalTime().ToString("t") + (journal.EndWithGame ? L(". Quando o jogo fechar, tudo volta sozinho.", ". When the game closes, everything goes back by itself.") : "."), 13, true));
        since.Margin = new Thickness(0, 10, 0, 14); panel.Children.Add(since);

        if (journal is { Before: { } before, After: { } after })
        {
            panel.Children.Add(TurboReadings(
                (L("Memória em uso", "Memory in use"), $"{after.RamUsedGb:0.0}", "GB · " + L("antes ", "was ") + $"{before.RamUsedGb:0.0}"),
                ("CPU", $"{after.CpuPercent:0}", "% · " + L("antes ", "was ") + $"{before.CpuPercent:0}"),
                (L("Processos", "Processes"), after.Processes.ToString(), L("antes ", "was ") + before.Processes)));
            var note = Raw(Label(L("Medido no PC inteiro, antes e logo depois. Economia muda quem usa a CPU primeiro, então o total pode quase não mudar; a RAM só cai ao fechar programas. Para saber o efeito no jogo, compare o 1% low em Overlay › Partidas.",
                "Measured on the whole PC, before and right after. Efficiency mode changes who gets the CPU first, so the total may barely change; RAM only drops when programs close. To see the effect in the game, compare the 1% low in Overlay › Matches."), 12, true));
            note.Margin = new Thickness(0, 10, 0, 14); panel.Children.Add(note);
        }

        void Group(string kind, string title)
        {
            var items = journal.Changes.Where(c => c.Kind == kind && c.State is (TurboChange.Applied or TurboChange.Pending)).ToList();
            if (items.Count == 0) return;
            var names = items.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(g => kind == TurboChange.Service ? Tr(TurboGuard.Services.FirstOrDefault(s => s.Name == g.Key)?.Title ?? g.Key) : g.Key);
            var head = Raw(Label(title, 13)); head.FontWeight = FontWeights.SemiBold; head.Margin = new Thickness(0, 4, 0, 2); panel.Children.Add(head);
            var list = Raw(Label(string.Join(" · ", names), 12.5, true)); list.Margin = new Thickness(0, 0, 0, 8); panel.Children.Add(list);
        }
        Group(TurboChange.Eco, L("Em economia", "In efficiency mode"));
        Group(TurboChange.Close, L("Fechados", "Closed"));
        Group(TurboChange.Service, L("Serviços pausados", "Paused services"));
        if (journal.Changes.Any(c => c.Kind == TurboChange.Plan && c.State is (TurboChange.Applied or TurboChange.Pending))) panel.Children.Add(Raw(Label(L("Plano de energia de desempenho", "Performance power plan"), 13)));
        foreach (var skipped in journal.Changes.Where(c => c.State is TurboChange.Skipped && c.Note is not null)) panel.Children.Add(TurboNotice("Info", skipped.Name + ": " + Tr(skipped.Note!)));

        var stop = IconButton(Glyphs.Undo, L("Devolver tudo como estava", "Put everything back"), primary: true);
        stop.Click += async (_, _) => await StopTurboAsync();
        var summary = Raw(Label(L("Fechar o Qrztweaks também devolve tudo.", "Closing Qrztweaks also puts everything back."), 12.5, true)); summary.Margin = new Thickness(0); summary.VerticalAlignment = VerticalAlignment.Center;
        panel.Children.Add(CardActions(summary, stop));
        return Surface(panel);
    }

    // ================= Programas =================
    private Border TurboProgramsCard(TurboAnalysis analysis)
    {
        const int Few = 10;
        var panel = new StackPanel();
        panel.Children.Add(CardHeader(Glyphs.Apps, "", L("O que está usando o PC agora", "What is using your PC now"), null, titleIsData: false));
        var intro = Raw(Label(L("Economia deixa o programa aberto, mas o jogo passa na frente. Fechar libera a memória; o app pede com educação e nunca força uma janela que esteja perguntando se quer salvar.",
            "Efficiency keeps the program open, but the game goes first. Close frees its memory; the app asks politely and never forces a window that is asking you to save."), 12.5, true));
        intro.Margin = new Thickness(0, 8, 0, 12); panel.Children.Add(intro);
        if (analysis.EcoDisabledBySystem) panel.Children.Add(TurboNotice("Warning", L("O Power Throttling está desligado neste PC: vale só a prioridade menor, não o modo de economia. Veja o Raio-X abaixo.", "Power Throttling is off on this PC: only the lower priority applies, not efficiency mode. See the X-ray below.")));
        if (analysis.Items.Count == 0) panel.Children.Add(EmptyState(Glyphs.Check, L("Nada pesado em segundo plano", "Nothing heavy in the background"), L("O que está aberto usa pouco ou é protegido.", "What is open uses little or is protected.")));
        var first = true;
        foreach (var item in _turboShowAll ? analysis.Items : analysis.Items.Take(Few))
        {
            var action = _turboPrograms.GetValueOrDefault(item.Key);
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
            var canClose = item.Verdict == TurboVerdict.Allowed;
            // Uma escolha só por programa: deixar como está, pôr em economia ou fechar
            var labels = canClose ? new[] { L("Manter", "Keep"), L("Economia", "Efficiency"), L("Fechar", "Close") } : new[] { L("Manter", "Keep"), L("Economia", "Efficiency") };
            FrameworkElement right = Segmented(labels, action == TurboAction.Close ? 2 : action == TurboAction.Eco ? 1 : 0,
                i => { _turboPrograms[item.Key] = i == 2 ? TurboAction.Close : i == 1 ? TurboAction.Eco : TurboAction.None; KeepScroll(ShowTurbo); });
            System.Windows.Automation.AutomationProperties.SetName(right, item.Name);
            right.Margin = new Thickness(12, 0, 0, 0); right.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(right, Dock.Right); row.Children.Add(right);
            var texts = new StackPanel();
            var name = Raw(Label(item.Name, 13.5)); name.FontWeight = FontWeights.SemiBold; name.Margin = new Thickness(0);
            var usage = Raw(Label($"{Mb(item.Mb)} · {item.Cpu:0.0}% CPU · {item.Processes.Count} {(item.Processes.Count == 1 ? L("processo", "process") : L("processos", "processes"))}" + (item.Reason.Length > 0 ? " · " + Tr(item.Reason) : "") + (item.UsingAudio ? " · " + L("usando som agora", "using audio now") : ""), 12, true)); usage.Margin = new Thickness(0, 1, 0, 0);
            texts.Children.Add(name); texts.Children.Add(usage);
            texts.ToolTip = item.Path; texts.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(texts);
            if (!first) panel.Children.Add(Hairline());
            first = false;
            panel.Children.Add(row);
        }
        if (analysis.Items.Count > Few)
        {
            var more = ChevronButton(_turboShowAll ? L("Mostrar menos", "Show less") : L($"Mostrar todos ({analysis.Items.Count})", $"Show all ({analysis.Items.Count})"));
            more.Click += (_, _) => { _turboShowAll = !_turboShowAll; KeepScroll(ShowTurbo); };
            panel.Children.Add(more);
        }
        return Surface(panel);
    }

    // ================= Serviços e opções =================
    private Border TurboOptionsCard(TurboAnalysis analysis)
    {
        var panel = new StackPanel();
        panel.Children.Add(CardHeader(Glyphs.Services, "", L("O que mais o Turbo faz", "What else Turbo does"), null, titleIsData: false));
        panel.Children.Add(new Border { Height = AppearanceService.Space(10) });
        CheckBox Option(string title, string detail, bool value, Action<bool> set, bool enabled = true)
        {
            var texts = new StackPanel();
            var t = Label(title, 13.5); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0);
            var d = Label(detail, 12, true); d.Margin = new Thickness(0, 1, 0, 0);
            texts.Children.Add(t); texts.Children.Add(d);
            var box = new CheckBox { Content = texts, IsChecked = value && enabled, IsEnabled = enabled, Margin = new Thickness(0, 10, 0, 10) };
            box.SetResourceReference(StyleProperty, "SwitchCheckBox");
            box.Checked += (_, _) => { set(true); UpdateTurboSummary(); };
            box.Unchecked += (_, _) => { set(false); UpdateTurboSummary(); };
            if (panel.Children.Count > 2) panel.Children.Add(Hairline());
            panel.Children.Add(box);
            return box;
        }
        foreach (var s in analysis.Services)
            Option(s.Service.Title, s.HasRunningDependents ? "Outro serviço em uso depende dele, então não pode ser pausado." : s.Service.Description, _turboServices.Contains(s.Service.Name), v => { if (v) _turboServices.Add(s.Service.Name); else _turboServices.Remove(s.Service.Name); }, !s.HasRunningDependents);
        Option("Plano de energia de desempenho", analysis.PowerPlanTarget is null ? analysis.PowerPlanNote ?? "" : "O plano atual volta ao desligar o Turbo.", _turboPlan, v => _turboPlan = v, analysis.PowerPlanTarget is not null);
        Option("Desligar o Turbo quando o jogo fechar", "Reconhece os jogos da Biblioteca e dos Perfis.", _turboEndWithGame, v => _turboEndWithGame = v);
        Option("Reabrir o que foi fechado", "Ao devolver tudo, abre de novo os programas que o Turbo fechou.", _turboReopen, v => _turboReopen = v);
        Option("Encerrar o que não tem janela", "Vale só para os marcados com Fechar que continuarem rodando escondidos depois do pedido.", _turboForce, v => _turboForce = v);
        return Surface(panel);
    }

    // ================= Raio-X =================
    private Border TurboXrayCard(IReadOnlyList<XrayFinding> findings)
    {
        var panel = new StackPanel();
        var attention = findings.Count(f => f.Tone == XrayTone.Attention);
        panel.Children.Add(CardHeader(Glyphs.Diagnostic, "", attention == 0 ? L("Raio-X do jogo: nada segurando este PC", "Game X-ray: nothing holding the game back on this PC") : L("Raio-X do jogo: o que pode segurar este PC", "Game X-ray: what may hold the game back on this PC"),
            attention == 0 ? null : Pill(L($"{attention} para ver", $"{attention} to check"), "Warning"), titleIsData: false));
        panel.Children.Add(new Border { Height = AppearanceService.Space(10) });
        foreach (var f in findings)
        {
            if (panel.Children.Count > 2) panel.Children.Add(Hairline());
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
            if (f.Link is { } link && f.Tone != XrayTone.Good)
            {
                var open = ChevronButton(L("Abrir no Windows", "Open in Windows")); open.Margin = new Thickness(12, 0, 0, 0);
                open.Click += (_, _) => OpenUrl(link);
                DockPanel.SetDock(open, Dock.Right); row.Children.Add(open);
            }
            var dot = StatusDot(f.Tone switch { XrayTone.Good => "Success", XrayTone.Attention => "Warning", _ => "Muted" });
            dot.Margin = new Thickness(0, 6, 10, 0); dot.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = Label(f.Title, 13.5); t.Margin = new Thickness(0); if (f.Tone != XrayTone.Good) t.FontWeight = FontWeights.SemiBold; texts.Children.Add(t);
            if (f.Detail.Length > 0) { var d = Label(f.Detail, 12, true); d.Margin = new Thickness(0, 1, 0, 0); texts.Children.Add(d); }
            row.Children.Add(texts);
            panel.Children.Add(row);
        }
        return Surface(panel);
    }

    // ================= Protegidos =================
    private Border TurboProtectedCard(TurboAnalysis analysis)
    {
        var panel = new StackPanel();
        var toggle = ChevronButton(_turboShowProtected ? L("Esconder", "Hide") : L("Ver lista", "See list"));
        toggle.Click += (_, _) => { _turboShowProtected = !_turboShowProtected; KeepScroll(ShowTurbo); };
        panel.Children.Add(CardHeader(Glyphs.Shield, "", L($"{analysis.Protected.Count} programas que o Turbo nunca toca", $"{analysis.Protected.Count} programs Turbo never touches"), toggle, titleIsData: false));
        var intro = Raw(Label(L("Windows, segurança, anti-cheats, áudio, drivers, jogos, voz, transmissão, terminais e trabalho não salvo.", "Windows, security, anti-cheats, audio, drivers, games, voice, streaming, terminals and unsaved work."), 12.5, true));
        intro.Margin = new Thickness(0, 8, 0, 0); panel.Children.Add(intro);
        if (_turboShowProtected)
            foreach (var group in analysis.Protected.GroupBy(p => p.Reason).OrderBy(g => g.Key))
            {
                var head = Raw(Label(Tr(group.Key), 13)); head.FontWeight = FontWeights.SemiBold; head.Margin = new Thickness(0, 12, 0, 2); panel.Children.Add(head);
                var names = Raw(Label(string.Join(" · ", group.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n)), 12, true)); names.Margin = new Thickness(0); panel.Children.Add(names);
            }
        return Surface(panel);
    }
}
