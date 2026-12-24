using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Stress test de CPU e memória com conferência de erros: memória (padrão escrito e relido), WHEA e reinícios do
/// driver de vídeo durante o teste. Fica no processo (estático), então continua ao trocar de página ou de idioma.
/// </summary>
public partial class MainWindow
{
    private static readonly StressTestService Stress = new();
    private static DateTime _stressStarted;
    private static TimeSpan? _stressLimit = TimeSpan.FromMinutes(15);
    private static bool _stressCpu = true, _stressRam = true;
    private static HardwareErrors? _stressErrors;
    private static string? _stressVerdict;
    private static double _stressMaxGpuTemp;
    private DispatcherTimer? _stressTimer;
    // Vigia do teste fora da página: aplica o limite de tempo e relê o log mesmo com outra página aberta
    private static DispatcherTimer? _stressWatch;

    private static readonly (string Pt, string En, TimeSpan? Limit)[] StressDurations =
    {
        ("5 min", "5 min", TimeSpan.FromMinutes(5)), ("15 min", "15 min", TimeSpan.FromMinutes(15)), ("30 min", "30 min", TimeSpan.FromMinutes(30)),
        ("1 hora", "1 hour", TimeSpan.FromHours(1)), ("Sem limite", "No limit", null),
    };

    private void ShowStressTest()
    {
        PageTitle.Text = "Stress test";
        PageBadge.Visibility = Visibility.Collapsed;
        _stressTimer?.Stop();
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        var running = Stress.Running;

        // ---------- Painel do teste: o que carregar, por quanto tempo, e as duas leituras que importam ----------
        static StackPanel Choice(string caption, Border segmented)
        {
            segmented.HorizontalAlignment = HorizontalAlignment.Left;
            segmented.IsEnabled = !Stress.Running && !_stressStopping;
            var field = GamesField(caption, segmented);
            ((TextBlock)field.Children[0]).Tag = Translator.SystemDataTag;
            return field;
        }
        var controls = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        var load = _stressCpu && _stressRam ? 0 : _stressCpu ? 1 : _stressRam ? 2 : -1;
        controls.Children.Add(Choice(L("Intensidade", "Intensity"), Segmented(new[] { L("CPU e memória", "CPU and memory"), L("Só CPU", "CPU only"), L("Só memória", "Memory only") }, load,
            i => { _stressCpu = i != 2; _stressRam = i != 1; KeepScroll(ShowStressTest); })));
        controls.Children.Add(Choice(L("Duração", "Duration"), Segmented(StressDurations.Select(d => L(d.Pt, d.En)).ToArray(), Array.FindIndex(StressDurations, d => d.Limit == _stressLimit),
            i => { _stressLimit = StressDurations[i].Limit; KeepScroll(ShowStressTest); })));
        var uses = Text(_stressCpu && _stressRam ? L("Usa todos os núcleos da CPU e 60% da RAM livre, com conferência de erros.", "Uses every CPU core and 60% of free RAM, with error checking.")
            : _stressCpu ? L("Usa todos os núcleos da CPU. A memória não é conferida.", "Uses every CPU core. Memory isn't checked.")
            : L("Usa 60% da RAM livre, com conferência de erros.", "Uses 60% of free RAM, with error checking."), 13, "MutedBrush", wrap: true);
        uses.Tag = Translator.SystemDataTag;
        controls.Children.Add(uses);
        var gauge = Gauge(0); gauge.Margin = new Thickness(0, 16, 0, 0);
        gauge.Visibility = running && _stressLimit != null ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(gauge, L("Tempo do teste", "Test time"));
        controls.Children.Add(gauge);

        var start = IconButton(running ? Glyphs.Stop : Glyphs.Play, running ? L("Parar teste", "Stop test") : L("Iniciar teste", "Start test"), primary: true);
        start.Click += (_, _) =>
        {
            if (Stress.Running) FinishStress(L("Parado por você.", "Stopped by you."));
            else StartStress();
            KeepScroll(ShowStressTest);
        };
        if (_stressStopping) SetBusy(start, true);
        var elapsed = Reading(L("Tempo", "Time"), "--", null, 30);
        var gpuTemp = Reading(L("Temperatura da GPU", "GPU temperature"), "--", "°C", 48);
        // Mono 48 e Geist 14 têm descidas diferentes: a margem de baixo leva a unidade à mesma linha de base
        var gpuUnit = ((StackPanel)gpuTemp.Value.Parent).Children.OfType<TextBlock>().Last();
        double Descent(string font, double size) => FindResource(font) is System.Windows.Media.FontFamily f ? (f.LineSpacing - f.Baseline) * size : 0;
        gpuUnit.Margin = new Thickness(6, 0, 0, Math.Max(0, Descent("MonoFont", gpuTemp.Value.FontSize) - Descent("UiFont", gpuUnit.FontSize)));
        var maximum = Text("", 13, "MutedBrush"); maximum.Tag = Translator.SystemDataTag; gpuTemp.Panel.Children.Add(maximum);
        var readings = new StackPanel();
        elapsed.Panel.Margin = new Thickness(0, 0, 0, 16);
        readings.Children.Add(elapsed.Panel); readings.Children.Add(gpuTemp.Panel);
        root.Children.Add(GamesLead(running ? L("Teste em andamento", "Test running") : L("Teste de estabilidade", "Stability test"),
            L("Carrega a CPU em todos os núcleos e enche a memória livre com um padrão que é conferido a cada passada. Use depois de mexer em XMP/EXPO, overclock ou undervolt: um PC estável termina com zero erros de memória, zero erros WHEA e nenhum reinício do driver de vídeo.",
                "Loads every CPU core and fills free memory with a pattern that is checked on every pass. Use it after changing XMP/EXPO, an overclock or an undervolt: a stable PC finishes with zero memory errors, zero WHEA errors and no graphics driver resets."),
            readings, controls, start));

        var verdictHost = new StackPanel();
        root.Children.Add(verdictHost);

        // ---------- Limite de segurança, sempre à vista ----------
        Grid Safety(string glyph, string title, string detail) => GamesData(BenchRow(glyph, title, detail), detailToo: true);
        var warn = Safety(Glyphs.Warning, L("A temperatura não encerra o teste", "Temperature doesn't stop the test"),
            L("O app não desliga o teste por temperatura; perto do limite do fabricante, a própria CPU reduz o clock. Pare o teste se o PC esquentar demais. A temperatura da CPU não aparece: lê-la exige um driver de kernel (como o WinRing0), que o Windows Defender bloqueia por ser vulnerável. Acompanhe pelo software da placa-mãe ou pelo HWiNFO durante o teste.",
                "The app doesn't stop the test because of temperature; near the maker's limit, the CPU itself lowers its clock. Stop the test if the PC gets too hot. CPU temperature isn't shown: reading it requires a kernel driver (such as WinRing0), which Windows Defender blocks as vulnerable. Watch it in the motherboard software or HWiNFO during the test."));
        if (warn.Children[0] is TextBlock warnIcon) warnIcon.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        var limitRow = _stressLimit is { } max
            ? Safety(Glyphs.Clock, L($"Para sozinho em {(max.TotalMinutes >= 60 ? $"{max.TotalHours:0} hora" : $"{max.TotalMinutes:0} min")}", $"Stops by itself after {(max.TotalMinutes >= 60 ? $"{max.TotalHours:0} hour" : $"{max.TotalMinutes:0} min")}"), L("Para sozinho ao fim do tempo, mesmo com outra página aberta.", "Stops by itself when time is up, even with another page open."))
            : Safety(Glyphs.Clock, L("Sem limite de tempo", "No time limit"), L("O teste só para quando você clicar em Parar teste.", "The test only stops when you click Stop test."));
        TextBlock SafetyTitle(string text) { var t = Text(text, 14, "TextBrush", FontWeights.SemiBold); t.Tag = Translator.SystemDataTag; t.Margin = new Thickness(0, 8, 0, 12); return t; }
        root.Children.Add(GamesSection(SafetyTitle(L("Limite de segurança", "Safety limit")), RowList(new UIElement[] { limitRow, warn })));

        // ---------- Carga e erros ----------
        (StackPanel Host, TextBlock[] Values) Group(string title, params string[] labels)
        {
            var rows = new List<UIElement>(); var values = new List<TextBlock>();
            foreach (var label in labels)
            {
                var v = Text("--", 14, "TextBrush", FontWeights.Medium); v.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); v.Tag = Translator.SystemDataTag;
                values.Add(v); rows.Add(GamesData(BenchRow(null, label, null, v)));
            }
            var host = new StackPanel();
            host.Children.Add(SafetyTitle(title)); host.Children.Add(RowList(rows));
            return (host, values.ToArray());
        }
        var loadGroup = Group(L("Carga agora", "Current load"), L("Uso da CPU", "CPU usage"), L("Clock da CPU", "CPU clock"), L("Passadas da memória", "Memory passes"));
        var errorGroup = Group(L("Erros encontrados", "Errors found"), L("Erros de memória", "Memory errors"), L("Erros WHEA", "WHEA errors"), L("Reinícios do vídeo", "Graphics resets"));
        root.Children.Add(GamesSplit(loadGroup.Host, errorGroup.Host, 560, 12, 1, 12));

