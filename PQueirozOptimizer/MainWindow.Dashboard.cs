using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PQueirozOptimizer.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Início: a leitura do sistema e a ordem dos blocos — avisos, painel de instrumentos, carga, acesso rápido,
/// otimizações, este PC e atividade recente. As peças ficam em HomeAurora, HomeStatus e HomeCards.
/// </summary>
public partial class MainWindow
{
    /// <summary>Pontuação simples de 0 a 100 a partir do espaço livre e do tempo ligado.</summary>
    private static (int Score, string Headline, string Tone) HealthScore(SystemSnapshot snapshot)
    {
        var score = 100.0;
        var free = snapshot.FreePercent;
        if (snapshot.StorageGb > 0) { if (free < 10) score -= 35; else if (free < 20) score -= 20; else if (free < 30) score -= 8; }
        var hours = snapshot.Uptime.TotalHours;
        if (hours > 24 * 7) score -= 20; else if (hours > 24 * 3) score -= 10;
        if (!snapshot.IsAdministrator) score -= 5;
        var value = (int)Math.Round(Math.Clamp(score, 0, 100));
        return value switch
        {
            >= 85 => (value, "Seu PC está em ótima forma", "Success"),
            >= 65 => (value, "Seu PC está bem, com alguns pontos de atenção", "Warning"),
            _ => (value, "Seu PC precisa de atenção", "Danger"),
        };
    }

    private Task<SystemSnapshot>? _snapshotRead;
    private DateTime _snapshotReadAt;
    private SystemSnapshot? FreshSnapshot => _snapshot is { } s && DateTime.Now - _snapshotReadAt < TimeSpan.FromMinutes(5) ? s : null;

    /// <summary>Lê o sistema e reaproveita a leitura por alguns minutos; cada operação concluída a descarta.</summary>
    private async Task<SystemSnapshot> ReadSnapshotAsync()
    {
        if (FreshSnapshot is { } cached) return cached;
        _snapshotRead ??= Task.Run(_system.Read);
        try { _snapshot = await _snapshotRead; _snapshotReadAt = DateTime.Now; return _snapshot; }
        finally { _snapshotRead = null; }
    }

    /// <summary>Botão Atualizar do Início: lê tudo de novo (sistema, unidades, indicadores).</summary>
    private void RefreshHome()
    {
        HomeData.Invalidate();
        _snapshotReadAt = default;
        _ = RenderDashboardAsync();
    }

    /// <summary>Grade responsiva do Início: 4 colunas em telas largas, 2 em médias, 1 em estreitas.</summary>
    private static QrzGrid HomeGrid(double minColumn = 290) => new()
    {
        MinColumnWidth = minColumn * AppearanceService.CardScale, MaxColumns = 4, AllowedColumns = new[] { 1, 2, 4 },
        ColumnGap = AppearanceService.Space(16), RowGap = AppearanceService.Space(16), Margin = new Thickness(0, 0, 0, AppearanceService.Space(16)),
    };

    private static T Span<T>(T element, int span) where T : UIElement { QrzGrid.SetSpan(element, span); return element; }

