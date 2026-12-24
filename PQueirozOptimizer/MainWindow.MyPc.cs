using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Controls;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Meu PC: a ficha técnica do computador — identificação com a nota de saúde, indicadores com a explicação de cada um
/// (problemas primeiro), componentes em grupos de rótulo e valor, armazenamento e atalhos de manutenção. Só leitura:
/// nada é alterado nesta página. "Copiar resumo" ajuda a pedir suporte.
/// </summary>
public partial class MainWindow
{
    private sealed record MyPcData(SystemSnapshot Snapshot, CpuInfo Cpu, MemoryInfo Memory, IReadOnlyList<DriveStat> Drives, NetworkInfo Network,
        BoardInfo Board, IReadOnlyList<GpuAdapter> Gpus, OsInfo Os);

    private MyPcData? _myPcData;

    private void ShowMyPc() => _ = RenderMyPcAsync();

    private async Task RenderMyPcAsync()
    {
        PageTitle.Text = "Meu PC";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        _homeLive.Clear();
        _homeRoot = root;
        PageActions.Children.Clear();
        AddPageAction(Glyphs.Copy, "Copiar resumo", () => { if (_myPcData is { } d) CopyText(MyPcSummary(d), Tr("Resumo do PC copiado. Cole no ticket de suporte ou onde precisar.")); })
            .ToolTip = Tr("Copia processador, placa de vídeo, memória, placa-mãe, sistema e armazenamento em texto");
        AddPageAction(Glyphs.Refresh, "Atualizar", () => { HomeData.Invalidate(); _snapshotReadAt = default; _myPcData = null; ShowMyPc(); });
        try
        {
            root.Children.Add(LoadingRows(Tr("Lendo os componentes do computador…"), 6));
            var read = Task.Run(() => (Cpu: HomeData.Cpu(), Memory: HomeData.Memory(), Drives: HomeData.Drives(), Network: HomeData.Network(), Board: HomeData.Board(), Gpus: HomeData.Gpus(), Os: HomeData.Os()));
            var snapshotTask = ReadSnapshotAsync();
            var snapshot = await snapshotTask; var x = await read;
            if (_currentPage != "mypc" || !ContentHost.Children.Contains(root)) return;
            var data = _myPcData = new MyPcData(snapshot, x.Cpu, x.Memory, x.Drives, x.Network, x.Board, x.Gpus, x.Os);
            root.Children.Clear();
            var (score, headline, tone) = HealthScore(snapshot);

            // 1. Que computador é este e como ele está
            root.Children.Add(MyPcOverview(data, score, headline));
            root.Children.Add(MyPcHealth(snapshot, score, tone));

            // 2. Ficha técnica: componentes à esquerda; placa-mãe, sistema e rede à direita
            root.Children.Add(GroupTitle("Ficha técnica", "Lida agora do Windows e do driver de cada componente."));
            var parts = new StackPanel(); var system = new StackPanel();
            HomeStack(parts, CpuSpecs(data));
            HomeStack(parts, GpuSpecs(data));
            HomeStack(parts, MemorySpecs(data));
            HomeStack(system, SystemSpecs(data));
            HomeStack(system, BoardSpecs(data));
            HomeStack(system, NetworkSpecs(data));
            root.Children.Add(HomeColumns(parts, system));

            // 3. Armazenamento e manutenção
            var storage = new StackPanel(); var maintenance = new StackPanel();
            HomeStack(storage, StorageCard(data.Drives));
            HomeStack(maintenance, MaintenanceCard());
            root.Children.Add(HomeColumns(storage, maintenance));

            if (HardwareMonitorService.Shared.Latest is { } latest) foreach (var update in _homeLive) update(latest);
            AnimatePageIn();
        }
        catch (Exception ex)
        {
            root.Children.Clear();
            root.Children.Add(ErrorState("Não foi possível ler o sistema", ex.Message, ShowMyPc));
            _log.Write("ERROR", "Meu PC: " + ex.Message);
        }
    }

