using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.BiosAdvisor.Detector;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// QRZTWEAKS COMMAND CENTER: o que está ativo, a última análise, o último teste, alertas e ações rápidas.
/// Só mostra o que foi lido de verdade; o que não existe aparece como "sem dados", nunca como número inventado.
/// </summary>
public partial class MainWindow
{
    internal static string GoalTitle(OptimizationGoal goal) => Goals.First(g => g.Goal == goal).Title;

    private CompactMonitorWindow? _compact;

    /// <summary>Abre (ou traz para frente) a janela do modo compacto. Ela fecha junto com o app.</summary>
    private void OpenCompactMonitor()
    {
        if (_compact is { IsVisible: true }) { _compact.Activate(); return; }
        // FPS da captura do Laboratório ou, com o overlay ligado, do contador ETW (jogo em primeiro plano)
        _compact = new CompactMonitorWindow(() => _capture?.Samples.LastOrDefault()?.Fps ?? (FrameMonitor.Shared.Running ? FrameMonitor.Shared.GetForegroundStats()?.Fps : null),
            () => SmartHistory.Default.LastAnalysis?.Goal is { } g ? Translator.Tr(GoalTitle(g)) : Translator.Tr("nenhum objetivo analisado"));
        _compact.Closed += (_, _) => _compact = null;
        _compact.Show();
    }

    /// <summary>Alertas atuais, do mais importante para o menos.</summary>
    private List<(string Text, string Tone, string? Page)> CommandAlerts(SystemSnapshot snapshot)
    {
        var alerts = new List<(string, string, string?)>();
        if (GamingService.ActiveSession() is { RecoveryPending: true }) alerts.Add(("Restauração do Modo Jogo pendente", "Danger", "gaming"));
        if (snapshot.FreePercent < 10) alerts.Add(($"Pouco espaço livre no disco ({snapshot.FreePercent:0}%)", "Warning", "tools")); // DiskLens e limpeza ficam em Utilitários
        if (_pendingUpdate is { } u) alerts.Add(($"Atualização disponível: {u.LatestVersion}", "Info", "updates"));
        if (GamingService.ActiveSession() is { RecoveryPending: false }) alerts.Add(("Modo Jogo ativo", "Info", "gaming"));
        return alerts;
    }
}
