using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PQueirozOptimizer.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Início 4.0: um painel de instrumentos único (saúde com o veredito e a ação principal; CPU, GPU e RAM como canais com
/// leitura, régua e o último minuto), o gráfico de carga de 1, 5 ou 15 minutos e o acesso rápido em lista.
/// </summary>
public partial class MainWindow
{
    private static int _homeRangeMinutes = 5;

    /// <summary>Um indicador da saúde: nome, estado lido agora, tom e a página que explica.</summary>
    private sealed record HomeCheck(string Name, string Status, string Tone, string Page);

    // As leituras da saúde (WMI, log e dispositivos) valem por 10 minutos: o Início abre na hora
    private static (DateTime At, List<HomeCheck> Checks)? _homeChecks;

    // ================= Peças da área (Início, Meu PC) =================
    /// <summary>Texto que já vem traduzido ou é dado do sistema: o tradutor automático não mexe.</summary>
    private static TextBlock HomeText(string text, double size = 13, string brush = "TextBrush", FontWeight? weight = null, bool wrap = false, bool mono = false)
    {
        var block = Text(text, size, brush, weight, wrap);
        block.Tag = Translator.SystemDataTag;
        if (mono) block.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        return block;
    }

    /// <summary>Colunas que empilham os próprios cards: cada card fica com a altura do conteúdo, sem caixa vazia ao lado de uma cheia.</summary>
    private static QrzGrid HomeColumns(params StackPanel[] columns)
    {
        var grid = new QrzGrid { MinColumnWidth = 380, MaxColumns = 2, ColumnGap = AppearanceService.Space(12), RowGap = AppearanceService.Space(12), Margin = new Thickness(0, 0, 0, AppearanceService.Space(12)) };
        foreach (var column in columns.Where(c => c.Children.Count > 0)) grid.Children.Add(column);
        grid.MaxColumns = Math.Max(1, grid.Children.Count);
        return grid;
    }

    private static void HomeStack(StackPanel column, FrameworkElement card)
    {
        if (column.Children.Count > 0) card.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        column.Children.Add(card);
    }

    /// <summary>Linha de ficha: rótulo numa coluna fixa e o valor ao lado, com quebra (nada é cortado).</summary>
    private static (Grid Row, TextBlock Value) HomeSpecRow(string label, string value, bool data = true, bool mono = false, string brush = "TextBrush", double labelWidth = 148)
    {
        var grid = new Grid { Margin = new Thickness(0, AppearanceService.Space(7), 0, AppearanceService.Space(7)) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var name = Text(label, 13, "MutedBrush", wrap: true); name.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(name);
        var text = Text(value, 13, brush, FontWeights.Medium, wrap: true);
        if (data) text.Tag = Translator.SystemDataTag;
        if (mono) text.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        return (grid, text);
    }

    /// <summary>Área clicável dentro de um card: alcança pelo Tab, abre com Enter ou Espaço e realça ao passar o mouse.</summary>
    private static Button HomeLink(UIElement content, string name, Action click, Thickness padding, Thickness margin)
    {
        var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.SetResourceReference(StyleProperty, "GhostButton");
        button.Padding = padding; button.Margin = margin;
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Linha que leva a outra página, para usar numa <see cref="RowList"/>.</summary>
    private static Button HomeNavRow(string glyph, string title, string detail, Action click)
    {
        var row = BenchRow(glyph, title, detail, GlyphIcon(Glyphs.ChevronRight, 14, "MutedBrush"));
        HomeAsData(row);
        return HomeLink(row, title + ". " + detail, click, new Thickness(12, 0, 12, 0), new Thickness(-12, 2, -12, 2));
    }

    /// <summary>Marca título e detalhe de uma <see cref="BenchRow"/> como texto pronto (já traduzido ou dado do sistema).</summary>
    private static Grid HomeAsData(Grid row)
    {
        foreach (var block in row.Children.OfType<StackPanel>().Where(p => Grid.GetColumn(p) == 1).SelectMany(p => p.Children.OfType<TextBlock>())) block.Tag = Translator.SystemDataTag;
        return row;
    }

    // ================= Painel de instrumentos =================
    private Border AuroraPanel(SystemSnapshot snapshot, CpuInfo cpuInfo, int score, string headline, AppearanceSettings prefs)
    {
        var health = AuroraHealth(score, headline, prefs.DashboardStatus);
        UIElement content = health;
        if (prefs.DashboardHardware)
        {
            // Colunas desiguais (2 de 5 para a saúde, 3 de 5 para os canais); em janela estreita, uma embaixo da outra
            var grid = new QrzGrid { MinColumnWidth = 134, MaxColumns = 5, AllowedColumns = new[] { 1, 5 }, ColumnGap = 32, RowGap = 24 };
            grid.Children.Add(Span(health, 2));
            grid.Children.Add(Span(AuroraChannels(snapshot, cpuInfo, prefs.DashboardLive), 3));
            // Com a largura toda só para a saúde, o veredito vai para o lado do mostrador
            grid.SizeChanged += (_, _) => { var max = grid.Columns == 1 ? 2 : 1; if (health.MaxColumns != max) { health.MaxColumns = max; health.InvalidateMeasure(); } };
            content = grid;
        }
        else health.MaxColumns = 2;
        var card = HomeCard(content);
        card.Padding = new Thickness(AppearanceService.Space(24));
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        return prefs.DashboardHardware ? Mark(card, "home.hud") : card;
    }

    private QrzGrid AuroraHealth(int score, string headline, bool showChecks)
    {
        var grid = new QrzGrid { MinColumnWidth = 250, MaxColumns = 1, ColumnGap = 32, RowGap = AppearanceService.Space(20) };

        var dial = new Grid { VerticalAlignment = VerticalAlignment.Center };
        dial.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        dial.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var ring = ScoreRing(score, Tr("Saúde"), 148);
        ring.ToolTip = string.Format(Tr("Pontuação de saúde: {0} de 100"), score);
        dial.Children.Add(ring);
        if (showChecks)
        {
            var checks = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(checks, 1); dial.Children.Add(checks);
            void Fill(List<HomeCheck> list)
            {
                checks.Children.Clear();
                foreach (var check in list) checks.Children.Add(HomeCheckRow(check));
            }
            if (_homeChecks is { } cached && DateTime.Now - cached.At < TimeSpan.FromMinutes(10)) Fill(cached.Checks);
            else
            {
                Fill(new List<HomeCheck> { new("Temperaturas", "Lendo…", "Muted", "health"), new("Discos", "Lendo…", "Muted", "health"), new("Estabilidade", "Lendo…", "Muted", "health"), new("Drivers", "Lendo…", "Muted", "devices") });
                _ = Task.Run(ReadHomeChecks).ContinueWith(t =>
                {
                    if (!t.IsCompletedSuccessfully) return;
                    _homeChecks = (DateTime.Now, t.Result);
                    Fill(t.Result);
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
        }
        grid.Children.Add(dial);

        var verdict = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        verdict.Children.Add(HomeText(Tr(Greeting()), 13, "MutedBrush"));
        var title = HomeText(Tr(headline), 24, weight: FontWeights.SemiBold, wrap: true);
        title.Margin = new Thickness(0, 4, 0, AppearanceService.Space(16));
        verdict.Children.Add(title);
        var actions = new WrapPanel();
        var analysis = SmartHistory.Default.LastAnalysis;
        var primary = IconButton(Glyphs.Lightning, analysis is { Recommended: > 0 } a ? string.Format(Tr("Revisar {0} ajustes"), a.Recommended) : Tr("Analisar o PC"), primary: true);
        primary.Padding = new Thickness(16, 10, 16, 10); primary.Margin = new Thickness(0, 0, 8, 0);
        primary.Click += (_, _) => NavigateTo("smart");
        actions.Children.Add(Mark(primary, "home.primary"));
        var details = GhostButton("Ver meu PC");
        details.Padding = new Thickness(12, 10, 12, 10); details.Margin = new Thickness(0);
        details.Click += (_, _) => NavigateTo("mypc");
        actions.Children.Add(details);
        verdict.Children.Add(actions);
        grid.Children.Add(verdict);
        return grid;
    }

    /// <summary>Indicador ao lado do mostrador: só o que foge do normal ganha cor no texto.</summary>
    private Button HomeCheckRow(HomeCheck check)
    {
        var row = new DockPanel();
        var dot = StatusDot(check.Tone, 7); dot.Margin = new Thickness(0, 5, 10, 0); dot.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
        var texts = new StackPanel();
        texts.Children.Add(HomeText(Tr(check.Name), 13));
        texts.Children.Add(HomeText(HomeCount(check.Status), 12, check.Tone is "Warning" or "Danger" ? check.Tone + "Brush" : "MutedBrush", wrap: true));
        row.Children.Add(texts);
        var link = HomeLink(row, Tr(check.Name) + ": " + HomeCount(check.Status), () => NavigateTo(check.Page), new Thickness(8, 3, 4, 3), new Thickness(0));
        link.ToolTip = Tr("Ver detalhes");
        return link;
    }

    /// <summary>Traduz textos que começam com um número ("3 com problema") pela frase com {0}.</summary>
    private static string HomeCount(string text)
    {
        var digits = text.TakeWhile(char.IsDigit).Count();
        return digits == 0 || Tr(text) != text ? Tr(text) : string.Format(Tr("{0}" + text[digits..]), text[..digits]);
    }

    /// <summary>Indicadores com evidência: temperatura da GPU, S.M.A.R.T. dos discos, erros WHEA da semana e drivers com problema.</summary>
    private static List<HomeCheck> ReadHomeChecks()
    {
        var list = new List<HomeCheck>();
        // O Início pode abrir antes da primeira leitura do monitor: lê o sensor direto em vez de guardar "sem sensor" por 10 min
        var temp = HardwareMonitorService.Shared.Latest?.GpuTempC ?? NvmlReader.TemperatureC();
        list.Add(temp switch
        {
            null => new("Temperaturas", "Sem sensor", "Muted", "health"),
            >= 87 => new("Temperaturas", $"GPU {temp:0} °C", "Danger", "health"),
            >= 80 => new("Temperaturas", $"GPU {temp:0} °C", "Warning", "health"),
            _ => new("Temperaturas", "Normal", "Success", "health"),
        });
        try
        {
            var disks = HardwareHealthService.ReadDisks();
            list.Add(disks.Any(d => d.Verdict == HealthVerdict.Critical) ? new("Discos", "Com problema", "Danger", "health")
                : disks.Any(d => d.Verdict == HealthVerdict.Warning) ? new("Discos", "Atenção", "Warning", "health")
                : disks.All(d => d.Verdict == HealthVerdict.Unknown) ? new("Discos", "Sem dados", "Muted", "health")
                : new("Discos", "Saudáveis", "Success", "health"));
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or UnauthorizedAccessException) { list.Add(new("Discos", "Sem dados", "Muted", "health")); }
        var errors = HardwareHealthService.ErrorsSince(DateTime.Now.AddDays(-7));
        list.Add(errors.Error != null ? new("Estabilidade", "Sem dados", "Muted", "health")
            : errors.Whea > 0 ? new("Estabilidade", errors.Whea == 1 ? "1 erro WHEA" : $"{errors.Whea} erros WHEA", "Danger", "health")
            : errors.GpuResets > 0 ? new("Estabilidade", errors.GpuResets == 1 ? "1 alerta" : $"{errors.GpuResets} alertas", "Warning", "health")
            : new("Estabilidade", "Sem erros", "Success", "health"));
        try
        {
            var problems = DeviceCleanupService.List().Count(d => d.HasProblem);
            list.Add(problems == 0 ? new("Drivers", "Em dia", "Success", "devices") : new("Drivers", problems == 1 ? "1 com problema" : $"{problems} com problema", "Warning", "devices"));
        }
        catch (System.ComponentModel.Win32Exception) { list.Add(new("Drivers", "Sem dados", "Muted", "devices")); }
        return list;
    }

    // ================= Canais: CPU, GPU e RAM =================
    /// <summary>Os canais dividem a altura do painel: a coluna nunca fica com um vazio embaixo.</summary>
    private Grid AuroraChannels(SystemSnapshot snapshot, CpuInfo cpuInfo, bool live)
    {
        var panel = new Grid();
        void Add(FrameworkElement element, bool stretch)
        {
            panel.RowDefinitions.Add(new RowDefinition { Height = stretch ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow(element, panel.RowDefinitions.Count - 1);
            panel.Children.Add(element);
        }
        var head = HomeBandTitle("Desempenho", live);
        head.Margin = new Thickness(0, 0, 0, 4);
        Add(head, false);

        (ProgressBar Bar, TextBlock Value, TextBlock Sub, LineChart? Chart) Channel(string label, string name, string strokeKey, Func<HardwareSample, double?> point)
        {
            var row = new Grid { MinHeight = AppearanceService.Space(64) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var scale = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var sub = HomeText("--", 12, "TextSecondaryBrush", mono: true); sub.Margin = new Thickness(12, 0, 0, 0); sub.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(sub, Dock.Right); line.Children.Add(sub);
            var caption = HomeText(label, 14, weight: FontWeights.SemiBold); caption.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(caption, Dock.Left); line.Children.Add(caption);
            var model = HomeText(name, 12, "MutedBrush"); model.VerticalAlignment = VerticalAlignment.Center;
            if (name.Length > 0) model.ToolTip = name;
            line.Children.Add(model);
            scale.Children.Add(line);
            var bar = Gauge(0, strokeKey);
            scale.Children.Add(bar);
            row.Children.Add(scale);

            var value = HomeText("--", 30, "MutedBrush", FontWeights.Medium, mono: true);
            value.MinWidth = 88; value.TextAlignment = TextAlignment.Right; value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 1); row.Children.Add(value);

            LineChart? chart = null;
            if (live)
            {
                // Último minuto: a curva cresce da direita, uma leitura por vez
                chart = new LineChart { Width = 120, Height = 44, Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, StrokeKey = strokeKey, Maximum = 100, Unit = "%", ShowScale = false, ShowGrid = false, SecondsPerSample = HardwareMonitorService.Shared.IntervalSeconds, Capacity = HardwareMonitorService.HistoryLength };
                chart.SetValues(HardwareMonitorService.Shared.History.Select(point));
                System.Windows.Automation.AutomationProperties.SetName(chart, label + ", " + Tr("último minuto"));
                Grid.SetColumn(chart, 2); row.Children.Add(chart);
            }
            Add(Hairline(), false);
            Add(row, true);
            return (bar, value, sub, chart);
        }
        var cpu = Channel("CPU", ShortCpuName(snapshot.Processor), "ChartLineBrush", s => s.Cpu);
        var gpu = Channel("GPU", FirstGpu(snapshot.Graphics), "ChartSecondaryBrush", s => s.Gpu);
        var ram = Channel("RAM", "", "ChartLineBrush", s => s.Ram);

        // Leituras de apoio, menores: rede e espaço do disco do sistema
        var stats = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, AppearanceService.Space(14), 0, 0) };
        TextBlock Stat(string label, string value, string unit)
        {
            var (cell, number) = Reading(label, value, unit, 20);
            stats.Children.Add(cell);
            return number;
        }
        var ping = Stat("Ping", "--", "ms");
        var down = Stat("Download", "--", "Mbps");
        Stat("Disco do sistema", snapshot.StorageGb > 0 ? snapshot.FreePercent.ToString("0", CultureInfo.CurrentCulture) : "--", "% livre");
        Add(Hairline(), false);
        Add(stats, false);

        var first = true;
        void Show((ProgressBar Bar, TextBlock Value, TextBlock Sub, LineChart? Chart) channel, double? value, string sub)
        {
            channel.Bar.Value = value ?? 0;
            channel.Value.Text = value is { } v ? $"{v:0}%" : "--";
            channel.Sub.Text = sub;
        }
        HardwareSample? last = null;
        var lastAt = DateTime.UtcNow;
        _homeLive.Add(s =>
        {
            if (first)
            {
                first = false;
                foreach (var channel in new[] { cpu, gpu, ram }) channel.Value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                // A curva já veio com o histórico do monitor: a leitura mais recente está nela
                if (HardwareMonitorService.Shared.Latest is { } latest && ReferenceEquals(latest, s)) last = s;
            }
            Show(cpu, s.Cpu, (s.CpuMhz ?? cpuInfo.BaseMhz) is { } mhz ? (mhz / 1000).ToString("0.00", CultureInfo.CurrentCulture) + " GHz" : "");
            Show(gpu, s.Gpu, s.GpuTempC is { } t ? $"{t:0} °C" : s.VramUsedGb is { } vu && s.VramTotalGb is { } vt ? $"{vu:0.0} / {vt:0} GB" : "");
            Show(ram, s.Ram, $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0} GB");
            ping.Text = s.PingMs is { } p ? p.ToString("0", CultureInfo.CurrentCulture) : "--";
            var mbps = s.DownBytesPerSec * 8 / 1_000_000;
            down.Text = mbps.ToString(mbps >= 10 ? "0" : "0.0", CultureInfo.CurrentCulture);
            if (ReferenceEquals(last, s)) return;
            last = s;
            // Faltaram leituras (janela escondida): refaz as curvas do histórico, que já inclui esta leitura
            var gap = DateTime.UtcNow - lastAt > TimeSpan.FromSeconds(HardwareMonitorService.Shared.IntervalSeconds * 3 + 2);
            lastAt = DateTime.UtcNow;
            if (gap)
            {
                var history = HardwareMonitorService.Shared.History;
                if (history.Count > 0) last = history[^1];
                cpu.Chart?.SetValues(history.Select(h => (double?)h.Cpu)); gpu.Chart?.SetValues(history.Select(h => h.Gpu)); ram.Chart?.SetValues(history.Select(h => (double?)h.Ram));
                return;
            }
            cpu.Chart?.Push(s.Cpu); gpu.Chart?.Push(s.Gpu); ram.Chart?.Push(s.Ram);
        });
        return panel;
    }

    // ================= Gráfico de carga =================
    /// <summary>
    /// Leituras de CPU e GPU do gráfico num anel fixo: cada leitura nova entra em O(1), em vez de copiar os 15 minutos do
    /// monitor por segundo. Se faltou leitura (janela escondida), o anel é refeito do histórico do monitor.
    /// </summary>
    private sealed class HomeLoadTrace
    {
        private readonly (double Cpu, double Gpu)[] _ring = new (double, double)[HardwareMonitorService.LongHistoryLength];
        private long _total;
        private HardwareSample? _last;
        private DateTime _lastAt;
        public List<double?> Cpu { get; } = new(200);
        public List<double?> Gpu { get; } = new(200);
        public int Count => (int)Math.Min(_total, _ring.Length);

        public void Seed()
        {
            _total = 0;
            foreach (var sample in HardwareMonitorService.Shared.LongHistory) Push(sample);
        }

        public void Add(HardwareSample sample, int interval)
        {
            if (ReferenceEquals(sample, _last)) return;
            if (_total == 0 || DateTime.UtcNow - _lastAt > TimeSpan.FromSeconds(interval * 3 + 2))
            {
                Seed();
                if (ReferenceEquals(sample, _last)) return;
            }
            Push(sample);
        }

        private void Push(HardwareSample sample)
        {
            _ring[_total++ % _ring.Length] = (sample.Cpu, sample.Gpu ?? double.NaN);
            _last = sample; _lastAt = DateTime.UtcNow;
        }

        /// <summary>
        /// Monta as séries do período em até 180 pontos (médias de blocos). Os blocos são alinhados à contagem total, então
        /// uma leitura nova não muda as médias já desenhadas. Devolve o tamanho do bloco e a capacidade do gráfico.
        /// </summary>
        public (int Bucket, int Capacity) Build(int take, int minimum)
        {
            // Com pouco histórico o eixo acompanha o que existe, em vez de mostrar um gráfico quase todo vazio
            var span = Math.Min(take, Math.Max(minimum, Count));
            var bucket = Math.Max(1, (int)Math.Ceiling(span / 180.0));
            var start = Math.Max(_total - span, _total - Count);
            start += (bucket - start % bucket) % bucket;
            Cpu.Clear(); Gpu.Clear();
            for (var i = start; i < _total; i += bucket)
            {
                double cpu = 0, gpu = 0; int cpuCount = 0, gpuCount = 0;
                for (var k = i; k < Math.Min(_total, i + bucket); k++)
                {
                    var (c, g) = _ring[k % _ring.Length];
                    if (!double.IsNaN(c)) { cpu += c; cpuCount++; }
                    if (!double.IsNaN(g)) { gpu += g; gpuCount++; }
                }
                Cpu.Add(cpuCount > 0 ? cpu / cpuCount : null);
                Gpu.Add(gpuCount > 0 ? gpu / gpuCount : null);
            }
            return (bucket, Math.Max(2, (int)Math.Ceiling(span / (double)bucket)));
        }
    }

    private Border AuroraLoadCard()
    {
        var body = new StackPanel();
        var head = new DockPanel();
        var periods = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(periods, Dock.Right); head.Children.Add(periods);
        var titles = new StackPanel();
        var title = HomeText("", 16, weight: FontWeights.SemiBold, wrap: true);
        titles.Children.Add(title);
        var legend = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        void Legend(string key, string text)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
            var swatch = new Border { Width = 14, Height = 2, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            swatch.SetResourceReference(Border.BackgroundProperty, key);
            item.Children.Add(swatch); item.Children.Add(HomeText(text, 12, "MutedBrush"));
            legend.Children.Add(item);
        }
        Legend("ChartLineBrush", "CPU"); Legend("ChartSecondaryBrush", "GPU");
        var partial = HomeText("", 12, "MutedBrush");
        legend.Children.Add(partial);
        titles.Children.Add(legend);
        head.Children.Add(titles);
        body.Children.Add(head);

        var chart = new LineChart { Height = 190, Margin = new Thickness(0, 14, 0, 0), Maximum = 100, Unit = "%", ShowAxes = true, Format = v => $"CPU {v:0}%", SecondFormat = v => $"GPU {v:0}%" };
        System.Windows.Automation.AutomationProperties.SetName(chart, Tr("Gráfico de uso de CPU e GPU"));
        body.Children.Add(chart);
        var empty = Text("O gráfico começa com as primeiras leituras do monitor.", 13, "MutedBrush", wrap: true);
        empty.Margin = new Thickness(0, 14, 0, 0);
        body.Children.Add(empty);

        var trace = new HomeLoadTrace();
        void Redraw()
        {
            var interval = HardwareMonitorService.Shared.IntervalSeconds;
            var take = _homeRangeMinutes * 60 / interval;
            var ready = trace.Count >= 2;
            chart.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
            partial.Visibility = ready && trace.Count < take ? Visibility.Visible : Visibility.Collapsed;
            if (!ready) return;
            var (bucket, capacity) = trace.Build(take, 60 / interval);
            chart.SecondsPerSample = bucket * interval;
            chart.Capacity = capacity;
            chart.SetValues(trace.Cpu, trace.Gpu);
        }
        var options = new List<(int Minutes, Button Button)>();
        void ShowPeriod()
        {
            title.Text = string.Format(Tr(_homeRangeMinutes == 1 ? "Carga no último minuto" : "Carga nos últimos {0} minutos"), _homeRangeMinutes);
            partial.Text = string.Format(Tr("O período cresce até {0} min com as leituras."), _homeRangeMinutes);
            foreach (var (minutes, button) in options)
            {
                var selected = minutes == _homeRangeMinutes;
                if (selected) button.SetResourceReference(BackgroundProperty, "NavSelectedBrush"); else button.Background = Brushes.Transparent;
                button.SetResourceReference(ForegroundProperty, selected ? "TextBrush" : "MutedBrush");
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? Tr("Selecionado") : "");
            }
        }
        foreach (var minutes in new[] { 1, 5, 15 })
        {
            var button = new Button { Content = HomeSegmentText($"{minutes} min") };
            button.SetResourceReference(StyleProperty, "GhostButton");
            button.Padding = new Thickness(12, 6, 12, 6); button.Margin = new Thickness(options.Count == 0 ? 0 : 2, 0, 0, 0);
            var m = minutes;
            button.Click += (_, _) => { _homeRangeMinutes = m; ShowPeriod(); Redraw(); };
            options.Add((minutes, button));
            periods.Children.Add(button);
        }
        ShowPeriod();
        trace.Seed();
        Redraw();
        _homeLive.Add(s => { trace.Add(s, HardwareMonitorService.Shared.IntervalSeconds); Redraw(); });
        var card = HomeCard(body);
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        return card;
    }

    /// <summary>Texto do seletor: segue a cor do botão (selecionado ou não).</summary>
    private static TextBlock HomeSegmentText(string text) => new() { Text = text, FontSize = 13, Tag = Translator.SystemDataTag };

    // ================= Acesso rápido =================
    private Border AuroraQuickCard(int score)
    {
        var analysis = SmartHistory.Default.LastAnalysis;
        var lastTest = PerfLabStore.Default.List().FirstOrDefault();
        var session = GamingService.ActiveSession();
        var entries = new (string Glyph, string Title, string Detail, string Page)[]
        {
            (Glyphs.Lightning, "Otimização inteligente", analysis is null ? Tr("Analise o PC") : string.Format(Tr("{0} ajustes recomendados"), analysis.Recommended), "smart"),
            (Glyphs.Flask, "Laboratório de desempenho", lastTest is null ? Tr("Meça FPS e tempo de quadro") : $"{Tr("Último teste")}: {lastTest.StartedAt:dd/MM}", "perflab"),
            (Glyphs.Fire, "Stress test", Tr("CPU e memória com conferência de erros"), "stress"),
            (Glyphs.Game, "Modo Jogo", session is null ? Tr("Desligado") : session.RecoveryPending ? Tr("Restauração pendente") : Tr("Ativo"), "gaming"),
            (Glyphs.Health, "Saúde do hardware", string.Format(Tr("Saúde {0} de 100"), score), "health"),
        };
        var list = RowList(entries.Select(e => (UIElement)HomeNavRow(e.Glyph, Tr(e.Title), e.Detail, () => NavigateTo(e.Page))));
        return HomeTitled("Acesso rápido", list);
    }

    /// <summary>Põe um título de card (16) no alto de uma <see cref="RowList"/>, com uma ação opcional à direita.</summary>
    private static Border HomeTitled(string title, Border list, FrameworkElement? right = null)
    {
        var rows = (StackPanel)list.Child;
        var head = new DockPanel { Margin = new Thickness(0, AppearanceService.Space(14), 0, AppearanceService.Space(6)) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); right.Margin = new Thickness(12, -4, 0, -4); right.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(right); }
        var text = Text(title, 16, "TextBrush", FontWeights.SemiBold, wrap: true); text.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(text);
        rows.Children.Insert(0, head);
        return list;
    }
}