    /// <summary>Identificação: nome, sistema e veredito à esquerda; o mostrador da nota à direita.</summary>
    private Border MyPcOverview(MyPcData data, int score, string headline)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(HomeText(Tr("Seu computador"), 13, "MutedBrush"));
        var name = HomeText(Environment.MachineName, 30, weight: FontWeights.SemiBold, wrap: true); name.Margin = new Thickness(0, 2, 0, 2);
        stack.Children.Add(name);
        stack.Children.Add(HomeText(Tr(headline), 16, "TextSecondaryBrush", wrap: true));
        var s = data.Snapshot;
        var os = s.OperatingSystem.Replace("Microsoft ", "") + (data.Os.DisplayVersion is { } version ? $" {version}" : "");
        var line = HomeText($"{os} · {Tr("ligado há")} {s.UptimeText}", 13, "MutedBrush", wrap: true); line.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(line);
        grid.Children.Add(stack);
        var ring = ScoreRing(score, Tr("Saúde"), 128);
        ring.Margin = new Thickness(24, 0, 0, 0);
        ring.ToolTip = string.Format(Tr("Pontuação de saúde: {0} de 100"), score);
        Grid.SetColumn(ring, 1); grid.Children.Add(ring);
        var card = HomeCard(grid);
        card.Padding = new Thickness(AppearanceService.Space(24));
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        return card;
    }

    /// <summary>Os indicadores de saúde com a evidência de cada um; o que pede atenção vem primeiro.</summary>
    private FrameworkElement MyPcHealth(SystemSnapshot snapshot, int score, string tone)
    {
        var host = new StackPanel { Margin = new Thickness(0, 0, 0, AppearanceService.Space(16)) };
        host.Children.Add(LoadingRows(Tr("Verificando os indicadores…"), 2));
        HomeData.HealthAsync(snapshot, score, tone).ContinueWith(task => Dispatcher.BeginInvoke(() =>
        {
            host.Children.Clear();
            if (task.IsFaulted || task.Result is not { } indicators) { host.Children.Add(ErrorState("Não foi possível ler os indicadores agora.", task.Exception?.InnerException?.Message ?? "", ShowMyPc)); return; }
            var rows = indicators.OrderBy(i => i.Tone switch { "Danger" => 0, "Warning" => 1, "Muted" => 3, _ => 2 }).Select(indicator =>
            {
                var status = new StackPanel { Orientation = Orientation.Horizontal };
                status.Children.Add(StatusDot(indicator.Tone));
                var text = HomeText(Tr(indicator.Status), 13, indicator.Tone is "Warning" or "Danger" ? indicator.Tone + "Brush" : "TextSecondaryBrush", FontWeights.Medium, wrap: true);
                text.Margin = new Thickness(8, 0, 0, 0); text.MaxWidth = 210;
                status.Children.Add(text);
                return (UIElement)HomeAsData(BenchRow(null, Tr(indicator.Title), Tr(indicator.Detail), status));
            });
            var open = GhostButton("Abrir a Central de diagnóstico");
            open.Padding = new Thickness(8, 6, 8, 6);
            open.Click += (_, _) => NavigateTo("diagnostics");
            host.Children.Add(HomeTitled("Indicadores do computador", RowList(rows), open));
        }), TaskScheduler.Default);
        return host;
    }

    /// <summary>Grupo da ficha: o que é, o nome do componente e as linhas de rótulo e valor separadas por fio.</summary>
    private Border SpecCard(string label, string title, IEnumerable<UIElement> rows)
    {
        var stack = new StackPanel();
        stack.Children.Add(HomeText(label, 12, "MutedBrush"));
        var name = HomeText(title, 16, weight: FontWeights.SemiBold, wrap: true); name.Margin = new Thickness(0, 2, 0, AppearanceService.Space(10));
        stack.Children.Add(name);
        foreach (var row in rows) { stack.Children.Add(Hairline()); stack.Children.Add(row); }
        var card = HomeCard(stack);
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(16), AppearanceService.Space(20), AppearanceService.Space(10));
        return card;
    }

    /// <summary>Linha da ficha; sem valor, "Indisponível" apagado (nunca um número inventado).</summary>
    private static Grid Spec(string label, string? value, bool mono = false, string brush = "TextBrush") =>
        string.IsNullOrWhiteSpace(value) ? HomeSpecRow(label, Tr("Indisponível"), brush: "MutedBrush").Row : HomeSpecRow(label, value, mono: mono, brush: brush).Row;

    /// <summary>Linha que muda a cada leitura do monitor.</summary>
    private Grid LiveSpec(string label, Func<HardwareSample, string?> read)
    {
        var (row, value) = HomeSpecRow(label, "--", mono: true, brush: "MutedBrush");
        var known = false;
        _homeLive.Add(s =>
        {
            var text = read(s);
            if (known != (text != null)) { known = text != null; value.SetResourceReference(TextBlock.ForegroundProperty, known ? "TextBrush" : "MutedBrush"); }
            value.Text = text ?? Tr("Indisponível");
        });
        return row;
    }

    private static string? Ghz(double? mhz) => mhz is { } value ? (value / 1000).ToString("0.00", CultureInfo.CurrentCulture) + " GHz" : null;
    private static string? ShortDate(DateTime? date) => date?.ToString("dd/MM/yyyy", CultureInfo.CurrentCulture);

    private Border CpuSpecs(MyPcData d) => SpecCard(Tr("Processador"), ShortCpuName(d.Snapshot.Processor), new UIElement[]
    {
        Spec("Nome completo", d.Snapshot.Processor),
        Spec("Núcleos / threads", d.Cpu.Cores > 0 ? $"{d.Cpu.Cores} / {d.Cpu.Threads}" : d.Cpu.Threads.ToString(CultureInfo.CurrentCulture), mono: true),
        Spec("Frequência base", Ghz(d.Cpu.BaseMhz), mono: true),
        LiveSpec("Frequência atual", s => Ghz(s.CpuMhz)),
        LiveSpec("Uso agora", s => Percent(s.Cpu)),
        Spec("Temperatura", null),
    });

    private Border GpuSpecs(MyPcData d)
    {
        var main = d.Gpus.OrderByDescending(g => GpuRank(g.Name)).FirstOrDefault();
        var rows = new List<UIElement>
        {
            Spec("Driver", main?.DriverVersion, mono: true),
            Spec("Data do driver", ShortDate(main?.DriverDate)),
            LiveSpec("Memória de vídeo", s => s.VramUsedGb is { } used && s.VramTotalGb is { } total ? $"{used.ToString("0.0", CultureInfo.CurrentCulture)} / {Gb(total)}" : s.VramTotalGb is { } all ? Gb(all) : null),
            LiveSpec("Temperatura", s => s.GpuTempC is { } t ? $"{t:0} °C" : null),
            LiveSpec("Uso agora", s => s.Gpu is { } g ? Percent(g) : null),
        };
        foreach (var other in d.Gpus.Where(g => g != main)) rows.Add(Spec("Outra placa", other.Name));
        return SpecCard(Tr("Placa de vídeo"), main is { } m ? FirstGpu(m.Name) : FirstGpu(d.Snapshot.Graphics), rows);
    }

    private Border MemorySpecs(MyPcData d) => SpecCard(Tr("Memória"), Gb(d.Snapshot.MemoryGb) + (d.Memory.Type is { } type ? " " + type : ""), new UIElement[]
    {
        Spec("Tipo", d.Memory.Type),
        Spec("Velocidade", d.Memory.SpeedMts is { } mts ? $"{mts} MT/s" : null, mono: true),
        Spec("Módulos", d.Memory.Modules > 0 ? d.Memory.Modules.ToString(CultureInfo.CurrentCulture) : null, mono: true),
        LiveSpec("Em uso agora", s => $"{Gb(s.RamUsedGb)} ({Percent(s.Ram)})"),
    });

    private Border BoardSpecs(MyPcData d)
    {
        var b = d.Board;
        var title = string.Join(" ", new[] { b.Manufacturer, b.Product }.Where(v => !string.IsNullOrWhiteSpace(v)));
        return SpecCard(Tr("Placa-mãe e BIOS"), title.Length > 0 ? title : Tr("Indisponível"), new UIElement[]
        {
            Spec("Fabricante", b.Manufacturer),
            Spec("Modelo", b.Product),
            Spec("BIOS", string.Join(" ", new[] { b.BiosVendor, b.BiosVersion }.Where(v => !string.IsNullOrWhiteSpace(v)))),
            Spec("Data da BIOS", ShortDate(b.BiosDate)),
        });
    }

    private Border SystemSpecs(MyPcData d)
    {
        var s = d.Snapshot;
        return SpecCard(Tr("Sistema"), s.OperatingSystem.Replace("Microsoft ", ""), new UIElement[]
        {
            Spec("Versão", d.Os.DisplayVersion),
            Spec("Build", s.Build, mono: true),
            Spec("Arquitetura", s.Architecture),
            Spec("Windows instalado em", ShortDate(d.Os.InstalledAt)),
            Spec("Tempo ligado", s.UptimeText),
            Spec("Permissão", s.IsAdministrator ? Tr("Administrador") : Tr("Usuário"), brush: s.IsAdministrator ? "TextBrush" : "WarningBrush"),
        });
    }

    private Border NetworkSpecs(MyPcData d) => SpecCard(Tr("Rede"), d.Network.Name ?? Tr("Nenhum adaptador conectado"), new UIElement[]
    {
        Spec("Tipo", d.Network.Kind),
        Spec("Estado", d.Network.Connected ? Tr("Conectado") : Tr("Sem conexão"), brush: d.Network.Connected ? "TextBrush" : "DangerBrush"),
        LiveSpec("Download agora", s => FormatRate(s.DownBytesPerSec)),
        LiveSpec("Upload agora", s => FormatRate(s.UpBytesPerSec)),
        LiveSpec("Latência (1.1.1.1)", s => s.PingMs is { } p ? $"{p:0} ms" : null),
    });

    private Border MaintenanceCard()
    {
        Button Row(string glyph, string title, string detail, Action open) => HomeNavRow(glyph, Tr(title), Tr(detail), open);
        return HomeTitled("Manutenção", RowList(new UIElement[]
        {
            Row(Glyphs.Diagnostic, "Diagnóstico inteligente", "Diagnóstico com evidências e grau de confiança", () => NavigateTo("diagnostics")),
            Row(Glyphs.Devices, "Drivers", "Verificar dispositivos e drivers", () => NavigateTo("drivers")),
            Row(Glyphs.Services, "Serviços", "Abrir grupos de serviços", () => NavigateTo("services")),
            Row(Glyphs.Refresh, "Windows Update", "Reparar o Windows Update", () => OpenFixById("windows-update")),
            Row(Glyphs.Bluetooth, "Bluetooth", "Reparar o Bluetooth", () => OpenFixById("bluetooth")),
            Row(Glyphs.Restore2, "Pontos de restauração", "Criar ou restaurar um ponto de restauração", () => NavigateTo("restore")),
        }));
    }

    /// <summary>Resumo em texto (para colar num ticket de suporte), no idioma da interface.</summary>
    private static string MyPcSummary(MyPcData d)
    {
        var s = d.Snapshot;
        var text = new StringBuilder();
        void Line(string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) text.AppendLine($"{Translator.Tr(label)}: {value}"); }
        text.AppendLine($"Qrztweaks · {Environment.MachineName}");
        Line("Sistema", $"{s.OperatingSystem} {d.Os.DisplayVersion} (build {s.Build}, {s.Architecture})".Replace("  ", " "));
        Line("Processador", $"{s.Processor} · {d.Cpu.Cores}/{d.Cpu.Threads}");
        foreach (var g in d.Gpus) Line("Placa de vídeo", $"{g.Name}" + (g.DriverVersion is { } v ? $" · driver {v}" : "") + (g.DriverDate is { } dd ? $" ({dd:dd/MM/yyyy})" : ""));
        Line("Memória", $"{s.MemoryGb:0.#} GB" + (d.Memory.Type is { } t ? $" {t}" : "") + (d.Memory.SpeedMts is { } mts ? $" · {mts} MT/s" : "") + (d.Memory.Modules > 0 ? $" · {d.Memory.Modules} " + Translator.Tr("módulo(s)") : ""));
        Line("Placa-mãe", string.Join(" ", new[] { d.Board.Manufacturer, d.Board.Product }.Where(x => !string.IsNullOrWhiteSpace(x))));
        Line("BIOS", string.Join(" ", new[] { d.Board.BiosVendor, d.Board.BiosVersion, d.Board.BiosDate?.ToString("dd/MM/yyyy") }.Where(x => !string.IsNullOrWhiteSpace(x))));
        foreach (var drive in d.Drives) Line("Unidade", $"{drive.Name} {drive.MediaType} · {drive.FreeGb:0} GB {Translator.Tr("livres de")} {drive.TotalGb:0} GB".Replace("  ", " "));
        Line("Rede", d.Network.Name is { } n ? $"{d.Network.Kind} {n}".Trim() : null);
        return text.ToString();
    }
}
