using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Instalação limpa do driver de vídeo com o DDU.</summary>
public partial class MainWindow
{
    private string? _cleanInstaller;

    private void AddDriverClean(StackPanel root)
    {
        var gpus = DriverCleanService.DetectGpus();
        var gpu = gpus.FirstOrDefault(g => g.Vendor != GpuVendor.Intel);
        if (gpu == default) gpu = gpus.FirstOrDefault();
        var vendor = gpu.Vendor;
        var ddu = DriverCleanService.DduPath();

        var site = IconButton(Glyphs.OpenInNew, "Baixar driver oficial");
        site.Click += (_, _) => OpenUrl(DriverCleanService.DriverPage(vendor));
        var pick = IconButton(Glyphs.Folder, _cleanInstaller is null ? "Escolher instalador" : "Trocar instalador");
        pick.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Instalador do driver (*.exe)|*.exe", Title = "Escolha o instalador do driver novo" };
            if (dialog.ShowDialog(this) == true) { _cleanInstaller = dialog.FileName; ShowDrivers(); }
        };
        var run = IconButton(Glyphs.Play, "Iniciar instalação limpa", primary: _cleanInstaller != null);
        run.IsEnabled = _cleanInstaller != null && vendor != GpuVendor.Unknown;
        if (!run.IsEnabled)
        {
            run.ToolTip = vendor == GpuVendor.Unknown ? "Nenhuma placa de vídeo reconhecida." : "Escolha o instalador no passo 2 primeiro.";
            ToolTipService.SetShowOnDisabled(run, true);
        }
        run.Click += async (_, _) =>
        {
            if (Msg(Tr("O app tenta criar um ponto de restauração antes. Se o Windows recusar, a remoção continua.") + "\n\n" + Tr($"O driver de vídeo atual será removido e o PC vai reiniciar sozinho. Depois de entrar no Windows, o instalador \"{Path.GetFileName(_cleanInstaller)}\" abre automaticamente.\n\nSalve seus trabalhos e feche os programas. Continuar?"),
                    "Instalação limpa de driver", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var progress = new Progress<string>(line => { OperationStatus.Text = line; _log.Write("INFO", line); });
            await ExecuteTrackedAsync("Instalação limpa de driver", async _ =>
            {
                // O DDU reinicia o PC no meio do processo: a trava de desligamento não pode segurá-lo
                AllowShutdownDuringOperation();
                await new DriverCleanService(_log).RunCleanInstallAsync(vendor, _cleanInstaller!, progress);
            });
        };

        root.Children.Add(OptGroupTitle("Instalação limpa de driver (DDU)",
            "Remove completamente o driver de vídeo atual com o Display Driver Uninstaller, reinicia e abre o instalador do driver novo assim que você entrar no Windows. Resolve travadas, telas pretas e restos de drivers antigos."));
        // O reinício acontece sozinho: o aviso vem antes dos passos, não só na confirmação
        var facts = Responsive(new UniformGrid { Columns = 2 }, 280, 2);
        facts.Children.Add(OptFact(Glyphs.Warning, "WarningBrush", "O PC reinicia sozinho", "Salve seus trabalhos e feche os programas antes do passo 3."));
        facts.Children.Add(OptFact(Glyphs.Undo, "TextSecondaryBrush", "Para desfazer", "O app tenta criar um ponto de restauração antes. Se o Windows recusar, a remoção continua."));
        root.Children.Add(facts);

        var second = OptNumberedRow(2, "Escolha o instalador", _cleanInstaller is null ? "O arquivo .exe que você baixou." : Path.GetFileName(_cleanInstaller), pick);
        if (_cleanInstaller != null) OptRowTexts(second).Children.OfType<TextBlock>().Last().Tag = Translator.SystemDataTag;
        root.Children.Add(RowList(new[]
        {
            OptNumberedRow(1, "Baixe o driver novo", gpu == default ? "Nenhuma placa de vídeo reconhecida." : $"Placa detectada: {gpu.Name}", site),
            second,
            OptNumberedRow(3, "Remova e reinstale", ddu is null ? "Tentativa de ponto de restauração, DDU, reinício e instalação. O DDU será baixado antes." : "Tentativa de ponto de restauração, DDU, reinício e instalação.", run),
        }));
    }
}
