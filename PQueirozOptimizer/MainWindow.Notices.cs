using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Avisos da Visão geral que pedem uma ação rápida: ajustes do app que o Windows desfez sozinho e monitor
/// rodando abaixo da taxa de atualização que ele aceita.
/// </summary>
public partial class MainWindow
{
    /// <summary>Lê os dois estados fora da tela (registro e modos do monitor) e mostra só o que precisar de atenção.</summary>
    private async Task FillDashboardNoticesAsync(Panel slot)
    {
        var store = new RegistryTweakStore();
        IReadOnlyList<RegistryTweakStore.AppliedTweak> reset;
        IReadOnlyList<DriftedValue> scriptReset;
        DisplayRefresh? display;
        try
        {
            (reset, scriptReset, display) = await Task.Run(() =>
                (store.ListReset(), ScriptTweakDrift.Find(System.IO.Path.Combine(SnapshotDirectory, "ultima_otimizacao.json")), DisplayService.Primary()));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException)
        {
            _log.Write("WARN", "Avisos do painel: " + ex.Message);
            return;
        }
        // O painel pode ter sido redesenhado (ou trocado de página) durante a leitura
        if (_currentPage != "dashboard" || slot.Parent is not Panel root || !ContentHost.Children.Contains(root)) return;
        slot.Children.Clear();
        if (reset.Count > 0 || scriptReset.Count > 0) slot.Children.Add(ResetTweaksBanner(store, reset, scriptReset, slot));
        if (display is { BelowMax: true }) slot.Children.Add(RefreshRateBanner(display, slot));

        // A hora do servidor chega com a consulta de atualização, logo depois de abrir: espera um pouco por ela
        var reading = ClockCheck.FirstReadingAsync;
        if (await Task.WhenAny(reading, Task.Delay(12000)) != reading) return;
        if (ClockCheck.IsOff(ClockCheck.Offset) && _currentPage == "dashboard" && slot.Parent is Panel again && ContentHost.Children.Contains(again))
            slot.Children.Add(ClockBanner(ClockCheck.Offset!.Value, slot));
    }

    private Border ClockBanner(TimeSpan offset, Panel slot)
    {
        var sync = SecondaryButton(Glyphs.Clock, "Sincronizar agora");
        Border? card = null;
        sync.Click += async (_, _) =>
        {
            SetBusy(sync, true);
            try
            {
                if (await Network.SyncTimeAsync())
                {
                    ClockCheck.Clear();
                    ShowToast("Relógio sincronizado", "A hora do Windows foi acertada pela internet.");
                    slot.Children.Remove(card);
                }
                else ShowActionToast("Não foi possível sincronizar", "Confira em Configurações → Hora e idioma → Data e hora se \"Definir horário automaticamente\" está ligado.", "Warning",
                    "Abrir Data e hora", () => OpenUrl("ms-settings:dateandtime"));
            }
            catch (Exception ex)
            {
                // Evento async: sem captura, uma falha ao chamar o w32tm fecharia o app
                _log.Write("ERROR", "Sincronizar relógio: " + ex.Message);
                ShowActionToast("Não foi possível sincronizar", ex.Message, "Warning", "Abrir Data e hora", () => OpenUrl("ms-settings:dateandtime"));
            }
            finally { SetBusy(sync, false); }
        };
        card = NoticeBanner(Glyphs.Clock, "Warning", $"O relógio do Windows está {ClockCheck.Describe(offset)}",
            "Relógio errado faz launchers e jogos recusarem o login, quebra sites com HTTPS e atrapalha o Windows Update.", sync);
        return card;
    }

