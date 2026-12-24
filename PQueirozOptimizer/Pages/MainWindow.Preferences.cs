using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Configurações → Preferências: frequência do monitor ao vivo, avisos de sucesso e exportar/importar as
/// preferências. Importar só lê dados (aparência, modos, tutoriais); nada vindo do arquivo é executado.
/// </summary>
public partial class MainWindow
{
    /// <summary>Frequência do monitor ao vivo.</summary>
    private Grid MonitorIntervalRow()
    {
        var interval = new ComboBox { Width = 190 };
        foreach (var seconds in HardwareMonitorService.AllowedIntervals)
            interval.Items.Add(new ComboBoxItem { Content = Tr(seconds switch { 1 => "A cada 1 s (padrão)", 2 => "A cada 2 s", _ => "A cada 5 s (economia)" }), Tag = seconds });
        interval.SelectedIndex = Math.Max(0, Array.IndexOf(HardwareMonitorService.AllowedIntervals, HardwareMonitorService.Shared.IntervalSeconds));
        interval.SelectionChanged += (_, _) =>
        {
            if (interval.SelectedItem is not ComboBoxItem { Tag: int seconds }) return;
            HardwareMonitorService.Shared.IntervalSeconds = seconds;
            SavePreference(() => _configService.SaveMonitorInterval(seconds));
        };
        return SettingRow("Atualização do monitor ao vivo", "Com que frequência CPU, GPU, memória e rede são lidas. Intervalos maiores usam menos CPU. O monitor já para sozinho com a janela minimizada.", interval);
    }

    private Grid SuccessNoticesRow() => SettingRow("Avisos de sucesso", "Mostra um aviso no canto da tela quando uma ação termina bem. Erros e alertas aparecem sempre.",
        Switch(_configService.Config.SuccessNotifications, on => SavePreference(() => _configService.SaveSuccessNotifications(on))));

    private Grid OnlineArtRow() => SettingRow("Capas dos jogos pela internet", "Baixa as capas da Biblioteca e do Modo Jogo da Steam e da Epic, o que envia a elas o número de cada jogo. Desligado, aparecem só as capas já baixadas e os ícones dos jogos.",
        Switch(_configService.Config.OnlineGameArt, on =>
        {
            GameArtService.OnlineAllowed = on;
            SavePreference(() => _configService.SaveOnlineGameArt(on));
        }));

    private Grid PreferencesBackupRow()
    {
        var export = new Button { Content = "Exportar", Margin = new Thickness(0, 0, 8, 0) };
        export.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "qrztweaks-preferencias.json", Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) != true) return;
            try { _configService.ExportTo(dialog.FileName); ShowToast("Preferências", "Preferências exportadas.", "Success"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowToast("Preferências", ex.Message, "Danger"); }
        };
        var import = new Button { Content = "Importar", Margin = new Thickness(0) };
        import.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) != true) return;
            if (Msg("Trocar as preferências atuais (aparência, modos, tutoriais e monitor) pelas do arquivo? Nenhuma otimização é aplicada.", "Importar preferências",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                _configService.ImportFrom(dialog.FileName);
                HardwareMonitorService.Shared.IntervalSeconds = _configService.Config.MonitorIntervalSeconds;
                GameArtService.OnlineAllowed = _configService.Config.OnlineGameArt;
                AppearanceService.Apply(ConfigService.EffectiveAppearance(_configService.Config));
                _log.Write("SUCCESS", "Preferências importadas de " + Path.GetFileName(dialog.FileName));
                ShowToast("Preferências", "Preferências importadas.", "Success");
                UpdateNavBadges();
                ShowSettings();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ShowToast("Importar preferências", ex.Message, "Danger");
            }
        };
        return SettingRow("Cópia das preferências", "Leva aparência, modos, tutoriais e monitor para outro PC ou para depois de reinstalar. Nenhuma otimização é aplicada.",
            new StackPanel { Orientation = Orientation.Horizontal, Children = { export, import } });
    }
}