    private async Task RenderDashboardAsync()
    {
        PageTitle.Text = "Início";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        _homeLive.Clear();
        _homeRoot = root;
        PageActions.Children.Clear();
        PageActions.Children.Add(RoundIcon(Glyphs.Pin, "Modo compacto (segundo monitor)", OpenCompactMonitor));
        PageActions.Children.Add(RoundIcon(Glyphs.Refresh, "Ler o sistema e os indicadores de novo", RefreshHome));
        try
        {
            // As leituras mais pesadas (WMI) rodam em paralelo com a leitura do sistema, fora da tela
            // O Início só precisa da frequência base da CPU; discos, memória e rede detalhados ficam para o Meu PC
            var extras = Task.Run(HomeData.Cpu);
            var snapshot = FreshSnapshot;
            if (snapshot is null || !extras.IsCompleted)
            {
                var read = snapshot is null ? ReadSnapshotAsync() : Task.FromResult(snapshot);
                // A leitura costuma ser rápida: o esqueleto só aparece se ela demorar
                var both = Task.WhenAll(read, extras);
                if (await Task.WhenAny(both, Task.Delay(150)) != both) root.Children.Add(LoadingRows(Tr("Lendo o sistema…"), 5));
                snapshot = await read;
                StartupProfiler.Mark("snapshot-read");
            }
            // A frequência base só serve de reserva no medidor da CPU: um WMI lento na primeira abertura não segura o Início
            var cpuInfo = await Task.WhenAny(extras, Task.Delay(300)) == extras ? extras.Result : new CpuInfo(0, Environment.ProcessorCount, null);
            // O usuário pode ter trocado de página (ou reaberto o Início) durante a leitura
            if (_currentPage != "dashboard" || !ContentHost.Children.Contains(root)) return;
            root.Children.Clear();
            SetAdminState(snapshot.IsAdministrator);
            RefreshAlertsDot();

            _updateSlot = new StackPanel();
            root.Children.Add(_updateSlot);
            ShowUpdateBanner();
            if (NewLookBanner() is { } offer) root.Children.Add(offer);
            var notices = new StackPanel();
            root.Children.Add(notices);
            _ = FillDashboardNoticesAsync(notices);

            var prefs = AppearanceService.Current;
            var (score, headline, _) = HealthScore(snapshot);

            // 1. Painel de instrumentos: saúde com a ação principal e os canais de CPU, GPU e RAM
            root.Children.Add(AuroraPanel(snapshot, cpuInfo, score, headline, prefs));
            // 2. Carga de CPU e GPU (1, 5 ou 15 min), na largura toda
            if (prefs.DashboardLive) root.Children.Add(AuroraLoadCard());

            // Favoritos (Ctrl+K → estrela)
            if (FavoritesRow() is { } favorites) { favorites.SetValue(MarginProperty, new Thickness(0, 0, 0, AppearanceService.Space(12))); root.Children.Add(favorites); }

            // 3. Duas colunas: o que fazer (atalhos, atividade) e como está (otimizações, este PC)
            var left = new StackPanel(); var right = new StackPanel();
            if (prefs.DashboardQuickActions) HomeStack(left, AuroraQuickCard(score));
            if (prefs.DashboardActivity) HomeStack(left, RecentActivity());
            if (prefs.DashboardStatus) AuroraStatusColumn(right, snapshot, showHardware: !prefs.DashboardHardware);
            if (left.Children.Count + right.Children.Count > 0) root.Children.Add(HomeColumns(left, right));

            // Primeira leitura já desenhada (o monitor atualiza a cada segundo depois)
            if (HardwareMonitorService.Shared.Latest is { } latest) foreach (var update in _homeLive) update(latest);
            AnimatePageIn();
        }
        catch (Exception ex)
        {
            root.Children.Clear();
            root.Children.Add(ErrorState("Não foi possível ler o sistema", ex.Message, RefreshHome));
            _log.Write("ERROR", ex.Message);
        }
    }

    /// <summary>
    /// Convite único para o tema novo: quem tinha escolhido outro tema continua com ele até aceitar.
    /// A escolha fica guardada (não aparece de novo depois de aplicar ou dispensar).
    /// </summary>
    private Border? NewLookBanner()
    {
        // Identificador novo no visual 4.0: quem dispensou o convite de um tema anterior vê este uma vez
        const string offerId = "redesign-bancada";
        if (AppearanceService.Current.Theme == ThemeMode.Dark || _configService.IsTutorialCompleted(offerId)) return null;
        Border? card = null;
        void Done()
        {
            try { _configService.SetTutorialCompleted(offerId, true); }
            catch (System.IO.IOException ex) { _log.Write("WARN", "Preferências não foram salvas: " + ex.Message); }
        }
        // Botão comum: o principal do Início é o da saúde
        var apply = IconButton(Glyphs.Check, "Aplicar o tema");
        apply.Click += (_, _) => { Done(); var next = AppearanceService.Current.Clone(); next.Theme = ThemeMode.Dark; SaveAppearance(next); };
        var later = GhostButton("Agora não");
        later.Click += (_, _) => { Done(); if (card?.Parent is Panel parent) parent.Children.Remove(card); };
        card = RowList(new UIElement[] { BenchRow(Glyphs.Palette, "Novo visual do Qrztweaks", "O tema padrão ganhou outro desenho: fundo preto, painéis chapados e leituras em fonte mono. Seu tema atual continua disponível em Configurações → Aparência.", later, apply) });
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        return card;
    }
}
