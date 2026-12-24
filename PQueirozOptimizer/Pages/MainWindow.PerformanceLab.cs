using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Threading;
using PQueirozOptimizer.BiosAdvisor;
using PQueirozOptimizer.BiosAdvisor.Detector;
using PQueirozOptimizer.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// QRZTWEAKS PERFORMANCE LAB: captura de FPS e frametime com dados reais de apresentação (PresentMon), sensores
/// por segundo, histórico, comparação antes/depois, exportação e o Laboratório de otimização.
/// </summary>
public partial class MainWindow
{
    private string _perfTab = "capture";
    private HardwareProfile? _perfHardware;
    private PerfCaptureSession? _capture;
    private DispatcherTimer? _captureTimer;
    private PerfResult? _lastPerfResult;
    private string? _compareA, _compareB;

    /// <summary>Experimento do Laboratório de otimização em andamento (um ajuste por vez).</summary>
    private sealed class LabExperiment
    {
        public string Id { get; } = Guid.NewGuid().ToString("N")[..8];
        public required string TweakId { get; init; }
        public required string Process { get; init; }
        public int Seconds { get; init; } = 60;
        public bool Applied { get; set; }
        public List<PerfResult> Before { get; } = new();
        public List<PerfResult> After { get; } = new();
    }
    private LabExperiment? _lab;

    private void ShowPerformanceLab()
    {
        PageTitle.Text = "Laboratório de desempenho";
        PageBadge.Visibility = _capture is null ? Visibility.Collapsed : Visibility.Visible;
        PageBadgeText.Text = "gravando";
        var root = new StackPanel();
        // Abas no controle segmentado do design system (a aba atual em destaque claro)
        var tabIds = new[] { "capture", "history", "compare", "lab" };
        root.Children.Add(Tabs(new[] { (Glyphs.Play, "Captura"), (Glyphs.History, "Histórico"), (Glyphs.Speed, "Comparar"), (Glyphs.Flask, "Laboratório de otimização") },
            Math.Max(0, Array.IndexOf(tabIds, _perfTab)), i => { _perfTab = tabIds[i]; ShowPerformanceLab(); AnimatePageIn(); }));
        var body = new StackPanel();
        Mark((FrameworkElement)root.Children[^1], "perflab.tabs");
        root.Children.Add(body);
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        switch (_perfTab)
        {
            case "history": RenderPerfHistory(body); break;
            case "compare": RenderPerfCompare(body); break;
            case "lab": RenderLab(body); break;
            default: RenderPerfCapture(body); break;
        }
    }