        void Update()
        {
            var sample = HardwareMonitorService.Shared.Latest;
            var time = Stress.Running ? DateTime.Now - _stressStarted : TimeSpan.Zero;
            elapsed.Value.Text = Stress.Running ? $"{(int)time.TotalMinutes:00}:{time.Seconds:00}" + (_stressLimit is { } l ? $" / {(int)l.TotalMinutes}:00" : "") : "--";
            if (_stressLimit is { } limit) gauge.Value = Math.Min(100, 100 * time.TotalSeconds / limit.TotalSeconds);
            loadGroup.Values[0].Text = sample is { } s ? $"{s.Cpu:0}%" : "--";
            loadGroup.Values[1].Text = sample?.CpuMhz is { } mhz ? $"{mhz / 1000:0.00} GHz" : "--";
            loadGroup.Values[2].Text = _stressRam || Stress.MemoryPasses > 0 ? $"{Stress.MemoryPasses}" + (Stress.MemoryAllocatedBytes > 0 ? $" · {Stress.MemoryAllocatedBytes / 1e9:0.0} GB" : "") : "--";
            if (sample?.GpuTempC is { } t && Stress.Running) _stressMaxGpuTemp = Math.Max(_stressMaxGpuTemp, t);
            gpuTemp.Value.Text = sample?.GpuTempC is { } gt ? $"{gt:0}" : "--";
            gpuUnit.Visibility = sample?.GpuTempC is null ? Visibility.Collapsed : Visibility.Visible;
            var reason = sample is null ? L("Aguardando a primeira leitura", "Waiting for the first reading") : sample.GpuTempC is null ? L("A placa não informou", "Not reported by the card") : null;
            var highest = _stressMaxGpuTemp > 0 ? L($"Máxima no teste: {_stressMaxGpuTemp:0} °C", $"Highest in the test: {_stressMaxGpuTemp:0} °C") : null;
            maximum.Text = string.Join(" · ", new[] { reason, highest }.OfType<string>());
            void Errors(int index, long? count)
            {
                errorGroup.Values[index].Text = count?.ToString() ?? "--";
                errorGroup.Values[index].SetResourceReference(TextBlock.ForegroundProperty, count > 0 ? "DangerBrush" : "TextBrush");
            }
            Errors(0, Stress.Running ? Stress.MemoryErrors : _stressVerdict is null ? (long?)null : _stressMemErrors);
            Errors(1, _stressErrors is { Error: null } e ? e.Whea : null);
            Errors(2, _stressErrors is { Error: null } e2 ? e2.GpuResets : null);
        }
        if (_stressVerdict != null && !running) verdictHost.Children.Add(StressVerdictCard());
        Update();
        // Timer desta montagem da página: o Unloaded da página antiga chega depois da nova montada e não pode parar o novo
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _stressTimer = timer;
        timer.Tick += (_, _) =>
        {
            // O teste terminou (tempo esgotado) com a página aberta: remonta para mostrar o resultado e liberar os controles
            if (running && !Stress.Running) { timer.Stop(); KeepScroll(ShowStressTest); return; }
            Update();
        };
        timer.Start();
        root.Unloaded += (_, _) => timer.Stop();
    }

    private (Border Card, TextBlock Value) StatTile(string label)
    {
        var stack = new StackPanel();
        var l = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, Tag = Translator.SystemDataTag };
        l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var v = new TextBlock { Text = "—", FontSize = 20, Margin = new Thickness(0, 6, 0, 0), Tag = Translator.SystemDataTag, TextTrimming = TextTrimming.CharacterEllipsis };
        v.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        v.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        stack.Children.Add(l); stack.Children.Add(v);
        return (HomeCard(stack), v);
    }

    // Execução atual: leituras do log que chegam atrasadas, de uma execução anterior, são descartadas
    private static int _stressRun;
    private static DateTime _stressEnded;
    private static long _stressMemErrors, _stressMemPasses;
    private static bool _stressRamRequested, _stressMemoryFailed;

    private void StartStress()
    {
        if (!_stressCpu && !_stressRam) { ShowToast("Stress test", L("Escolha CPU, memória ou os dois.", "Pick CPU, memory or both."), "Warning"); return; }
        var run = ++_stressRun;
        _stressStarted = DateTime.Now;
        _stressErrors = null; _stressVerdict = null; _stressMaxGpuTemp = 0;
        _stressRamRequested = _stressRam;
        Stress.Start(_stressCpu, _stressRam);
        _stressWatch?.Stop();
        var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _stressWatch = watch;
        var ticks = 0;
        watch.Tick += (_, _) =>
        {
            if (!Stress.Running || run != _stressRun) { watch.Stop(); return; }
            // Janela atual (a troca de idioma recria a janela; o teste continua)
            var window = Application.Current?.MainWindow as MainWindow ?? this;
            if (_stressLimit is { } limit && DateTime.Now - _stressStarted >= limit) { window.FinishStress(L("Tempo concluído.", "Time finished.")); return; }
            // Os erros do log são relidos a cada 15 s (consulta mais cara que os contadores); só valem para esta execução
            if (++ticks % 15 == 0)
            {
                var since = _stressStarted;
                _ = Task.Run(() => HardwareHealthService.ErrorsSince(since)).ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully && run == _stressRun && Stress.Running) _stressErrors = t.Result;
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
        };
        watch.Start();
        OperationStatus.Text = L("Stress test em andamento…", "Stress test running…");
        _log.Write("INFO", $"Stress test iniciado (CPU {_stressCpu}, memória {_stressRam}, limite {_stressLimit?.TotalMinutes.ToString() ?? "nenhum"} min)");
    }

    /// <summary>Resultado: estável, instável ou inconclusivo (log ilegível ou memória que não chegou a ser testada).</summary>
    private static (string Kind, string Tone) StressOutcome(long memoryErrors, HardwareErrors errors) =>
        memoryErrors > 0 || errors.Whea > 0 || errors.GpuResets > 0 ? ("unstable", "Danger")
        : errors.Error != null || (_stressRamRequested && (_stressMemoryFailed || _stressMemPasses == 0)) ? ("inconclusive", "Warning")
        : ("stable", "Success");

    private static bool _stressStopping;

    private async void FinishStress(string reason)
    {
        if (_stressStopping) return;
        _stressStopping = true;
        try { await FinishStressAsync(reason); }
        finally
        {
            _stressStopping = false;
            // A página foi desenhada enquanto parava: agora mostra o resultado
            if (_currentPage == "stress") KeepScroll(ShowStressTest);
        }
    }

    private async Task FinishStressAsync(string reason)
    {
        _stressRun++; // descarta leituras do log ainda em andamento
        _stressWatch?.Stop();
        _stressMemErrors = Stress.MemoryErrors;
        _stressMemPasses = Stress.MemoryPasses;
        _stressMemoryFailed = Stress.MemoryFailed;
        _stressEnded = DateTime.Now;
        OperationStatus.Text = L("Encerrando o stress test…", "Stopping the stress test…");
        // Esperar as threads e ler o log de eventos leva segundos: fora da interface
        await Task.Run(Stress.Stop);
        var started = _stressStarted;
        var errors = await Task.Run(() => HardwareHealthService.ErrorsSince(started));
        _stressErrors = errors;
        _stressVerdict = reason;
        var (kind, tone) = StressOutcome(_stressMemErrors, errors);
        OperationStatus.Text = kind switch
        {
            "stable" => L("Stress test concluído sem erros.", "Stress test finished with no errors."),
            "unstable" => L("Stress test encontrou erros.", "Stress test found errors."),
            _ => L("Stress test concluído, mas o resultado é inconclusivo.", "Stress test finished, but the result is inconclusive."),
        };
        _log.Write(kind == "stable" ? "INFO" : "WARN", $"Stress test terminado após {(_stressEnded - _stressStarted).TotalMinutes:0.0} min ({kind}): {_stressMemErrors} erros de memória em {_stressMemPasses} passadas, {errors.Whea} WHEA, {errors.GpuResets} reinícios do vídeo" + (errors.Error is { } e ? $", log ilegível: {e}" : ""));
        ShowToast("Stress test", kind switch
        {
            "stable" => L("Nenhum erro encontrado.", "No errors found."),
            "unstable" => L("Erros encontrados: veja o resultado.", "Errors found: see the result."),
            _ => L("Resultado inconclusivo: veja o motivo.", "Inconclusive result: see why."),
        }, tone);
    }

    private Border StressVerdictCard()
    {
        var e = _stressErrors ?? new HardwareErrors(0, 0, null, null);
        var (kind, tone) = StressOutcome(_stressMemErrors, e);
        var minutes = (_stressEnded - _stressStarted).TotalMinutes;
        var body = new StackPanel();
        var (title, pill) = kind switch
        {
            "stable" => (L("Estável", "Stable"), L("Sem erros", "No errors")),
            "unstable" => (L("Instável", "Unstable"), L("Com erros", "Errors")),
            _ => (L("Inconclusivo", "Inconclusive"), L("Sem conclusão", "No verdict")),
        };
        body.Children.Add(GamesHead(L("Resultado: ", "Result: ") + title, null, Pill(pill, tone)));
        var text = kind switch
        {
            "stable" => L($"{_stressVerdict} Nenhum erro de memória, WHEA ou do driver de vídeo em {minutes:0} min. Para validar um overclock, deixe pelo menos 30 minutos.",
                $"{_stressVerdict} No memory, WHEA or graphics driver errors in {minutes:0} min. To validate an overclock, run at least 30 minutes."),
            "unstable" => L($"{_stressVerdict} {_stressMemErrors} erro(s) de memória, {e.Whea} erro(s) WHEA e {e.GpuResets} reinício(s) do driver de vídeo. Volte o último ajuste (XMP/EXPO, overclock ou undervolt) e teste de novo.",
                $"{_stressVerdict} {_stressMemErrors} memory error(s), {e.Whea} WHEA error(s) and {e.GpuResets} graphics driver reset(s). Undo the last change (XMP/EXPO, overclock or undervolt) and test again."),
            _ => e.Error != null
                ? L($"{_stressVerdict} Não foi possível ler o log do sistema ({e.Error}), então os erros de hardware não foram conferidos.", $"{_stressVerdict} The system log couldn't be read ({e.Error}), so hardware errors weren't checked.")
                : L($"{_stressVerdict} A memória não chegou a completar uma passada (pouca RAM livre ou teste curto demais). Feche programas e teste por mais tempo.", $"{_stressVerdict} Memory didn't complete a single pass (little free RAM or the test was too short). Close programs and test for longer."),
        };
        if (minutes < 10 && kind == "stable") text += L(" Este teste foi curto: erros raros podem levar mais tempo para aparecer.", " This test was short: rare errors can take longer to show up.");
        var l = Text(text, 13, "TextSecondaryBrush", wrap: true); l.Tag = Translator.SystemDataTag; l.LineHeight = 20; l.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(l);
        return Surface(body);
    }
}
