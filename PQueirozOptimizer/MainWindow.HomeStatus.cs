using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Coluna de estado do Início: o Windows e o espaço de cada disco, e o estado das otimizações (modo ativo, última
/// execução, ajustes confirmados na última análise e backup pendente). Tudo lido de arquivos e do Windows;
/// o que nunca aconteceu aparece como "Nenhuma ainda", não como zero inventado.
/// </summary>
public partial class MainWindow
{
    internal sealed record HomeOptimizationStatus(string Mode, DateTime? LastRun, int? LastRunVerified, int? LastRunTotal, DateTime? AnalysisAt, int? Applied, int? Recommended, int PendingBackupItems, DateTime? BackupAt);

    /// <summary>Reserva os dois lugares na coluna e preenche quando a leitura termina.</summary>
    private void AuroraStatusColumn(StackPanel column, SystemSnapshot snapshot, bool showHardware) => _ = FillStatusColumnAsync(column, snapshot, showHardware);

    /// <summary>Discos e arquivos do histórico são lidos fora da interface; os cards entram quando a leitura termina.</summary>
    private async Task FillStatusColumnAsync(StackPanel column, SystemSnapshot snapshot, bool showHardware)
    {
        var mode = _configService.Config.ActiveProfile;
        // Enquanto lê, a coluna já existe na grade (senão as colunas mudariam de largura quando os cards chegassem)
        var waiting = LoadingRows(Tr("Lendo os discos e o histórico…"), 2);
        column.Children.Add(waiting);
        var (drives, status) = await Task.Run(() => (FixedDrives(), ReadOptimizationStatus(mode, SnapshotDirectory, SmartHistory.Default)));
        // O Início pode ter sido redesenhado (ou a página trocada) durante a leitura
        if (!IsInContent(column)) return;
        column.Children.Remove(waiting);
        HomeStack(column, Mark(AuroraOptimizationCard(status), "home.status"));
        HomeStack(column, AuroraSystemCard(snapshot, drives, showHardware));
    }

    // ================= Este PC =================
    private Border AuroraSystemCard(SystemSnapshot snapshot, List<(string Name, double Free, double Total)> drives, bool showHardware)
    {
        var body = new StackPanel();
        body.Children.Add(HomeCardTitle("Este PC"));
        var windows = snapshot.OperatingSystem.Replace("Microsoft ", "");
        if (!string.IsNullOrWhiteSpace(snapshot.Build)) windows += $" · build {snapshot.Build}";
        body.Children.Add(HomeSpecRow("Windows", windows).Row);
        body.Children.Add(HomeSpecRow("Tempo ligado", snapshot.UptimeText).Row);
        // Processador, vídeo e memória já aparecem no painel; só voltam aqui quando ele está desligado nas preferências
        if (showHardware)
        {
            body.Children.Add(HomeSpecRow("Processador", ShortCpuName(snapshot.Processor)).Row);
            body.Children.Add(HomeSpecRow("Placa de vídeo", FirstGpu(snapshot.Graphics)).Row);
            body.Children.Add(HomeSpecRow("Memória", Gb(snapshot.MemoryGb)).Row);
        }
        var disks = new StackPanel { Margin = new Thickness(0, AppearanceService.Space(8), 0, 0) };
        foreach (var drive in drives)
        {
            var used = drive.Total > 0 ? 100 - drive.Free * 100 / drive.Total : 0;
            disks.Children.Add(HomeDriveRow(drive.Name, null, Tr($"{FormatGb(drive.Free)} livres de {FormatGb(drive.Total)}"), used, used >= 90 ? "WarningBrush" : "AccentBrush"));
        }
        if (disks.Children.Count == 0) disks.Children.Add(Text("Nenhum disco local lido.", 13, "MutedBrush", wrap: true));
        body.Children.Add(disks);
        return HomeCard(body);
    }

    /// <summary>Título de card (16) com uma ação opcional à direita, sem alterar a altura da linha.</summary>
    private static DockPanel HomeCardTitle(string title, FrameworkElement? right = null)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, AppearanceService.Space(8)) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); right.Margin = new Thickness(12, -6, -6, -6); right.VerticalAlignment = VerticalAlignment.Center; dock.Children.Add(right); }
        var text = Text(title, 16, "TextBrush", FontWeights.SemiBold, wrap: true); text.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(text);
        return dock;
    }

    /// <summary>Unidade de disco: letra e nome, espaço livre e a régua do que está usado.</summary>
    private static StackPanel HomeDriveRow(string name, string? detail, string free, double usedPercent, string tone)
    {
        var block = new StackPanel { Margin = new Thickness(0, AppearanceService.Space(6), 0, AppearanceService.Space(6)) };
        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var space = HomeText(free, 12, tone is "AccentBrush" ? "MutedBrush" : tone); space.VerticalAlignment = VerticalAlignment.Center; space.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(space, Dock.Right); line.Children.Add(space);
        var letter = HomeText(name, 13, weight: FontWeights.Medium); DockPanel.SetDock(letter, Dock.Left); line.Children.Add(letter);
        var more = HomeText(detail ?? "", 12, "MutedBrush"); more.Margin = new Thickness(8, 0, 0, 0); more.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(more);
        block.Children.Add(line);
        block.Children.Add(Gauge(usedPercent, tone));
        return block;
    }

    private static string FormatGb(double gb) => gb >= 1000 ? (gb / 1024).ToString("0.0", CultureInfo.CurrentCulture) + " TB" : gb.ToString("0", CultureInfo.CurrentCulture) + " GB";

    /// <summary>Discos fixos prontos (rede e removíveis ficam de fora: podem demorar a responder).</summary>
    private static List<(string Name, double Free, double Total)> FixedDrives()
    {
        var list = new List<(string, double, double)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize <= 0) continue;
                list.Add((drive.Name.TrimEnd('\\'), drive.AvailableFreeSpace / 1073741824d, drive.TotalSize / 1073741824d));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    // ================= Otimizações =================
    /// <summary>Lê o estado das otimizações dos arquivos do app. Arquivo ausente ou ilegível = sem dado.</summary>
    internal static HomeOptimizationStatus ReadOptimizationStatus(string activeMode, string snapshotDirectory, SmartHistory history)
    {
        SmartHistory.Run? lastRun = null; SmartHistory.AnalysisMark? analysis = null;
        try { lastRun = history.Runs.OrderByDescending(r => r.At).FirstOrDefault(); analysis = history.LastAnalysis; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        var pending = 0; DateTime? backupAt = null;
        try
        {
            var latest = Path.Combine(snapshotDirectory, "ultima_otimizacao.json");
            if (File.Exists(latest))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(latest));
                if (json.RootElement.TryGetProperty("Itens", out var items) && items.ValueKind == JsonValueKind.Array) pending = items.GetArrayLength();
                if (json.RootElement.TryGetProperty("Data", out var date) && date.ValueKind == JsonValueKind.String
                    && DateTime.TryParse(date.GetString(), CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.AssumeLocal, out var parsed)) backupAt = parsed;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new(activeMode, lastRun?.At, lastRun?.Verified.Length, lastRun?.Selected.Length, analysis?.At, analysis?.Applied, analysis?.Recommended, pending, backupAt);
    }

    private Border AuroraOptimizationCard(HomeOptimizationStatus status)
    {
        var body = new StackPanel();
        body.Children.Add(HomeCardTitle("Otimizações", QuietIcon(Glyphs.History, "Histórico e reversão", () => NavigateTo("history"))));
        body.Children.Add(HomeSpecRow("Modo ativo", ProfileDisplayName(status.Mode), data: false).Row);
        body.Children.Add(HomeSpecRow("Última otimização", status.LastRun is { } at
            ? Tr($"{at:dd/MM/yyyy HH:mm} · {status.LastRunVerified} de {status.LastRunTotal} confirmados")
            : Tr("Nenhuma ainda")).Row);
        body.Children.Add(HomeSpecRow("Ajustes em vigor", status.AnalysisAt is { } analyzed
            ? Tr($"{status.Applied} aplicados · {status.Recommended} recomendados (análise de {analyzed:dd/MM})")
            : Tr("Analise o PC para saber")).Row);
        body.Children.Add(HomeSpecRow("Backup para desfazer", status.PendingBackupItems > 0
            ? Tr($"{status.PendingBackupItems} itens" + (status.BackupAt is { } b ? $" · {b:dd/MM/yyyy}" : ""))
            : Tr("Nenhum pendente")).Row);
        return HomeCard(body);
    }
}