    /// <summary>
    /// Aviso do topo do Início: uma linha com ícone no tom, o que aconteceu, o motivo e a ação. A ação é secundária: o
    /// principal da página é o do card de saúde.
    /// </summary>
    private Border NoticeBanner(string glyph, string tone, string title, string detail, params Button[] actions)
    {
        var row = BenchRow(glyph, title, detail, actions);
        if (row.Children[0] is TextBlock icon) { icon.SetResourceReference(TextBlock.ForegroundProperty, tone == "Info" ? "TextSecondaryBrush" : tone + "Brush"); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 1, 14, 0); }
        var card = HomeCard(row);
        card.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(4), AppearanceService.Space(20), AppearanceService.Space(4));
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        return card;
    }

    private Border ResetTweaksBanner(RegistryTweakStore store, IReadOnlyList<RegistryTweakStore.AppliedTweak> reset, IReadOnlyList<DriftedValue> scriptReset, Panel slot)
    {
        // Um nome por ajuste: os do app pelo título, os das otimizações pela etapa que gravou o valor
        var titles = reset.Select(t => t.Title).Concat(scriptReset.Select(v => v.Step.Length > 0 ? v.Step : v.Name)).Distinct().ToList();
        var names = string.Join(", ", titles.Take(3)) + (titles.Count > 3 ? $" e mais {titles.Count - 3}" : "");
        var reapply = SecondaryButton(Glyphs.Refresh, "Reaplicar");
        Border? card = null;
        reapply.Click += async (_, _) =>
        {
            SetBusy(reapply, true);
            try
            {
                // Valores das otimizações: o script regrava, conferindo a mesma lista permitida do Reverter
                if (scriptReset.Count > 0 && !await ExecuteTrackedAsync("Reaplicando ajustes desfeitos", token => _powershell.RunAsync("reaplicar", null, null, token))) return;
                var failed = new List<string>();
                await Task.Run(() =>
                {
                    foreach (var tweak in reset)
                    {
                        try { store.Reapply(tweak.Id); }
                        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.IO.IOException or System.Text.Json.JsonException or System.Security.SecurityException)
                        { failed.Add($"{tweak.Title}: {ex.Message}"); }
                    }
                });
                foreach (var failure in failed) _log.Write("WARN", "Reaplicar ajuste: " + failure);
                if (reset.Count > 0) _log.Write(failed.Count == 0 ? "SUCCESS" : "WARN", $"Ajustes desfeitos pelo Windows reaplicados: {reset.Count - failed.Count} de {reset.Count}");
                if (failed.Count == 0) { ShowToast("Ajustes reaplicados", "Os valores do app voltaram ao registro."); slot.Children.Remove(card); }
                else ShowActionToast("Alguns ajustes não voltaram", failed[0], "Warning", "Ver no Histórico", () => NavigateTo("history"));
            }
            finally { SetBusy(reapply, false); }
        };
        card = NoticeBanner(Glyphs.Undo, "Warning",
            titles.Count == 1 ? "O Windows desfez 1 ajuste do app" : $"O Windows desfez {titles.Count} ajustes do app",
            $"Uma atualização ou outro programa trocou os valores de: {names}. Reaplique para voltar ao que você tinha escolhido.", reapply);
        return card;
    }

    private Border RefreshRateBanner(DisplayRefresh display, Panel slot)
    {
        var apply = SecondaryButton(Glyphs.Monitor, $"Usar {display.MaxHz} Hz");
        Border? card = null;
        apply.Click += async (_, _) =>
        {
            if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
            SetBusy(apply, true);
            try
            {
                var result = await RefreshRateChange.Live(_log).RunAsync(display, token => ConfirmRefreshRateAsync(display.MaxHz, token));
                if (result.Outcome == RefreshRateOutcome.Kept)
                {
                    ShowToast("Taxa de atualização ajustada", $"O monitor agora roda a {display.MaxHz} Hz.");
                    slot.Children.Remove(card);
                }
                else ShowToast(result.Outcome == RefreshRateOutcome.Reverted ? "Taxa anterior mantida" : "Não foi possível alterar", result.Detail, "Warning");
            }
            catch (Exception ex) { _log.Write("ERROR", "Taxa do monitor: " + ex.Message); ShowToast("Não foi possível alterar", ex.Message, "Warning"); }
            finally { SetBusy(apply, false); }
        };
        card = NoticeBanner(Glyphs.Monitor, "Info", $"Seu monitor está em {display.CurrentHz} Hz, mas aceita {display.MaxHz} Hz",
            $"Em {display.Width}x{display.Height}, a taxa maior deixa o movimento mais fluido e reduz o atraso nos jogos. Para voltar: Configurações → Sistema → Tela → Tela avançada.", apply);
        return card;
    }
}
