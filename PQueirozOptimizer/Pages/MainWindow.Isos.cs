using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    #region ISOs Page
    private const string OfficialWindowsIsoUrl = "https://www.microsoft.com/software-download/windows11";

    private void ShowIsos()
    {
        PageTitle.Text = "Imagens do Windows";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();

        // 1. A imagem oficial é o caminho recomendado
        var downloadOfficial = IconButton(Glyphs.Download, "Baixar ISO Oficial", primary: true);
        downloadOfficial.Click += (_, _) => OpenUrl(OfficialWindowsIsoUrl);
        var mediaTool = IconButton(Glyphs.OpenInNew, "Media Creation Tool");
        mediaTool.Click += (_, _) => OpenUrl("https://go.microsoft.com/fwlink/?linkid=2156295");
        var copyLink = GhostButton("Copiar Link", Glyphs.Document);
        copyLink.Click += (_, _) => CopyText(OfficialWindowsIsoUrl, "Link oficial copiado para a área de transferência!");
        root.Children.Add(Lead("Windows 11 direto da Microsoft",
            "Imagem original e limpa direto da Microsoft. Permite gerar pendrive bootável via Media Creation Tool ou baixar a imagem ISO oficial para instalação limpa.",
            null, downloadOfficial, mediaTool, copyLink));

        // 2. As imagens que a pessoa já tem
        var add = IconButton(Glyphs.Folder, "Adicionar Imagem ISO");
        add.Click += AddIso_Click;
        root.Children.Add(OptGroupTitle("Suas imagens", "Monte uma imagem para abrir como se fosse um DVD, sem gravar nada.", add));
        // O config.json de fábrica repete o Windows oficial, que já é a abertura da página
        var images = _configService.Config.IsoCatalog.Where(iso => !iso.DownloadUrl.Equals(OfficialWindowsIsoUrl, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(iso.LocalPath)).ToList();
        root.Children.Add(images.Count == 0
            ? HomeCard(EmptyState(Glyphs.Disc, "Nenhuma imagem adicionada", "Adicione um arquivo .iso que já está no PC para montar e abrir por aqui."))
            : RowList(images.Select(IsoRow)));

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private Grid IsoRow(IsoEntry iso)
    {
        var hasPath = !string.IsNullOrWhiteSpace(iso.LocalPath);
        var exists = hasPath && File.Exists(iso.LocalPath);
        var status = "Imagem disponível para download / associação";
        if (exists)
        {
            try { status = $"Disponível Localmente • {new FileInfo(iso.LocalPath).Length / 1073741824d:N2} GB"; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status = "Disponível Localmente"; }
        }

        var right = new List<FrameworkElement>();
        if (hasPath && !exists) right.Add(Pill("Arquivo não encontrado", "Warning"));
        if (exists)
        {
            var mount = IconButton(Glyphs.Disc, "Montar ISO");
            mount.Click += async (_, _) => { SetBusy(mount, true); try { await MountIsoAsync(iso.LocalPath); } finally { SetBusy(mount, false); } };
            var unmount = QuietIcon(Glyphs.Undo, "Desmontar");
            unmount.Click += async (_, _) => { unmount.IsEnabled = false; try { await DismountIsoAsync(iso.LocalPath); } finally { unmount.IsEnabled = true; } };
            right.Add(mount); right.Add(unmount);
            right.Add(QuietIcon(Glyphs.Folder, "Abrir Pasta", () => ShowInFolder(iso.LocalPath)));
        }
        else
        {
            var locate = IconButton(Glyphs.Folder, "Localizar no Meu PC");
            locate.Click += (_, _) =>
            {
                var dlg = new OpenFileDialog { Filter = "Imagens ISO (*.iso)|*.iso", Title = $"Localizar arquivo para {iso.Name}" };
                if (dlg.ShowDialog(this) != true) return;
                iso.LocalPath = dlg.FileName;
                SaveIsoCatalog();
                ShowIsos();
            };
            right.Add(locate);
        }
        if (!string.IsNullOrWhiteSpace(iso.DownloadUrl)) right.Add(QuietIcon(Glyphs.Download, "Baixar", () => OpenUrl(iso.DownloadUrl)));
        if (hasPath) right.Add(QuietIcon(Glyphs.Document, "Copiar Caminho", () => CopyText(iso.LocalPath, "Caminho copiado para a área de transferência!")));

        var row = OptSystemRow(BenchRow(Glyphs.Disc, iso.Name, status, right.ToArray()));
        var texts = OptRowTexts(row);
        if (!string.IsNullOrWhiteSpace(iso.Version) && iso.Version != "Custom") texts.Children.Add(Text(iso.Version, 13, "MutedBrush", wrap: true));
        if (!string.IsNullOrWhiteSpace(iso.Description)) { var about = Text(iso.Description, 13, "MutedBrush", wrap: true); about.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(about); }
        if (hasPath)
        {
            var path = Text(iso.LocalPath, 12, "MutedBrush"); path.Margin = new Thickness(0, 4, 0, 0); path.ToolTip = iso.LocalPath; path.Tag = Translator.SystemDataTag;
            path.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            texts.Children.Add(path);
        }
        return row;
    }

    private void SaveIsoCatalog()
    {
        try { _configService.Save(); }
        catch (IOException ex) { _log.Write("WARN", "Preferências não foram salvas: " + (ex.InnerException?.Message ?? ex.Message)); }
    }

    private void AddIso_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Selecionar Imagem ISO do Windows",
            Filter = "Imagens ISO (*.iso)|*.iso|Todos os Arquivos (*.*)|*.*",
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        if (dialog.ShowDialog(this) != true) return;

        var fileName = Path.GetFileNameWithoutExtension(dialog.FileName);
        _configService.Config.IsoCatalog.Add(new IsoEntry
        {
            Name = fileName,
            LocalPath = dialog.FileName,
            Version = "Custom",
            Architecture = "x64",
            Description = "Imagem ISO personalizada adicionada pelo usuário."
        });
        SaveIsoCatalog();
        OperationStatus.Text = $"ISO '{fileName}' adicionada com sucesso!";
        ShowIsos();
    }

    private async Task MountIsoAsync(string isoPath)
    {
        if (!File.Exists(isoPath))
        {
            Msg($"O arquivo ISO não foi localizado:\n{isoPath}", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var driveLetter = await PowerShellBridge.RunScriptAsync(
                "$img = Mount-DiskImage -ImagePath $env:PQO_ISO -PassThru; $vol = ($img | Get-Volume); if ($vol) { $vol.DriveLetter }",
                new Dictionary<string, string> { ["PQO_ISO"] = isoPath });

            if (!string.IsNullOrWhiteSpace(driveLetter))
            {
                var path = $"{driveLetter}:\\";
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", path) { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception ex) { _log.Write("WARN", "Não foi possível abrir a pasta: " + ex.Message); }
                Msg($"A imagem ISO foi montada na unidade {path} e aberta no Explorador de Arquivos.", "ISO Montada", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                Msg("A imagem ISO foi montada com sucesso. Acesse 'Este Computador' para visualizar a unidade.", "ISO Montada", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            Msg($"Falha ao montar ISO: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private async Task DismountIsoAsync(string isoPath)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            await PowerShellBridge.RunScriptAsync(
                "Dismount-DiskImage -ImagePath $env:PQO_ISO | Out-Null",
                new Dictionary<string, string> { ["PQO_ISO"] = isoPath });
            Msg("A imagem ISO foi desmontada com sucesso.", "ISO Desmontada", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Msg($"Falha ao desmontar ISO: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }
    #endregion
}
