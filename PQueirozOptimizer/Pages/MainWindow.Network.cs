using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    private NetworkService? _network;
    private NetworkService Network => _network ??= new NetworkService(_log);
    private SpeedResult? _lastSpeed;
    private Dictionary<string, double?>? _dnsTimes;

    #region Network Page
    private void ShowNetwork()
    {
        PageTitle.Text = "Rede";
        PageBadge.Visibility = Visibility.Visible;
        PageBadgeText.Text = "DNS: " + NetworkService.CurrentDnsLabel();
        var root = new StackPanel();
        root.Children.Add(Mark(SpeedTestCard(), "network.speed"));
        root.Children.Add(Mark(DnsCard(), "network.dns"));
        root.Children.Add(GamesSplit(LatencyTweakCard(), AdaptersCard(), 760, 16, 1, 0));
        root.Children.Add(Mark(NetworkRepairCard(), "network.repair"));
        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private Border SpeedTestCard()
    {
        var s = _lastSpeed;
        var run = IconButton(Glyphs.Play, s is null ? "Iniciar teste" : "Testar de novo", primary: true);
        run.Click += async (_, _) =>
        {
            var progress = new Progress<string>(line => OperationStatus.Text = line);
            SetBusy(run, true);
            try
            {
                await ExecuteTrackedAsync("Teste de velocidade", async token =>
                {
                    try
                    {
                        _lastSpeed = await NetworkService.RunSpeedTestAsync(progress, token);
                        _log.Write("SUCCESS", $"Teste de velocidade: ↓ {_lastSpeed.DownloadMbps:0.0} Mbps · ↑ {_lastSpeed.UploadMbps:0.0} Mbps · ping {_lastSpeed.Latency.AverageMs:0} ms");
                    }
                    catch (HttpRequestException ex) { throw new InvalidOperationException("Teste de velocidade falhou: " + ex.Message); }
                });
            }
            finally { SetBusy(run, false); }
            if (_currentPage == "network") ShowNetwork();
        };

        // As leituras ficam ao lado do texto na janela larga e embaixo dele na estreita (o título não é mais espremido)
        var results = HomeGrid(112);
        results.AllowedColumns = new[] { 1, 2, 3 }; results.MaxColumns = 3; results.ColumnGap = 24; results.RowGap = 16; results.MinWidth = 380;
        void Stat(string label, string? value, string unit, string brush = "TextBrush") => results.Children.Add(Reading(label, value ?? "--", unit, 24, value is null ? "MutedBrush" : brush).Panel);
        Stat("Download", s is null ? null : $"{s.DownloadMbps:0.0}", "Mbps");
        Stat("Upload", s is null ? null : $"{s.UploadMbps:0.0}", "Mbps");
        Stat("Ping", s?.Latency.AverageMs is { } ping ? $"{ping:0}" : null, "ms", PingTone(s?.Latency.AverageMs));
        if (s != null)
        {
            Stat("Jitter", s.Latency.JitterMs is { } jitter ? $"{jitter:0.0}" : null, "ms", s.Latency.JitterMs is > 15 ? "WarningBrush" : "TextBrush");
            Stat("Perda de pacotes", $"{s.Latency.LossPercent:0}", "%", s.Latency.LossPercent > 0 ? "DangerBrush" : "TextBrush");
            Stat("Ping mín. / máx.", s.Latency.MinMs is { } min && s.Latency.MaxMs is { } max ? $"{min:0}/{max:0}" : null, "ms");
        }
        return GamesLead(s is null ? "Quão rápida e estável é a sua conexão?" : SpeedVerdict(s),
            "Mede download, upload, ping, jitter e perda de pacotes nos servidores da Cloudflare. Leva cerca de 25 segundos.", results, null, run);
    }

    private static string PingTone(double? ping) => ping switch { null or < 40 => "TextBrush", < 90 => "WarningBrush", _ => "DangerBrush" };

    private static string SpeedVerdict(SpeedResult s)
    {
        if (s.Latency.LossPercent >= 5) return "Conexão instável: há perda de pacotes";
        if (s.Latency.JitterMs > 20) return "Ping oscilando bastante (jitter alto)";
        if (s.Latency.AverageMs > 90) return "Ping alto para jogos online";
        return s.DownloadMbps >= 50 ? "Conexão ótima para jogar e transmitir" : "Conexão boa para jogar";
    }

    /// <summary>
    /// Servidores DNS em lista: o tempo medido alinhado numa coluna, o mais rápido em texto e o que está em uso marcado.
    /// </summary>
    private FrameworkElement DnsCard()
    {
        var bench = IconButton(Glyphs.Speed, "Medir DNS");
        bench.Click += async (_, _) =>
        {
            SetBusy(bench, true);
            try { await ExecuteTrackedAsync("Medindo servidores DNS", async token => _dnsTimes = await NetworkService.BenchmarkDnsAsync(token)); }
            finally { SetBusy(bench, false); }
            if (_currentPage == "network") KeepScroll(ShowNetwork);
        };
        bench.VerticalAlignment = VerticalAlignment.Top; bench.Margin = new Thickness(16, 0, 0, 0);
        var head = new DockPanel();
        DockPanel.SetDock(bench, Dock.Right); head.Children.Add(bench);
        head.Children.Add(SectionHeader("Servidor DNS", "Traduz nomes de sites e servidores de jogos. Um DNS rápido acelera conexões e o login nos jogos.", "dns"));
        var current = NetworkService.CurrentDnsLabel();
        var fastest = _dnsTimes?.Where(t => t.Value.HasValue).OrderBy(t => t.Value).Select(t => t.Key).FirstOrDefault();
        var rows = new List<UIElement>();
        foreach (var provider in NetworkService.DnsProviders)
        {
            var isCurrent = provider.Name == current;
            var side = new List<FrameworkElement>();
            if (_dnsTimes != null && _dnsTimes.TryGetValue(provider.Id, out var ms))
            {
                if (provider.Id == fastest) side.Add(Text("Mais rápido", 13, "SuccessBrush"));
                var time = Text(ms is { } m ? $"{m:0} ms" : "sem resposta", 14, ms is null ? "MutedBrush" : "TextBrush", FontWeights.Medium);
                time.MinWidth = 56; time.TextAlignment = TextAlignment.Right; time.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
                side.Add(time);
            }
            var slot = new Grid { Width = 88 };
            if (isCurrent) { var pill = Pill("Em uso", "Success"); pill.HorizontalAlignment = HorizontalAlignment.Right; pill.VerticalAlignment = VerticalAlignment.Center; slot.Children.Add(pill); }
            else
            {
                var use = new Button { Content = "Usar", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0) };
                System.Windows.Automation.AutomationProperties.SetName(use, Tr("Usar") + ": " + Tr(provider.Name));
                use.Click += async (_, _) =>
                {
                    SetBusy(use, true);
                    try { await ExecuteTrackedAsync("Alterando DNS para " + provider.Name, async _ => await Network.SetDnsAsync(provider)); }
                    finally { SetBusy(use, false); }
                    if (_currentPage == "network") KeepScroll(ShowNetwork);
                };
                slot.Children.Add(use);
            }
            side.Add(slot);
            rows.Add(BenchRow(null, provider.Name, provider.Servers.Length > 0 ? $"{string.Join(" · ", provider.Servers)} — {provider.Description}" : provider.Description, side.ToArray()));
        }
        return GamesSection(head, RowList(rows));
    }

    private Border LatencyTweakCard()
    {
        var applied = Network.IsLatencyTweakApplied;
        var panel = new StackPanel();
        panel.Children.Add(GamesHead("Latência de rede para jogos",
            "Desliga o algoritmo de Nagle e o ACK atrasado nos adaptadores conectados: pacotes pequenos saem na hora, sem esperar para serem agrupados. Não altera a velocidade da internet.",
            applied ? Pill("Aplicado", "Success") : null));
        var toggle = applied ? IconButton(Glyphs.Undo, "Reverter") : SecondaryButton(Glyphs.Check, "Aplicar ajustes");
        toggle.HorizontalAlignment = HorizontalAlignment.Left; toggle.Margin = new Thickness(0, 16, 0, 0);
        toggle.Click += (_, _) =>
        {
            try
            {
                if (applied) Network.RevertLatencyTweak(); else Network.ApplyLatencyTweak();
                OperationStatus.Text = applied ? "Ajustes de latência revertidos." : "Ajustes de latência aplicados. Reconecte a rede ou reinicie para valer em todos os programas.";
                KeepScroll(ShowNetwork);
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { Msg(ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        panel.Children.Add(toggle);
        return Surface(panel);
    }

    private Border AdaptersCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(GamesHead("Conexões ativas", null));
        var adapters = NetworkService.ActiveAdapters();
        if (adapters.Count == 0) { var none = Text("Nenhuma conexão com a internet encontrada.", 13, "MutedBrush", wrap: true); none.Margin = new Thickness(0, 8, 0, 0); panel.Children.Add(none); }
        foreach (var a in adapters)
        {
            if (panel.Children.Count > 1) panel.Children.Add(Hairline());
            var speed = Text(a.Speed, 14, "TextBrush", FontWeights.Medium); speed.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            var row = BenchRow(null, $"{a.Name} · {a.Type}", a.Description, speed);
            row.Children.OfType<StackPanel>().First().Children.OfType<TextBlock>().Last().Tag = Translator.SystemDataTag;
            panel.Children.Add(row);
        }
        if (adapters.Any(a => a.Type == "Wi-Fi")) panel.Children.Add(Text("Dica: para jogar, o cabo de rede tem ping mais baixo e estável que o Wi-Fi.", 13, "MutedBrush", wrap: true));
        return Surface(panel);
    }

    private FrameworkElement NetworkRepairCard()
    {
        Button Repair(Button button, Func<Task> run)
        {
            button.Click += async (_, _) => { SetBusy(button, true); try { await run(); } finally { SetBusy(button, false); } };
            return button;
        }
        var flush = Repair(IconButton(Glyphs.Broom, "Limpar"), async () => await ExecuteTrackedAsync("Limpando cache DNS", async _ => await Network.FlushDnsAsync()));
        var time = Repair(IconButton(Glyphs.Clock, "Sincronizar"), async () => await ExecuteTrackedAsync("Sincronizando relógio", async _ =>
        {
            if (!await Network.SyncTimeAsync()) throw new InvalidOperationException("Não foi possível sincronizar o relógio agora. Verifique a conexão.");
        }));
        var reset = Repair(DangerButton(Glyphs.Refresh, "Redefinir"), async () =>
        {
            if (Msg("Redefinir a rede? Configurações de IP fixo e de VPN podem precisar ser refeitas, e o PC precisa ser reiniciado em seguida.", "Redefinir rede", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var progress = new Progress<string>(line => { OperationStatus.Text = line; _log.Write(line.StartsWith("[ERRO]") ? "ERROR" : "INFO", line); });
            await ExecuteTrackedAsync("Redefinindo rede", async _ => await Network.ResetNetworkAsync(progress));
        });
        return GamesSection(SectionHeader("Reparos de rede", "Resolvem a maioria dos problemas de conexão, DNS e login em jogos.", "network-repair"), RowList(new UIElement[]
        {
            BenchRow(null, "Limpar cache DNS", "Resolve sites e servidores que não abrem depois de mudarem de endereço.", flush),
            BenchRow(null, "Sincronizar relógio", "Relógio errado causa falha de login, de certificado e de anti-cheat em jogos.", time),
            BenchRow(null, "Redefinir rede", "Reinicia Winsock e TCP/IP. Use quando nada mais funcionar.\nConfigurações de IP fixo e de VPN podem precisar ser refeitas.", Pill("Precisa reiniciar", "Warning"), reset),
        }));
    }

    #endregion
}
