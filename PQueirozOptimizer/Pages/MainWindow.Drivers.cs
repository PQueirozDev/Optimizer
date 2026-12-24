using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    #region Drivers Page
    private const string AllDriversCategory = "Todos";

    private void ShowDrivers()
    {
        PageTitle.Text = "Drivers e utilitários";
        PageBadge.Visibility = Visibility.Collapsed;
        // A recomendação depende da placa de vídeo; sem leitura recente, lê em segundo plano e redesenha
        if (_snapshot is null) _ = RefreshDriversWhenSnapshotReadyAsync();

        var allDrivers = _driverService.GetAllDrivers(_snapshot, _loc.IsEnglish);
        // Filtros saem das categorias que existem de fato, com a mesma regra da contagem
        var categories = allDrivers.Select(d => d.Category).Distinct().ToList();
        if (_driverCategory != AllDriversCategory && !categories.Contains(_driverCategory)) _driverCategory = AllDriversCategory;

        var root = new StackPanel();
        // A abertura é o driver da placa deste PC; o resto são ferramentas, em lista
        var lead = allDrivers.FirstOrDefault(d => d.Id == "gpu-official");
        if (lead != null)
        {
            // Com o instalador já escolhido, a ação principal passa a ser a instalação limpa, logo abaixo
            var (buttons, status, gauge) = DriverActions(lead, primary: _cleanInstaller is null);
            var found = !string.IsNullOrEmpty(_snapshot?.Graphics) ? OptFmt("Placa de vídeo detectada: {0}.", _snapshot.Graphics) + " " : "";
            root.Children.Add(Lead(lead.Name, found + lead.Description, null, buttons));
            status.Margin = new Thickness(0, 8, 0, 0); root.Children.Add(status);
            gauge.Margin = new Thickness(0, 8, 0, 0); root.Children.Add(gauge);
        }
        AddDriverClean(root);

        root.Children.Add(OptGroupTitle("Ferramentas de driver", "Links oficiais de cada projeto."));
        var tools = allDrivers.Where(d => d != lead).ToList();
        var host = new StackPanel();
        // Com poucos itens, filtro e busca só ocupariam espaço
        if (tools.Count > 6)
        {
            var chips = categories.Prepend(AllDriversCategory).Select(c => (c, $"{c} ({(c == AllDriversCategory ? tools.Count : tools.Count(d => d.Category == c))})"));
            root.Children.Add(OptToolbar(OptChips(chips, _driverCategory, category => { _driverCategory = category; ShowDrivers(); }),
                OptSearch(_driverSearch, "Filtrar por nome, fabricante ou categoria…", text => { _driverSearch = text.Trim(); RenderDrivers(host, tools); })));
        }
        else { _driverCategory = AllDriversCategory; _driverSearch = ""; }
        root.Children.Add(host);
        RenderDrivers(host, tools);

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private async Task RefreshDriversWhenSnapshotReadyAsync()
    {
        try
        {
            await ReadSnapshotAsync();
            // Não redesenha enquanto a pessoa digita na busca (perderia o foco do campo)
            if (_currentPage == "drivers" && System.Windows.Input.Keyboard.FocusedElement is not TextBox) ShowDrivers();
        }
        catch (Exception ex) { _log.Write("WARN", "Não foi possível detectar a placa de vídeo: " + ex.Message); }
    }

    private void RenderDrivers(StackPanel host, List<DriverInfo> allDrivers)
    {
        host.Children.Clear();
        var filtered = allDrivers.Where(d =>
            (_driverCategory == AllDriversCategory || d.Category == _driverCategory) &&
            (string.IsNullOrEmpty(_driverSearch)
             || d.Name.Contains(_driverSearch, StringComparison.CurrentCultureIgnoreCase)
             || d.Vendor.Contains(_driverSearch, StringComparison.CurrentCultureIgnoreCase)
             || d.Description.Contains(_driverSearch, StringComparison.CurrentCultureIgnoreCase)
             || d.Category.Contains(_driverSearch, StringComparison.CurrentCultureIgnoreCase))).ToList();

        if (filtered.Count == 0)
        {
            host.Children.Add(HomeCard(EmptyState(Glyphs.Search, "Nada encontrado", "Nenhum driver encontrado para os filtros selecionados.")));
            return;
        }
        host.Children.Add(RowList(filtered.Select(driver =>
        {
            var (buttons, status, gauge) = DriverActions(driver, primary: false);
            var row = BenchRow(null, driver.Name, driver.Description);
            var texts = OptRowTexts(row);
            // Fabricante e versão em texto; "recomendado" é a única diferença que merece selo
            var source = Text($"{driver.Vendor} · {driver.Version}", 12, "MutedBrush", wrap: true); source.Margin = new Thickness(0, 4, 0, 0);
            texts.Children.Add(source);
            if (driver.IsRecommendedForCurrentHardware) { var pill = Pill("Recomendado para o seu PC", "Success"); pill.HorizontalAlignment = HorizontalAlignment.Left; pill.Margin = new Thickness(0, 8, 0, 0); texts.Children.Add(pill); }
            var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var button in buttons) { button.Margin = new Thickness(0, 0, 8, 4); actions.Children.Add(button); }
            texts.Children.Add(actions);
            status.Margin = new Thickness(0, 4, 0, 0); texts.Children.Add(status);
            gauge.Margin = new Thickness(0, 8, 0, 0); texts.Children.Add(gauge);
            return row;
        })));
    }

    /// <summary>Ações de um driver (a primeira é a principal), a linha de estado e a régua do download.</summary>
    private (Button[] Buttons, TextBlock Status, ProgressBar Gauge) DriverActions(DriverInfo driver, bool primary)
    {
        var file = _driverService.GetExistingInstallerPath(driver);
        var status = Text(file is null ? "" : $"Instalador disponível: {Path.GetFileName(file)}", 13, "SuccessBrush", wrap: true);
        status.Visibility = file is null ? Visibility.Collapsed : Visibility.Visible;
        var gauge = Gauge(0); gauge.Visibility = Visibility.Collapsed;
        var buttons = new List<Button>();
        if (file != null)
        {
            var run = IconButton(Glyphs.Play, "Executar Instalador", primary);
            run.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                { Msg($"Falha ao iniciar o instalador: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            buttons.Add(run);
        }
        var official = IconButton(Glyphs.Download, "Baixar (Site Oficial)", primary && file is null);
        official.Click += (_, _) => OpenUrl(driver.OfficialDownloadUrl);
        buttons.Add(official);
        if (!string.IsNullOrEmpty(driver.DirectDownloadUrl))
        {
            var direct = IconButton(Glyphs.Download, "Download Direto");
            direct.Click += async (_, _) => await DownloadDriverAsync(driver, direct, official, status, gauge);
            buttons.Add(direct);
        }
        if (!string.IsNullOrEmpty(driver.SecondaryDownloadUrl))
        {
            var secondary = IconButton(Glyphs.Download, driver.SecondaryDownloadLabel ?? "Download Alternativo");
            secondary.Click += (_, _) => OpenUrl(driver.SecondaryDownloadUrl);
            buttons.Add(secondary);
        }
        if (file != null)
        {
            var folder = GhostButton("Abrir Pasta", Glyphs.Folder);
            folder.Click += (_, _) => ShowInFolder(file);
            buttons.Add(folder);
        }
        return (buttons.ToArray(), status, gauge);
    }

    private async Task DownloadDriverAsync(DriverInfo driver, Button direct, Button official, TextBlock status, ProgressBar progressBar)
    {
        SetBusy(direct, true); official.IsEnabled = false;
        status.Visibility = Visibility.Visible;
        progressBar.Visibility = Visibility.Visible; progressBar.Value = 0;
        status.Text = "Iniciando download...";
        status.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
        var progress = new Progress<(long read, long total)>(p =>
        {
            if (p.total > 0)
            {
                progressBar.Value = (double)p.read / p.total * 100.0;
                status.Text = $"Baixando... {p.read / 1048576d:N1} MB / {p.total / 1048576d:N1} MB ({progressBar.Value:N0}%)";
            }
            else status.Text = $"Baixando... {p.read / 1048576d:N1} MB";
        });
        try
        {
            var downloadedPath = await _driverService.DownloadDirectAsync(driver, progress);
            if (Msg($"Download de '{driver.Name}' concluído com sucesso!\n\nSalvo em:\n{downloadedPath}\n\nDeseja executar o instalador agora?", "Download Concluído", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            {
                try { Process.Start(new ProcessStartInfo(downloadedPath) { UseShellExecute = true }); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                { Msg($"Falha ao iniciar o instalador: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
            ShowDrivers();
        }
        catch (Exception ex)
        {
            _log.Write("ERROR", $"Download direto de {driver.Name} falhou: {ex.Message}");
            progressBar.Visibility = Visibility.Collapsed;
            status.Text = "Falha no download direto. Abrindo página oficial no navegador...";
            status.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            OpenUrl(driver.OfficialDownloadUrl);
        }
        finally { SetBusy(direct, false); official.IsEnabled = true; }
    }
    #endregion
}
