using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PQueirozOptimizer.Services;
using PQueirozOptimizer.Models;

namespace PQueirozOptimizer;

/// <summary>Atualizações: verificação, aviso no painel e instalação.</summary>
public partial class MainWindow
{
    private readonly UpdateService _updates = new();
    private StackPanel? _updateSlot;
    private UpdateInfo? _pendingUpdate;

    private async Task CheckForUpdateAsync(bool showPrompt = false)
    {
        try
        {
            var info = await _updates.CheckAsync(AppVersion);
            if (!info.IsAvailable || (string.IsNullOrWhiteSpace(info.AssetUrl) && string.IsNullOrWhiteSpace(info.DownloadUrl))) return;
            _pendingUpdate = info;
            ShowUpdateBanner();
            if (!_operationRunning) OperationStatus.Text = $"Atualização disponível: {info.LatestVersion}";
            // Ao abrir o app: janela com as novidades (depois do tutorial, se ele estiver na tela)
            if (showPrompt)
            {
                while (_tutorialSteps != null) await Task.Delay(500);
                ShowUpdateDialog(info);
            }
        }
        catch (Exception ex)
        {
            // Atualização é opcional e não deve impedir o dashboard
            _log.Write("WARN", "Não foi possível verificar atualizações: " + ex.Message);
        }
    }

    /// <summary>Verificação pedida pelo usuário: sempre dá uma resposta (nova versão, já atualizado ou falha).</summary>
    private async Task CheckForUpdateManuallyAsync(Button button, TextBlock status)
    {
        SetBusy(button, true);
        status.Text = _loc.T("Verificando...", "Checking...");
        try
        {
            var info = await _updates.CheckAsync(AppVersion);
            if (!info.IsAvailable || (string.IsNullOrWhiteSpace(info.AssetUrl) && string.IsNullOrWhiteSpace(info.DownloadUrl)))
            {
                status.Text = _loc.T($"Você já está na versão mais recente ({AppVersion}).", $"You are on the latest version ({AppVersion}).");
                return;
            }
            _pendingUpdate = info;
            status.Text = _loc.T($"Nova versão disponível: {info.LatestVersion}", $"New version available: {info.LatestVersion}");
            if (!_operationRunning) OperationStatus.Text = $"Atualização disponível: {info.LatestVersion}";
            // A mesma janela do aviso ao abrir: mostra as novidades e só instala se o usuário confirmar
            ShowUpdateDialog(info);
        }
        catch (Exception ex)
        {
            status.Text = _loc.T("Não foi possível verificar agora. Confira a conexão com a internet.", "Could not check right now. Check your internet connection.");
            _log.Write("WARN", "Não foi possível verificar atualizações: " + ex.Message);
        }
        finally { SetBusy(button, false); }
    }

    /// <summary>Mostra o aviso de nova versão no painel (é recriado sempre que o painel é redesenhado).</summary>
    private void ShowUpdateBanner()
    {
        if (_pendingUpdate is not { } info || _currentPage != "dashboard" || _updateSlot is null) return;
        var update = SecondaryButton(Glyphs.Download, UpdateService.CanAutoInstall(info) ? $"Atualizar para {info.LatestVersion}" : $"Baixar {info.LatestVersion}");
        update.Click += async (_, _) => await InstallUpdateAsync(info, update);
        var details = GhostButton("Ver novidades");
        details.Click += (_, _) => ShowUpdateDialog(info);
        var bannerCard = NoticeBanner(Glyphs.CloudDownload, "Info", $"Nova versão disponível: {info.LatestVersion}",
            UpdateService.CanAutoInstall(info) ? "Instalador verificado por SHA256 e pela assinatura do Qrztweaks, pronto para atualizar." : "Baixe a versão pela página oficial do GitHub.", details, update);
        _updateSlot.Children.Clear();
        _updateSlot.Children.Add(bannerCard);
    }

    private bool _installingUpdate, _updateFailed;

    private sealed record PendingUpdate(string From, string To, DateTime At);
    private static string PendingUpdatePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PQueirozOptimizer", "update-pending.json");