    // ===================== Captura =====================
    /// <summary>Aviso compacto do PresentMon: o que falta (ou que está pronto) e as ações, numa linha só.</summary>
    private Border PresentMonCard()
    {
        var tool = PresentMonTool.ToolPath();
        var pick = tool is null ? IconButton(Glyphs.Folder, "Escolher PresentMon") : GhostButton("Trocar PresentMon", Glyphs.Folder);
        pick.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = Tr("Escolha o PresentMon (PresentMon-2.x-x64.exe)"), Filter = "PresentMon|PresentMon*.exe" };
            if (dialog.ShowDialog(this) != true) return;
            try { PresentMonTool.SetToolPath(dialog.FileName); ShowToast("PresentMon", "Pronto para capturar FPS e frametime.", "Success"); ShowPerformanceLab(); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { ShowToast("PresentMon", ex.Message, "Warning"); }
        };
        var download = GhostButton("Baixar no GitHub oficial", Glyphs.OpenInNew);
        download.Click += (_, _) => OpenUrl("https://github.com/GameTechDev/PresentMon/releases");
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in tool is null ? new[] { pick, download } : new[] { pick }) { b.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(b); }
        var text = BenchRow(tool is null ? Glyphs.Warning : Glyphs.Check, tool is null ? "PresentMon não configurado" : "PresentMon pronto", tool is null
            ? "FPS e frametime vêm do PresentMon, a ferramenta aberta da Intel que lê a apresentação real dos quadros. Sem ele, a captura grava só os sensores e não mostra FPS (nada é estimado)."
            : "FPS, 1% low, 0,1% low e frametime são calculados dos quadros reais do jogo. O PresentMon roda a partir de uma cópia na pasta protegida do app.");
        text.Margin = new Thickness(0);
        if (text.Children[0] is TextBlock icon) icon.SetResourceReference(TextBlock.ForegroundProperty, tool is null ? "WarningBrush" : "SuccessBrush");
        var card = HomeCard(GamesSplit(text, actions, 820, 24, 0, 12));
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(16), AppearanceService.Space(20), AppearanceService.Space(16));
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        return card;
    }

    private static List<string> WindowProcesses()
    {
        var names = new List<string>();
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId && !string.IsNullOrEmpty(p.ProcessName)) names.Add(p.ProcessName + ".exe"); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { p.Dispose(); }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private async Task<HardwareProfile> PerfHardwareAsync() =>
        _perfHardware ??= _smartReading?.Hardware ?? await Task.Run(() => new HardwareDetector().Detect());

    private async Task<CaptureConditions> CaptureConditionsAsync()
    {
        var hw = await PerfHardwareAsync();
        var snapshot = await ReadSnapshotAsync();
        var (w, h, hz) = DisplayInfo.Current();
        var plan = (await Task.Run(() => MachineReader.Read(hw, snapshot))).PowerPlan;
        return new CaptureConditions(hw.Cpu.Name, hw.PrimaryGpu?.Name ?? snapshot.Graphics, hw.PrimaryGpu?.DriverVersion ?? "", snapshot.OperatingSystem, SystemConditions.WindowsBuild,
            plan, $"{w}x{h}", hz, AppVersion);
    }

    private void RenderPerfCapture(StackPanel body)
    {
        var configured = PresentMonTool.ToolPath() != null;
        // Gravando: só a leitura ao vivo e o botão de parar; o formulário volta quando a captura termina
        if (_capture is { } session) { body.Children.Add(PerfLiveCard(session)); return; }
        _liveFeed = null; _liveStatus = null;
        if (!configured) body.Children.Add(PresentMonCard());

        var process = new ComboBox { IsEditable = true, ToolTip = "Processo do jogo (ex.: cs2.exe)" };
        System.Windows.Automation.AutomationProperties.SetName(process, Tr("Processo do jogo"));
        foreach (var n in WindowProcesses()) process.Items.Add(n);
        var refresh = QuietIcon(Glyphs.Refresh, "Atualizar lista", () => { process.Items.Clear(); foreach (var n in WindowProcesses()) process.Items.Add(n); });
        refresh.Margin = new Thickness(4, 0, 0, 0);
        var game = new DockPanel();
        DockPanel.SetDock(refresh, Dock.Right); game.Children.Add(refresh); game.Children.Add(process);
        var duration = new ComboBox();
        System.Windows.Automation.AutomationProperties.SetName(duration, Tr("Duração"));
        foreach (var s in new[] { 30, 60, 120, 300 }) duration.Items.Add(new ComboBoxItem { Content = s >= 60 ? $"{s / 60} min" : $"{s} s", Tag = s });
        duration.SelectedIndex = 1;
        var label = new TextBox { Height = 36, Padding = new Thickness(12, 7, 12, 7), ToolTip = "Nome do teste (ex.: Antes da Otimização inteligente)" };
        System.Windows.Automation.AutomationProperties.SetName(label, Tr("Nome do teste"));
        // Passos numerados: a ordem de preencher fica clara e cada caixa vazia diz o que espera
        var fields = HomeGrid(200);
        fields.AllowedColumns = null; fields.MaxColumns = 3; fields.ColumnGap = 4; fields.RowGap = 0; fields.Margin = new Thickness(0, 16, -12, 0);
        fields.Children.Add(GamesField("1. Processo do jogo", game));
        fields.Children.Add(GamesField("2. Duração", duration));
        fields.Children.Add(GamesField("3. Nome do teste (opcional)", label));

        var start = IconButton(Glyphs.Play, "Iniciar captura", primary: true);
        start.Click += async (_, _) =>
        {
            var name = (process.Text ?? "").Trim();
            if (name.Length > 0 && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { ShowToast("Laboratório de desempenho", "Nome de processo inválido.", "Warning"); return; }
            var seconds = (int)((ComboBoxItem)duration.SelectedItem).Tag;
            SetBusy(start, true);
            try { await StartCaptureAsync(name.Length == 0 ? null : name, seconds, label.Text); }
            finally { SetBusy(start, false); }
            if (_currentPage == "perflab") ShowPerformanceLab();
        };
        body.Children.Add(GamesLead("Nova captura", "Abra o jogo, escolha o processo e comece a gravar. Volte ao jogo: a captura continua em segundo plano e para sozinha no tempo escolhido.", null, fields, start));

        if (_lastPerfResult is { } previous)
        {
            body.Children.Add(GroupTitle("Último resultado"));
            body.Children.Add(PerfResultCard(previous));
        }
        if (configured) body.Children.Add(PresentMonCard());
    }

    /// <summary>Captura em andamento: FPS grande, tempo decorrido e só os gráficos que já receberam alguma leitura.</summary>
    private Border PerfLiveCard(PerfCaptureSession session)
    {
        var (bigPanel, big) = Reading("FPS agora", "--", "FPS", 48);
        var charts = HomeGrid(240);
        charts.AllowedColumns = null; charts.MaxColumns = 2; charts.Margin = new Thickness(0, 16, 0, 0);
        (LineChart Chart, TextBlock Value, StackPanel Box) Chart(string title, double? max, string unit, string brush)
        {
            var box = new StackPanel { Visibility = Visibility.Collapsed };
            var top = new DockPanel();
            var value = Text("--", 14, "TextBrush", FontWeights.Medium); value.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); value.Tag = Translator.SystemDataTag;
            DockPanel.SetDock(value, Dock.Right); top.Children.Add(value);
            top.Children.Add(Text(title, 13, "MutedBrush"));
            box.Children.Add(top);
            var chart = new LineChart { Height = 90, Maximum = max, Unit = unit, StrokeKey = brush, Margin = new Thickness(0, 6, 0, 0) };
            box.Children.Add(chart);
            charts.Children.Add(box);
            return (chart, value, box);
        }
        var fps = Chart("FPS", null, "", "ChartLineBrush");
        var cpu = Chart("CPU", 100, "%", "ChartLineBrush");
        var gpu = Chart("GPU", 100, "%", "ChartSecondaryBrush");
        var temp = Chart("Temperatura da GPU", null, "°C", "ChartSecondaryBrush");
        var gauge = Gauge(0); gauge.Margin = new Thickness(0, 16, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(gauge, Tr("Tempo da captura"));
        var status = Text("Gravando...", 13, "MutedBrush", wrap: true); status.Margin = new Thickness(0, 8, 0, 0);

        static void Push((LineChart Chart, TextBlock Value, StackPanel Box) target, double? value, string text)
        {
            target.Chart.Push(value);
            if (value is null) { target.Value.Text = "--"; return; }
            target.Value.Text = text; target.Box.Visibility = Visibility.Visible;
        }
        void Feed(PerfSample s)
        {
            big.Text = s.Fps is { } f ? $"{f:0}" : "--";
            Push(fps, s.Fps, $"{s.Fps:0}"); Push(cpu, s.Cpu, $"{s.Cpu:0}%"); Push(gpu, s.Gpu, $"{s.Gpu:0}%"); Push(temp, s.GpuTemp, $"{s.GpuTemp:0} °C");
            gauge.Value = Math.Min(100, 100.0 * session.Samples.Count / Math.Max(1, _captureSeconds));
        }
        foreach (var s in session.Samples.TakeLast(60)) Feed(s);
        // A captura escreve sempre nos controles da página que está na tela (ela é redesenhada ao iniciar e ao voltar)
        _liveFeed = Feed; _liveStatus = status;

        var stop = IconButton(Glyphs.Stop, "Parar captura", primary: true);
        stop.Click += async (_, _) =>
        {
            // Parar à mão também entrega o resultado ao experimento A/B que iniciou a captura
            SetBusy(stop, true);
            try { await StopCaptureAsync(_captureLabel); }
            finally { SetBusy(stop, false); }
            if (_currentPage == "perflab") ShowPerformanceLab();
        };
        var controls = new StackPanel();
        controls.Children.Add(gauge); controls.Children.Add(status); controls.Children.Add(charts);
        return GamesLead("Gravando", "Valores lidos a cada segundo. FPS só aparece com o PresentMon capturando o processo escolhido.", bigPanel, controls, stop);
    }

    private Action<PerfSample>? _liveFeed;
    private TextBlock? _liveStatus;
    private int _captureSeconds = 60;
    private string _captureLabel = "";
    private Action<PerfResult>? _captureFinished;
    private Task<PerfSample>? _captureTick;

    private async Task StartCaptureAsync(string? process, int seconds, string label, Action<PerfResult>? finished = null)
    {
        try
        {
            var hw = await PerfHardwareAsync();
            _capture = PerfCaptureSession.Start(hw, process, seconds);
            HardwareMonitorService.Shared.Sampled += KeepMonitorAlive;
            _log.Write("INFO", $"Laboratório de desempenho: captura iniciada ({process ?? "só sensores"}, {seconds} s)");
            var started = DateTime.Now;
            _captureLabel = label; _captureSeconds = seconds;
            _captureFinished = finished;
            _captureTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _captureTimer.Tick += async (_, _) =>
            {
                // A leitura roda fora da interface (sensores e nvidia-smi podem demorar); uma por vez
                if (_capture is not { } session || _captureTick is { IsCompleted: false }) return;
                var reading = Task.Run(session.Measure);
                _captureTick = reading;
                PerfSample sample;
                try { sample = await reading; }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { _log.Write("WARN", "Laboratório: leitura dos sensores falhou: " + ex.Message); return; }
                // Parada no meio da leitura: quem parou espera esta leitura e guarda a amostra
                if (!ReferenceEquals(_capture, session)) return;
                session.Add(sample);
                if (ReferenceEquals(_captureTick, reading)) _captureTick = null;
                if (_currentPage == "perflab") _liveFeed?.Invoke(sample);
                var elapsed = (DateTime.Now - started).TotalSeconds;
                if (_liveStatus != null && _currentPage == "perflab") _liveStatus.Text = $"Gravando {elapsed:0} de {seconds} s" + (_capture.CapturingFrames ? (sample.Fps is null ? " · aguardando quadros do processo" : "") : " · só sensores (sem PresentMon ou sem processo)");
                if (elapsed >= seconds + 2 || _capture.PresentMonExited && elapsed > 3)
                {
                    await StopCaptureAsync(label);
                    // Terminou sozinha com a página aberta: redesenha para mostrar o resultado e devolver o formulário
                    if (_currentPage == "perflab" && _perfTab is "capture" or "lab") KeepScroll(ShowPerformanceLab);
                }
            };
            _captureTimer.Start();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            _capture?.Dispose(); _capture = null;
            ShowToast("Laboratório de desempenho", ex.Message, "Danger");
        }
    }

    private static void KeepMonitorAlive(HardwareSample _) { }

    private async Task<PerfResult?> StopCaptureAsync(string label)
    {
        var status = _liveStatus;
        var session = _capture;
        if (session is null) return null;
        var finished = _captureFinished; _captureFinished = null;
        _captureTimer?.Stop(); _captureTimer = null;
        _capture = null;
        HardwareMonitorService.Shared.Sampled -= KeepMonitorAlive;
        try
        {
            // Espera a leitura em andamento: ela ainda pode estar mexendo na sessão
            // Leitura em andamento (ou terminada e ainda não guardada): espera e guarda a amostra aqui, uma vez só
            if (_captureTick is { } pending)
            {
                _captureTick = null;
                try { session.Add(await pending); }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { }
            }
            var conditions = await CaptureConditionsAsync();
            var name = string.IsNullOrWhiteSpace(label) ? $"{session.Process ?? "Sensores"} · {DateTime.Now:dd/MM HH:mm}" : label.Trim();
            // Fechar o PresentMon espera até 5 s: fora da interface
            var result = await Task.Run(() => session.Finish(name, conditions));
            if (_lab is { } lab && session.Process == lab.Process) result = result with { LabExperiment = lab.Id, LabPhase = lab.Applied ? "after" : "before" };
            PerfLabStore.Default.Save(result);
            _lastPerfResult = result;
            _log.Write("SUCCESS", $"Laboratório de desempenho: captura salva ({result.Source}" + (result.AverageFps is { } f ? $", {f:0} FPS médio" : "") + ")");
            if (status != null) status.Text = "Captura concluída e salva no histórico.";
            ShowToast("Laboratório de desempenho", result.HasFrames ? $"FPS médio {result.AverageFps:0} · 1% low {result.Low1Fps:0}" : "Captura salva (sem FPS: só sensores).", "Success");
            finished?.Invoke(result);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            ShowToast("Laboratório de desempenho", "A captura não pôde ser salva: " + ex.Message, "Danger");
            return null;
        }
        finally { session.Dispose(); }
    }

    /// <summary>Resultado: FPS médio, 1% e 0,1% low em destaque; o resto em linhas, e só o que foi medido.</summary>
    private Border PerfResultCard(PerfResult r)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeader(r.Label, $"{r.StartedAt:dd/MM/yyyy HH:mm} · {r.DurationSeconds:0} s · {r.Process ?? "sem processo"} · fonte: {r.Source}"));
        if (r.HasFrames) panel.Children.Add(PerfReadings(r));
        else
        {
            var none = Text("Sem FPS: a captura não teve quadros do PresentMon (ferramenta não configurada, processo errado ou menos de 100 quadros). Os números de FPS não são estimados a partir de outras métricas.", 13, "TextSecondaryBrush", wrap: true);
            none.Margin = new Thickness(0, 0, 0, 16);
            panel.Children.Add(none);
        }

        var details = HomeGrid(280);
        details.AllowedColumns = null; details.MaxColumns = 2; details.ColumnGap = 32; details.RowGap = 0; details.Margin = new Thickness(0, 16, 0, 0);
        void Metric(string title, string? value) { if (value != null) details.Children.Add(DetailRow("", title, value, systemValue: false)); }
        Metric("FPS mínimo", r.MinimumFps is { } min ? $"{min:0}" : null);
        Metric("Frametime médio", r.AverageFrametimeMs is { } a ? $"{a:0.0} ms" : null);
        Metric("Frametime P95 / P99", r.P95FrametimeMs is { } p95 ? $"{p95:0.0} / {r.P99FrametimeMs:0.0} ms" : null);
        Metric("Uso de CPU", r.CpuAvg is { } cpu ? $"{cpu:0}%" : null);
        Metric("Uso de GPU", r.GpuAvg is { } gpu ? $"{gpu:0}%" : null);
        Metric("RAM", r.RamAvg is { } ram ? $"{ram:0}%" : null);
        Metric("Temperatura da GPU", r.GpuTempMax is { } t ? $"{t:0} °C máx." : null);
        Metric("Clock / potência da GPU", r.GpuClockAvg is { } gc ? $"{gc:0} MHz" + (r.GpuPowerAvg is { } w ? $" · {w:0} W" : "") : null);
        Metric("Clock da CPU (estimado)", r.CpuClockAvg is { } cc ? $"{cc:0} MHz" : null);
        Metric("Limite de desempenho", r.LimitedSeconds is { } ls ? (ls == 0 ? "não detectado" : $"{ls} s com limite") : null);
        if (details.Children.Count > 0) panel.Children.Add(details);
        if (PerfResultCharts(r) is { } charts) panel.Children.Add(charts);
        void Note(string text) { var n = Text(text, 13, "MutedBrush", wrap: true); n.Margin = new Thickness(0, 8, 0, 0); panel.Children.Add(n); }
        if (r.ThrottleReasons.Count > 0) Note("Redução de clock informada pelo driver: " + string.Join(", ", r.ThrottleReasons));
        Note("CPU sem temperatura: ler a temperatura da CPU exige um driver de kernel que o Qrztweaks não instala.");
        var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, -8) };
        void Action(Button b, Action click) { b.Margin = new Thickness(0, 0, 8, 8); b.Click += (_, _) => click(); actions.Children.Add(b); }
        Action(IconButton(Glyphs.Speed, "Comparar"), () => { _compareB = r.Id; _perfTab = "compare"; ShowPerformanceLab(); });
        Action(GhostButton("Relatório PDF", Glyphs.Print), () => PrintPerfReport(r, null));
        Action(GhostButton("Exportar CSV", Glyphs.Save), () => ExportPerf(r, "csv"));
        Action(GhostButton("Exportar JSON", Glyphs.Save), () => ExportPerf(r, "json"));
        panel.Children.Add(actions);
        return Surface(panel);
    }

    /// <summary>As três leituras que decidem se o jogo está fluido, sempre na mesma ordem.</summary>
    private static WrapPanel PerfReadings(PerfResult r)
    {
        string N(double? v) => v is { } x ? $"{x:0}" : "--";
        var average = Reading("FPS médio", N(r.AverageFps), "FPS", 48).Panel;
        var low1 = Reading("1% low", N(r.Low1Fps), "FPS", 30).Panel; low1.VerticalAlignment = VerticalAlignment.Bottom;
        var low01 = Reading("0,1% low", N(r.Low01Fps), "FPS", 30).Panel; low01.VerticalAlignment = VerticalAlignment.Bottom;
        return GamesReadings(average, low1, low01);
    }

    /// <summary>
    /// Gráficos da gravação, um ponto por segundo: FPS e frametime quando há quadros reais; senão CPU e GPU.
    /// O frametime de cada ponto é a média daquele segundo (picos isolados aparecem no P99, não aqui).
    /// </summary>
    private UIElement? PerfResultCharts(PerfResult r)
    {
        if (r.Samples.Count < 5) return null;
        var grid = Responsive(new UniformGrid { Columns = 2, Margin = new Thickness(0, 12, -12, 4) }, 280, 2);
        void Chart(string title, IEnumerable<double?> values, string unit, string strokeKey, double? maximum = null)
        {
            var list = values.ToList();
            if (list.All(v => v is null)) return;
            var box = new StackPanel { Margin = new Thickness(0, 0, 12, 8) };
            box.Children.Add(Text(title, 13, "MutedBrush"));
            var chart = new LineChart { Height = 110, Capacity = list.Count, SecondsPerSample = 1, Unit = unit, StrokeKey = strokeKey, Maximum = maximum, ShowEndDot = false, Margin = new Thickness(0, 4, 0, 0) };
            chart.SetValues(list);
            box.Children.Add(chart);
            grid.Children.Add(box);
        }
        if (r.HasFrames)
        {
            Chart("FPS a cada segundo", r.Samples.Select(s => s.Fps), " FPS", "ChartLineBrush");
            Chart("Frametime médio de cada segundo", r.Samples.Select(s => s.FrametimeMs), " ms", "ChartSecondaryBrush");
        }
        Chart("Uso de CPU", r.Samples.Select(s => s.Cpu), "%", "ChartLineBrush", 100);
        Chart("Uso de GPU", r.Samples.Select(s => s.Gpu), "%", "ChartSecondaryBrush", 100);
        return grid.Children.Count > 0 ? grid : null;
    }

    private void ExportPerf(PerfResult r, string kind)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = $"qrztweaks-perf-{r.StartedAt:yyyyMMdd-HHmm}.{kind}", Filter = kind == "csv" ? "CSV|*.csv" : "JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, kind == "csv" ? PerfExport.ToCsv(r) : PerfExport.ToJson(r)); ShowToast("Exportado", dialog.FileName, "Success"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowToast("Exportação", ex.Message, "Danger"); }
    }

    /// <summary>Relatório visual impresso (escolha "Microsoft Print to PDF" para gerar o PDF).</summary>
    private void PrintPerfReport(PerfResult r, PerfResult? before)
    {
        var doc = new FlowDocument { FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 12, PagePadding = new Thickness(48), ColumnWidth = 9999 };
        doc.Blocks.Add(new Paragraph(new Run(Translator.Tr("Qrztweaks · Relatório do Laboratório de desempenho"))) { FontSize = 20, FontWeight = FontWeights.Bold });
        doc.Blocks.Add(new Paragraph(new Run($"{r.Label} · {r.StartedAt:dd/MM/yyyy HH:mm} · {r.DurationSeconds:0} s · {r.Process ?? "-"} · {Translator.Tr(r.Source)}")));
        var table = new Table { CellSpacing = 0 };
        table.Columns.Add(new TableColumn { Width = new GridLength(220) }); table.Columns.Add(new TableColumn()); if (before != null) { table.Columns.Add(new TableColumn()); table.Columns.Add(new TableColumn()); }
        var group = new TableRowGroup(); table.RowGroups.Add(group);
        void Row(params string[] cells) { var row = new TableRow(); foreach (var c in cells) row.Cells.Add(new TableCell(new Paragraph(new Run(c))) { Padding = new Thickness(4), BorderBrush = System.Windows.Media.Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 1) }); group.Rows.Add(row); }
        if (before is null)
        {
            Row(Translator.Tr("Métrica"), Translator.Tr("Valor"));
            foreach (var line in PerfExport.ToCsv(r).Split('\n').Skip(1).TakeWhile(l => l.Trim().Length > 0)) { var parts = line.Split(',', 2); if (parts.Length == 2) Row(parts[0], parts[1].Trim().Trim('"')); }
        }
        else
        {
            Row(Translator.Tr("Métrica"), Translator.Tr("Antes"), Translator.Tr("Depois"), Translator.Tr("Diferença"));
            foreach (var d in PerfMetrics.Compare(before, r)) Row(Translator.Tr(d.Metric), $"{d.Before:0.#} {d.Unit}", $"{d.After:0.#} {d.Unit}", $"{d.Absolute:+0.#;-0.#;0} {d.Unit}" + (d.Percent is { } p ? $" ({p:+0.#;-0.#;0}%)" : ""));
            foreach (var w in PerfMetrics.ConditionDifferences(before, r)) doc.Blocks.Add(new Paragraph(new Run("⚠ " + Translator.Tr(w))));
        }
        doc.Blocks.Add(table);
        if (r.Conditions is { } c) doc.Blocks.Add(new Paragraph(new Run($"{c.Cpu} · {c.Gpu} ({c.GpuDriver}) · {c.Windows} {c.Build} · {c.Resolution} {c.RefreshHz} Hz · {c.PowerPlan} · Qrztweaks {c.AppVersion}")) { FontSize = 12 });
        doc.Blocks.Add(new Paragraph(new Run(Translator.Tr("FPS e frametime vêm de dados reais de apresentação de quadros (PresentMon). Métricas ausentes não foram medidas."))) { FontSize = 12 });
        var print = new PrintDialog();
        if (print.ShowDialog() != true) return;
        doc.PageWidth = print.PrintableAreaWidth; doc.PageHeight = print.PrintableAreaHeight;
        print.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, Tr("Qrztweaks Laboratório de desempenho"));
    }

    // ===================== Histórico =====================
    private void RenderPerfHistory(StackPanel body)
    {
        var results = PerfLabStore.Default.List();
        var import = IconButton(Glyphs.Upload, "Importar CSV");
        import.ToolTip = "Importar um log do PresentMon ou do CapFrameX";
        import.Click += async (_, _) => await ImportFrameCsvAsync();
        if (results.Count == 0)
        {
            body.Children.Add(EmptyState(Glyphs.History, "Nenhum teste salvo ainda.", "Grave uma captura ou importe um log do PresentMon ou do CapFrameX.", PerfGoCapture()));
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
            import.Margin = new Thickness(0); row.Children.Add(import);
            body.Children.Add(row);
            return;
        }
        var head = GamesHead("Histórico de testes", $"{results.Count} teste(s). Os arquivos ficam em %LocalAppData%\\PQueirozOptimizer\\PerformanceLab.", import);
        head.Margin = new Thickness(0, 0, 0, 12);
        var rows = new List<UIElement>();
        foreach (var r in results)
        {
            var open = GhostButton("Ver"); open.Click += (_, _) => { _lastPerfResult = r; _perfTab = "capture"; ShowPerformanceLab(); };
            System.Windows.Automation.AutomationProperties.SetName(open, Tr("Ver") + " " + r.Label);
            var delete = QuietIcon(Glyphs.Delete, "Excluir", () =>
            {
                if (Msg($"Excluir o teste \"{r.Label}\"?", "Laboratório de desempenho", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                PerfLabStore.Default.Delete(r.Id);
                if (_lastPerfResult?.Id == r.Id) _lastPerfResult = null;
                KeepScroll(ShowPerformanceLab);
            });
            System.Windows.Automation.AutomationProperties.SetName(delete, Tr("Excluir") + " " + r.Label);
            // FPS em coluna de largura fixa: os números ficam alinhados e dá para comparar descendo a lista
            var fps = new StackPanel { Width = 96 };
            var number = Text(r.HasFrames ? $"{r.AverageFps:0} FPS" : Tr("sem FPS"), 14, r.HasFrames ? "TextBrush" : "MutedBrush", FontWeights.Medium);
            number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); number.TextAlignment = TextAlignment.Right; number.Tag = Translator.SystemDataTag;
            fps.Children.Add(number);
            if (r.HasFrames) { var low = Text($"1% low {r.Low1Fps:0}", 12, "MutedBrush"); low.TextAlignment = TextAlignment.Right; low.Tag = Translator.SystemDataTag; fps.Children.Add(low); }
            rows.Add(GamesData(BenchRow(null, r.Label, $"{r.StartedAt:dd/MM/yyyy HH:mm} · {r.Process ?? "-"} · {r.DurationSeconds:0} s" +
                (r.LabPhase is { } ph ? " · Lab " + (ph == "after" ? L("depois", "after") : L("antes", "before")) : ""), fps, open, delete), detailToo: true));
        }
        body.Children.Add(GamesSection(head, RowList(rows)));
    }

    /// <summary>Ação dos estados vazios: leva à aba de captura.</summary>
    private Button PerfGoCapture()
    {
        var go = IconButton(Glyphs.Play, "Gravar um teste", primary: true);
        go.Click += (_, _) => { _perfTab = "capture"; ShowPerformanceLab(); };
        return go;
    }

    private async Task ImportFrameCsvAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Tr("Log de frametime (PresentMon ou CapFrameX)"), Filter = "CSV|*.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            // Mesmo leitor do Assistente de BIOS: cabeçalhos com aspas ou outra caixa e só o fluxo principal (processo + swapchain)
            var (application, frames) = BiosAdvisor.Benchmark.FrametimeAnalyzer.BestStream(await File.ReadAllTextAsync(dialog.FileName));
            // Condições desconhecidas: o log pode ter sido gravado em outro PC, driver ou resolução
            var result = PerfMetrics.Build(new PerfResult { Label = Path.GetFileNameWithoutExtension(dialog.FileName), Process = application, Source = "CSV importado", Conditions = null },
                frames.Count >= 100 ? frames : null, Array.Empty<PerfSample>());
            if (!result.HasFrames) throw new FormatException("O log não tem quadros suficientes do processo principal.");
            PerfLabStore.Default.Save(result);
            ShowToast("Laboratório de desempenho", $"Importado: {result.AverageFps:0} FPS médio.", "Success");
            ShowPerformanceLab();
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException) { ShowToast("Importação", ex.Message, "Warning"); }
    }

    // ===================== Comparar =====================
    private void RenderPerfCompare(StackPanel body)
    {
        var results = PerfLabStore.Default.List();
        if (results.Count < 2) { body.Children.Add(EmptyState(Glyphs.Speed, "Comparação antes/depois", "Grave pelo menos dois testes para comparar.", PerfGoCapture())); return; }
        ComboBox Pick(string? selectedId, string name)
        {
            var box = new ComboBox();
            System.Windows.Automation.AutomationProperties.SetName(box, Tr(name));
            foreach (var r in results) box.Items.Add(new ComboBoxItem { Content = new TextBlock { Text = $"{r.StartedAt:dd/MM HH:mm} · {r.Label}", Tag = Translator.SystemDataTag, TextTrimming = TextTrimming.CharacterEllipsis }, Tag = r.Id });
            box.SelectedIndex = Math.Max(0, results.ToList().FindIndex(r => r.Id == selectedId));
            return box;
        }
        _compareB ??= results[0].Id;
        _compareA ??= results.FirstOrDefault(r => r.Id != _compareB)?.Id;
        var a = Pick(_compareA, "Antes"); var b = Pick(_compareB, "Depois");
        a.SelectionChanged += (_, _) => { _compareA = (string)((ComboBoxItem)a.SelectedItem).Tag; KeepScroll(ShowPerformanceLab); };
        b.SelectionChanged += (_, _) => { _compareB = (string)((ComboBoxItem)b.SelectedItem).Tag; KeepScroll(ShowPerformanceLab); };
        var before = results.First(r => r.Id == (string)((ComboBoxItem)a.SelectedItem).Tag);
        var after = results.First(r => r.Id == (string)((ComboBoxItem)b.SelectedItem).Tag);

        // Cada lado: a escolha do teste e, logo embaixo, as três leituras na mesma posição
        StackPanel Side(string name, ComboBox pick, PerfResult r)
        {
            var side = new StackPanel();
            var field = GamesField(name, pick); field.Margin = new Thickness(0, 0, 0, 16); side.Children.Add(field);
            if (r.HasFrames) side.Children.Add(PerfReadings(r));
            else side.Children.Add(Text("Este teste não tem FPS: só sensores.", 13, "MutedBrush", wrap: true));
            return side;
        }
        var top = new StackPanel();
        var intro = GamesHead("Comparação antes/depois", "Escolha dois testes. A comparação mostra a diferença absoluta e percentual e avisa quando as condições não são as mesmas."); intro.Margin = new Thickness(0, 0, 0, 16);
        top.Children.Add(intro);
        top.Children.Add(GamesSplit(Side("Antes", a, before), Side("Depois", b, after), 600, 32, 1, 24));
        var hero = HomeCard(top, "HeroBrush"); hero.Padding = new Thickness(AppearanceService.Space(24)); hero.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        body.Children.Add(hero);

        var warnings = PerfMetrics.ConditionDifferences(before, after).ToList();
        if (warnings.Count > 0)
        {
            var list = RowList(warnings.Select(w =>
            {
                var row = BenchRow(Glyphs.Warning, "Condições diferentes", w);
                if (row.Children[0] is TextBlock icon) icon.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
                return (UIElement)row;
            }));
            list.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
            body.Children.Add(list);
        }

        var table = new Grid();
        foreach (var w in new[] { 1.6, 1, 1, 1.6 }) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        var line = 0;
        void Cell(string text, int col, string brush = "TextBrush", bool head = false)
        {
            var tb = Text(text, head ? 12 : 13, brush, wrap: true); tb.Margin = new Thickness(col == 0 ? 0 : 12, 8, 0, 8);
            // Números à direita e em fonte mono: as casas ficam uma embaixo da outra
            if (col > 0) { tb.TextAlignment = TextAlignment.Right; if (!head) tb.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); }
            Grid.SetRow(tb, line); Grid.SetColumn(tb, col); table.Children.Add(tb);
        }
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Cell("Métrica", 0, "MutedBrush", true); Cell("Antes", 1, "MutedBrush", true); Cell("Depois", 2, "MutedBrush", true); Cell("Diferença", 3, "MutedBrush", true);
        var deltas = PerfMetrics.Compare(before, after);
        foreach (var d in deltas)
        {
            line++; table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var rule = Hairline(); rule.VerticalAlignment = VerticalAlignment.Top; Grid.SetRow(rule, line); Grid.SetColumnSpan(rule, 4); table.Children.Add(rule);
            var better = d.Absolute == 0 ? (bool?)null : d.Absolute > 0 == d.HigherIsBetter;
            Cell(d.Metric, 0, "TextSecondaryBrush"); Cell($"{d.Before:0.#} {d.Unit}", 1); Cell($"{d.After:0.#} {d.Unit}", 2);
            // Melhor/pior vai em texto e símbolo, não só na cor
            Cell($"{(better == true ? "▲ melhor" : better == false ? "▼ pior" : "=")} {d.Absolute:+0.#;-0.#;0} {d.Unit}" + (d.Percent is { } p ? $" ({p:+0.#;-0.#;0}%)" : ""), 3, better == true ? "SuccessBrush" : better == false ? "DangerBrush" : "MutedBrush");
        }
        var tablePanel = new StackPanel();
        if (deltas.Count > 0) tablePanel.Children.Add(table);
        else tablePanel.Children.Add(Text("Os dois testes não têm métricas em comum.", 13, "MutedBrush", wrap: true));
        var caution = Text("Uma única gravação de cada lado não prova ganho: diferenças de poucos por cento estão dentro da variação normal. Para decidir sobre um ajuste, use o Laboratório de otimização (várias gravações e teste estatístico).", 13, "MutedBrush", wrap: true);
        caution.Margin = new Thickness(0, 12, 0, 16); tablePanel.Children.Add(caution);
        var print = IconButton(Glyphs.Print, "Relatório PDF da comparação"); print.HorizontalAlignment = HorizontalAlignment.Left; print.Margin = new Thickness(0);
        print.Click += (_, _) => PrintPerfReport(after, before);
        tablePanel.Children.Add(print);
        var tableCard = Surface(tablePanel); tableCard.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        body.Children.Add(tableCard);

        var conditions = new List<UIElement>();
        foreach (var (title, r) in new[] { ("Antes", before), ("Depois", after) })
            if (r.Conditions is { } c)
            {
                var row = BenchRow(null, title, $"{c.Cpu} · {c.Gpu} (driver {c.GpuDriver}) · {c.Windows} build {c.Build} · {c.Resolution} {c.RefreshHz} Hz · {Translator.Tr(c.PowerPlan)}");
                row.Children.OfType<StackPanel>().First().Children.OfType<TextBlock>().Last().Tag = Translator.SystemDataTag;
                conditions.Add(row);
            }
        if (conditions.Count > 0) body.Children.Add(GamesSection(GroupTitle("Condições dos testes"), RowList(conditions)));
    }

    // ===================== Laboratório de otimização =====================
    /// <summary>Os quatro passos do experimento, com o atual em destaque e o andamento embaixo de cada um.</summary>
    private static Border LabSteps(int current, params string[] states)
    {
        var grid = HomeGrid(170);
        grid.AllowedColumns = new[] { 1, 2, 4 }; grid.MaxColumns = 4; grid.ColumnGap = 16; grid.RowGap = 16;
        var titles = new[] { "Grave a referência", "Aplique um ajuste reversível", "Grave depois", "Mantenha ou reverta" };
        for (var i = 0; i < titles.Length; i++)
        {
            var step = new StackPanel();
            var bar = new Border { Height = 2, Margin = new Thickness(0, 0, 0, 10) };
            bar.SetResourceReference(Border.BackgroundProperty, i == current ? "AccentBrush" : i < current ? "MutedBrush" : "BorderStrongBrush");
            step.Children.Add(bar);
            var row = new DockPanel();
            FrameworkElement mark = i < current ? GlyphIcon(Glyphs.Check, 14, "SuccessBrush") : Text($"{i + 1}", 13, i == current ? "AccentBrush" : "MutedBrush", FontWeights.SemiBold);
            mark.Margin = new Thickness(0, 1, 8, 0); mark.VerticalAlignment = VerticalAlignment.Top; row.Children.Add(mark);
            row.Children.Add(Text(titles[i], 13, i == current ? "TextBrush" : "MutedBrush", i == current ? FontWeights.SemiBold : FontWeights.Normal, wrap: true));
            step.Children.Add(row);
            if (i < states.Length && states[i].Length > 0) { var s = Text(states[i], 13, "MutedBrush", wrap: true); s.Margin = new Thickness(22, 2, 0, 0); step.Children.Add(s); }
            if (i == current) System.Windows.Automation.AutomationProperties.SetItemStatus(step, Translator.Tr("Passo atual"));
            grid.Children.Add(step);
        }
        var card = HomeCard(grid);
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        return card;
    }

    private void RenderLab(StackPanel body)
    {
        const string about = "Mede o efeito de um ajuste por vez: grave a mesma cena algumas vezes, aplique o ajuste, grave de novo e compare. Uma diferença só conta como ganho se for consistente e maior que 3%.";
        if (_lab is null)
        {
            body.Children.Add(LabSteps(0));
            // Só ajustes reversíveis, que valem sem reiniciar (o experimento fica na memória e não sobrevive a um reinício)
            var tweaks = TweakCatalog.All.Where(t => !t.OneOff && !t.RequiresReboot && !t.Revert.StartsWith("Não reversível", StringComparison.Ordinal) && !t.Revert.StartsWith("Reinstale", StringComparison.Ordinal)).ToList();
            var tweakBox = new ComboBox();
            System.Windows.Automation.AutomationProperties.SetName(tweakBox, Tr("Ajuste a testar"));
            foreach (var t in tweaks) tweakBox.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Id });
            tweakBox.SelectedIndex = 0;
            var process = new ComboBox { IsEditable = true };
            System.Windows.Automation.AutomationProperties.SetName(process, Tr("Processo do jogo"));
            foreach (var n in WindowProcesses()) process.Items.Add(n);
            var duration = new ComboBox();
            System.Windows.Automation.AutomationProperties.SetName(duration, Tr("Duração"));
            foreach (var s in new[] { 30, 60, 90 }) duration.Items.Add(new ComboBoxItem { Content = $"{s} s", Tag = s });
            duration.SelectedIndex = 1;
            var fields = HomeGrid(200);
            fields.AllowedColumns = null; fields.MaxColumns = 3; fields.ColumnGap = 4; fields.RowGap = 0; fields.Margin = new Thickness(0, 16, -12, 0);
            fields.Children.Add(GamesField("Ajuste a testar", tweakBox)); fields.Children.Add(GamesField("Processo do jogo", process)); fields.Children.Add(GamesField("Duração de cada gravação", duration));
            var controls = new StackPanel(); controls.Children.Add(fields);
            if (PresentMonTool.ToolPath() is null)
            {
                var limited = new DockPanel();
                var icon = GlyphIcon(Glyphs.Warning, 16, "WarningBrush"); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 1, 8, 0); limited.Children.Add(icon);
                limited.Children.Add(Text("Sem o PresentMon, o Lab não mede FPS e o resultado fica limitado ao uso de CPU. Configure-o na aba Captura.", 13, "TextSecondaryBrush", wrap: true));
                controls.Children.Add(limited);
            }
            var begin = IconButton(Glyphs.Play, "Começar experimento", primary: true);
            begin.Click += (_, _) =>
            {
                var name = (process.Text ?? "").Trim();
                if (name.Length == 0) { ShowToast("Laboratório de otimização", "Escolha o processo do jogo.", "Warning"); return; }
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
                if (tweakBox.SelectedItem is not ComboBoxItem { Tag: string tweakId }) { ShowToast("Laboratório de otimização", "Escolha o ajuste a testar.", "Warning"); return; }
                _lab = new LabExperiment { TweakId = tweakId, Process = name, Seconds = (int)((ComboBoxItem)duration.SelectedItem).Tag };
                ShowPerformanceLab();
            };
            body.Children.Add(GamesLead("Laboratório de otimização", about, null, controls, begin));
            return;
        }

        var lab = _lab;
        var tweak = TweakCatalog.Find(lab.TweakId)!;
        var enoughBefore = lab.Before.Count >= OptimizationLab.MinimumRuns;
        var enoughAfter = lab.After.Count >= OptimizationLab.MinimumRuns;
        body.Children.Add(LabSteps(!lab.Applied ? (enoughBefore ? 1 : 0) : enoughAfter ? 3 : 2,
            $"Antes: {lab.Before.Count}/{OptimizationLab.MinimumRuns}", lab.Applied ? "Ajuste aplicado" : "Ajuste ainda não aplicado", $"Depois: {lab.After.Count}/{OptimizationLab.MinimumRuns}", ""));

        var status = Text(_capture is null ? "" : "Gravando... volte ao jogo.", 13, "TextSecondaryBrush", wrap: true); status.Margin = new Thickness(0, 12, 0, 0);
        _liveFeed = null; _liveStatus = status;
        var actions = new List<Button>();
        void Act(Button b, Func<Task> click)
        {
            b.Click += async (_, _) => { SetBusy(b, true); try { await click(); } finally { SetBusy(b, false); } };
            actions.Add(b);
        }
        if (_capture != null)
            Act(IconButton(Glyphs.Stop, "Parar captura", primary: true), async () => { await StopCaptureAsync(_captureLabel); if (_currentPage == "perflab") ShowPerformanceLab(); });
        else if (!lab.Applied)
        {
            if (enoughBefore)
                Act(IconButton(Glyphs.Lightning, "Aplicar o ajuste", primary: true), async () =>
                {
                    if (Msg($"Aplicar \"{tweak.Name}\"? Ele fica no backup e pode ser revertido no fim do experimento.", "Laboratório de otimização", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    var outcome = await RunLiveAsync(tweak.Operation, new[] { tweak.Step });
                    // Só conta como aplicado se o Windows confirmar o novo estado; senão, as gravações "depois" não mediriam nada
                    if (outcome is LiveOutcome.Completed or LiveOutcome.CompletedWithFailures)
                    {
                        if (await TweakStateAsync(tweak) == TweakState.Applied) lab.Applied = true;
                        else ShowToast("Laboratório de otimização", "O ajuste não foi confirmado no Windows. Veja o registro da execução; o experimento continua sem o ajuste.", "Warning");
                    }
                    _perfTab = "lab"; NavigateTo("perflab");
                });
            Act(IconButton(Glyphs.Play, "Gravar referência", primary: !enoughBefore), () => RecordLabRunAsync(status));
        }
        else Act(IconButton(Glyphs.Play, "Gravar depois", primary: !enoughAfter), () => RecordLabRunAsync(status));
        if (_capture is null) Act(GhostButton("Encerrar experimento", Glyphs.Cancel), () => { _lab = null; ShowPerformanceLab(); return Task.CompletedTask; });
        body.Children.Add(GamesLead($"Experimento: {tweak.Name}", $"Processo {lab.Process} · {lab.Seconds} s por gravação · mínimo de {OptimizationLab.MinimumRuns} gravações em cada fase. Repita sempre a mesma cena, com as mesmas configurações do jogo.", null, status, actions.ToArray()));

        if (lab.Before.Count > 0 && lab.After.Count > 0)
        {
            var outcome = OptimizationLab.Evaluate(lab.Before, lab.After);
            var result = new StackPanel();
            var (title, tone) = outcome.Verdict switch
            {
                LabVerdict.LikelyGain => ("Provável ganho", "Success"),
                LabVerdict.LikelyLoss => ("Provável perda", "Danger"),
                LabVerdict.NoProvenDifference => ("Sem diferença comprovada", "Info"),
                _ => ("Dados insuficientes", "Warning"),
            };
            result.Children.Add(GamesHead("Resultado", null, Pill(title, tone)));
            if (outcome.Verdict != LabVerdict.InsufficientData)
            {
                var numbers = GamesReadings(Reading("Antes", $"{outcome.MeanBefore:0.#}", null, 30).Panel, Reading("Depois", $"{outcome.MeanAfter:0.#}", null, 30).Panel,
                    Reading("Diferença", $"{outcome.DeltaPercent:+0.#;-0.#;0}", "%", 30, tone == "Info" ? "TextBrush" : tone + "Brush").Panel);
                numbers.Margin = new Thickness(0, 16, 0, -4);
                result.Children.Add(numbers);
                var stats = Text(outcome.Metric + (outcome.PValue is { } p ? $" · p = {p:0.###}" : "") +
                    L($" · variação {outcome.CvBefore:0.#}% / {outcome.CvAfter:0.#}%", $" · variation {outcome.CvBefore:0.#}% / {outcome.CvAfter:0.#}%") + (outcome.Low1DeltaPercent is { } l ? $" · 1% low {l:+0.#;-0.#;0}%" : ""), 13, "MutedBrush", wrap: true);
                stats.Margin = new Thickness(0, 8, 0, 0); stats.Tag = Translator.SystemDataTag;
                result.Children.Add(stats);
            }
            var advice = Text(outcome.Recommendation, 13, "TextBrush", wrap: true); advice.Margin = new Thickness(0, 12, 0, 0);
            result.Children.Add(advice);
            foreach (var w in outcome.Warnings) result.Children.Add(Notice(w, "Warning"));
            if (lab.Applied && enoughAfter && _capture is null)
            {
                var gain = outcome.Verdict == LabVerdict.LikelyGain;
                var keep = IconButton(Glyphs.Check, "Manter", primary: gain);
                keep.Click += (_, _) => { _log.Write("INFO", $"Laboratório de otimização: ajuste mantido ({tweak.Name}, {outcome.DeltaPercent:+0.#;-0.#;0}%)"); _lab = null; ShowPerformanceLab(); };
                var revert = IconButton(Glyphs.Undo, "Reverter o ajuste", primary: !gain);
                revert.Click += async (_, _) =>
                {
                    var o = await RunLiveAsync("reverter", new[] { tweak.Step });
                    // Revertido = o estado deixou de ser o do ajuste; se continuar aplicado, o experimento fica aberto
                    if (o is LiveOutcome.Completed or LiveOutcome.CompletedWithFailures && await TweakStateAsync(tweak) != TweakState.Applied)
                    { _log.Write("INFO", $"Laboratório de otimização: ajuste revertido ({tweak.Name})"); _lab = null; }
                    else ShowToast("Laboratório de otimização", "A reversão não foi confirmada. Confira no Histórico.", "Warning");
                    _perfTab = "lab"; NavigateTo("perflab");
                };
                var decision = new WrapPanel { Margin = new Thickness(0, 16, 0, -8) };
                foreach (var b in gain ? new[] { keep, revert } : new[] { revert, keep }) { b.Margin = new Thickness(0, 0, 8, 8); decision.Children.Add(b); }
                result.Children.Add(decision);
            }
            body.Children.Add(Surface(result));
        }
    }

    /// <summary>Estado atual de um ajuste, lido no Windows.</summary>
    private static async Task<TweakState> TweakStateAsync(TweakDefinition tweak)
    {
        try { return tweak.Read(MachineReader.QuickContext(await LiveSystemState.LoadAsync())).State; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return TweakState.ReadFailed; }
    }

    private async Task RecordLabRunAsync(TextBlock status)
    {
        var lab = _lab!;
        var phase = lab.Applied ? "Depois" : "Antes";
        var label = $"Lab {lab.Id} · {TweakCatalog.Find(lab.TweakId)?.Name} · {phase} {(lab.Applied ? lab.After.Count : lab.Before.Count) + 1}";
        status.Text = "Gravando... volte ao jogo e repita a mesma cena.";
        await StartCaptureAsync(lab.Process, lab.Seconds, label, result =>
        {
            if (_lab != lab) return;
            (lab.Applied ? lab.After : lab.Before).Add(result);
            if (_currentPage == "perflab" && _perfTab == "lab") ShowPerformanceLab();
        });
        ShowPerformanceLab();
    }
}