    /// <summary>Marca a atualização em andamento: na próxima abertura o app confere se ela terminou.</summary>
    private void RecordPendingUpdate(string target)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(PendingUpdatePath)!); File.WriteAllText(PendingUpdatePath, JsonSerializer.Serialize(new PendingUpdate(AppVersion, target, DateTime.Now))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Recuperação após atualização: se a versão aberta é a esperada, confirma; se não, avisa que a instalação não
    /// terminou (o instalador desfaz o que copiou ao falhar) e oferece tentar de novo.
    /// </summary>
    private void CheckUpdateOutcome()
    {
        PendingUpdate? pending;
        try { pending = File.Exists(PendingUpdatePath) ? JsonSerializer.Deserialize<PendingUpdate>(File.ReadAllText(PendingUpdatePath)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { pending = null; }
        if (pending is null) return;
        try { File.Delete(PendingUpdatePath); } catch (IOException) { }
        if (string.Equals(pending.To, AppVersion, StringComparison.OrdinalIgnoreCase))
        {
            _log.Write("SUCCESS", $"Atualizado de {pending.From} para {pending.To}");
            ShowToast("Atualização concluída", $"Qrztweaks {pending.To} instalado.", "Success");
        }
        else if (DateTime.Now - pending.At > TimeSpan.FromMinutes(2))
        {
            _log.Write("WARN", $"A atualização para {pending.To} não foi concluída (versão atual {AppVersion})");
            ShowActionToast("Atualização não concluída", $"O app continua na versão {AppVersion}. Tente atualizar de novo em Configurações → Atualizações ou baixe pelo site.", "Warning",
                "Abrir Atualizações", () => NavigateTo("updates"));
        }
    }

    private async Task InstallUpdateAsync(UpdateInfo info, Button? button)
    {
        _updateFailed = false;
        // A janela de atualização pode estar por cima da barra de estado: o motivo aparece nos dois lugares
        if (_operationRunning) { _updateFailed = true; ReportUpdateProgress("Aguarde a operação em andamento terminar antes de atualizar.", 0); return; }
        if (!UpdateService.CanAutoInstall(info)) { OpenUrl(info.DownloadUrl); return; }
        // O aviso ao abrir e o botão do painel podem pedir a mesma atualização
        if (_installingUpdate) return;
        _installingUpdate = true;
        if (button != null) SetBusy(button, true);
        OperationProgress.Visibility = Visibility.Visible;
        try
        {
            // A verificação pode ser de quando o app abriu: confere de novo para ir direto à versão mais recente
            ReportUpdateProgress("Procurando a versão mais recente...", null);
            try { info = UpdateService.PickNewest(info, await _updates.CheckAsync(AppVersion)); }
            catch (Exception ex) { _log.Write("WARN", "Não foi possível confirmar a versão mais recente; instalando a já encontrada: " + ex.Message); }
            _pendingUpdate = info;
            ReportUpdateProgress("Baixando instalador...", null);
            using var installer = await _updates.DownloadAsync(info, new Progress<(long read, long total)>(p => ReportUpdateProgress(
                p.total > 0 ? $"Baixando instalador... {p.read * 100d / p.total:N0}% ({p.read / 1048576d:N1} de {p.total / 1048576d:N1} MB)" : $"Baixando instalador... {p.read / 1048576d:N1} MB",
                p.total > 0 ? p.read * 100d / p.total : null)));
            ReportUpdateProgress("Instalador verificado (SHA256 e assinatura). Instalando — o app reabre sozinho em instantes...", 100);
            _log.Write("INFO", $"Atualização {info.LatestVersion} verificada (SHA256 e assinatura); iniciando instalação silenciosa.");
            RecordPendingUpdate(info.LatestVersion);
            installer.LaunchSilent();
            await Task.Delay(500);
            Application.Current.Shutdown();
        }
        catch (Exception ex) { _updateFailed = true; ReportUpdateProgress("Falha na atualização: " + ex.Message, 0); _log.Write("ERROR", "Atualização: " + ex.Message); }
        finally { _installingUpdate = false; OperationProgress.Visibility = Visibility.Collapsed; if (button != null) SetBusy(button, false); if (_updateLater != null) _updateLater.IsEnabled = true; }
    }
}
