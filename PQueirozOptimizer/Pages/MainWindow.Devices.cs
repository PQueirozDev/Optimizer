using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Dispositivos: fantasmas (lembrados mas desconectados), aparelhos com problema e reservas de portas COM.</summary>
public partial class MainWindow
{
    private string _deviceFilter = "";
    private bool _deviceShowAll;

    private static string ComBackupPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PQueirozOptimizer", "comdb-backup.bin");

    private void ShowDevices()
    {
        PageTitle.Text = "Dispositivos";
        PageBadge.Visibility = Visibility.Collapsed;
        PageActions.Children.Clear();
        PageActions.Children.Add(RoundIcon(Glyphs.Refresh, "Ler de novo", () => NavigateTo("devices")));
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        root.Children.Add(LoadingRows(L("Lendo os dispositivos que o Windows conhece…", "Reading the devices Windows knows about…"), 5));
        _ = Task.Run(() => (Devices: DeviceCleanupService.List(), Com: DeviceCleanupService.ComStatus())).ContinueWith(t =>
        {
            // A página pode ter sido trocada durante a leitura
            if (!ContentHost.Children.Contains(root)) return;
            root.Children.Clear();
            if (!t.IsCompletedSuccessfully) { root.Children.Add(ErrorState(L("Não foi possível ler os dispositivos", "Could not read the devices"), t.Exception?.InnerException?.Message ?? "", ShowDevices)); return; }
            RenderDevices(root, t.Result.Devices, t.Result.Com);
            AnimatePageIn();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void RenderDevices(StackPanel root, List<DeviceEntry> devices, (List<int> Reserved, List<int> InUse) com)
    {
        var ghosts = devices.Where(d => d.Removable).ToList();
        var problems = devices.Where(d => d.HasProblem).ToList();

        // ---------- Resultado ----------
        var lead = new StackPanel();
        lead.Children.Add(HomeText(problems.Count == 0 ? L("Nenhum dispositivo com problema", "No devices with problems")
            : problems.Count == 1 ? L("1 dispositivo com problema no driver", "1 device with a driver problem") : L($"{problems.Count} dispositivos com problema no driver", $"{problems.Count} devices with a driver problem"), 20, weight: FontWeights.SemiBold, wrap: true));
        var next = HomeText(problems.Count > 0 ? L("Veja abaixo quais são. Instalar o driver do fabricante (placa-mãe ou aparelho) costuma resolver.", "See which ones below. Installing the maker's driver (motherboard or device) usually fixes it.")
            : L("Todos os aparelhos conectados estão com o driver funcionando.", "Every connected device has a working driver."), 13, "TextSecondaryBrush", wrap: true);
        next.Margin = new Thickness(0, 6, 0, AppearanceService.Space(20));
        lead.Children.Add(next);
        var stats = new Controls.QrzGrid { MinColumnWidth = 160, MaxColumns = 3, ColumnGap = 24, RowGap = 12 };
        void Stat(int value, string label) => stats.Children.Add(Reading(label, value.ToString(), null, 24).Panel);
        Stat(devices.Count(d => d.Present), L("Conectados agora", "Connected now"));
        Stat(ghosts.Count, L("Fantasmas (removíveis)", "Ghosts (removable)"));
        Stat(com.Reserved.Count, L("Portas COM reservadas", "Reserved COM ports"));
        lead.Children.Add(stats);
        var leadCard = HomeCard(lead); leadCard.Padding = new Thickness(AppearanceService.Space(24));
        root.Children.Add(leadCard);

        // ---------- Problemas ----------
        if (problems.Count > 0)
        {
            var open = IconButton(Glyphs.OpenInNew, L("Abrir o Gerenciador de Dispositivos", "Open Device Manager"));
            open.Click += (_, _) => StartSystemTool("devmgmt.msc");
            root.Children.Add(DeviceGroup(L("Com problema no driver", "With a driver problem"), open));
            root.Children.Add(RowList(problems.Select(d => (UIElement)DeviceRow(d, null))));
        }

        // ---------- Fantasmas ----------
        root.Children.Add(DeviceGroup(L("Dispositivos fantasmas", "Ghost devices"), null));
        var intro = HomeText(L("Aparelhos que já foram conectados e o Windows continua lembrando: pendrives, controles, fones, placas trocadas e portas COM antigas. Remover só apaga o registro; se o aparelho voltar, o Windows instala de novo sozinho. Os conectados e os do sistema nunca entram na lista.",
            "Devices that were connected once and Windows still remembers: USB sticks, controllers, headsets, replaced cards and old COM ports. Removing only deletes the record; if the device comes back, Windows installs it again on its own. Connected and system devices never show up here."), 13, "MutedBrush", wrap: true);
        intro.MaxWidth = 760; intro.HorizontalAlignment = HorizontalAlignment.Left; intro.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        root.Children.Add(intro);
        if (ghosts.Count == 0)
            root.Children.Add(RowList(new UIElement[] { BenchRow(Glyphs.CheckCircle, L("Nenhum dispositivo fantasma: nada a limpar.", "No ghost devices: nothing to clean."), null) }));
        else
        {
            var filterText = L("Filtrar por nome ou classe", "Filter by name or class");
            var search = new TextBox { Height = 36, Padding = new Thickness(12, 7, 12, 7), Text = _deviceFilter, ToolTip = filterText };
            System.Windows.Automation.AutomationProperties.SetName(search, filterText);
            var hint = HomeText(filterText, 13, "MutedBrush");
            hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(15, 0, 0, 0);
            void ShowHint() => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowHint(); search.TextChanged += (_, _) => ShowHint();
            root.Children.Add(new Grid { Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, AppearanceService.Space(12)), Children = { search, hint } });
            var checks = new List<(CheckBox Box, DeviceEntry Device)>();
            var listHost = new StackPanel();
            var shown = new HashSet<CheckBox>();
            var summary = HomeText("", 13, "TextSecondaryBrush", wrap: true); summary.VerticalAlignment = VerticalAlignment.Center;
            var remove = DangerButton(Glyphs.Delete, L("Remover selecionados", "Remove selected"));
            var all = GhostButton(L("Selecionar todos", "Select all"));
            var none = GhostButton(L("Desmarcar todos", "Clear selection"));
            void UpdateSummary()
            {
                var selected = checks.Count(c => c.Box.IsChecked == true);
                // O que está marcado e não aparece (lista curta ou filtro) também seria removido: o total avisa
                var hidden = checks.Count(c => c.Box.IsChecked == true && !shown.Contains(c.Box));
                summary.Text = L($"{selected} de {ghosts.Count} selecionados", $"{selected} of {ghosts.Count} selected") + (hidden > 0 ? L($" · {hidden} fora da lista à vista", $" · {hidden} not shown in the list") : "");
                remove.IsEnabled = none.IsEnabled = selected > 0;
            }
            foreach (var d in ghosts)
            {
                // Nada vem marcado: só sai o que a pessoa escolheu
                var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
                box.Checked += (_, _) => UpdateSummary(); box.Unchecked += (_, _) => UpdateSummary();
                checks.Add((box, d));
            }
            void Render()
            {
                listHost.Children.Clear();
                var query = search.Text.Trim();
                var visible = checks.Where(c => query.Length == 0 || c.Device.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || c.Device.Class.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
                // Uma caixa pertence a uma linha por vez: solta da linha antiga antes de entrar na nova
                foreach (var (box, _) in checks) if (box.Parent is Panel old) old.Children.Remove(box);
                shown.Clear();
                if (visible.Count == 0) { UpdateSummary(); listHost.Children.Add(RowList(new UIElement[] { HomeText(L("Nenhum dispositivo corresponde ao filtro.", "No device matches the filter."), 13, "MutedBrush") })); return; }
                var rows = visible.Take(_deviceShowAll ? int.MaxValue : DevicesFirst).Select(c => { shown.Add(c.Box); return (UIElement)DeviceRow(c.Device, c.Box); }).ToList();
                if (!_deviceShowAll && visible.Count > DevicesFirst)
                {
                    var more = GhostButton(L($"Mostrar todos ({visible.Count})", $"Show all ({visible.Count})"), Glyphs.ChevronDown);
                    more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(-12, 6, 0, 6);
                    more.Click += (_, _) => { _deviceShowAll = true; Render(); };
                    rows.Add(more);
                }
                listHost.Children.Add(RowList(rows));
                UpdateSummary();
            }
            search.TextChanged += (_, _) => { _deviceFilter = search.Text; Render(); };
            Render();
            root.Children.Add(listHost);
            all.Click += (_, _) =>
            {
                // Marca só o que corresponde ao filtro e abre a lista inteira: nada é marcado sem aparecer
                _deviceShowAll = true; Render();
                foreach (var box in shown) box.IsChecked = true;
            };
            none.Click += (_, _) => { foreach (var c in checks) c.Box.IsChecked = false; };
            remove.Click += async (_, _) =>
            {
                var ids = checks.Where(c => c.Box.IsChecked == true).Select(c => c.Device.InstanceId).ToList();
                if (ids.Count == 0) return;
                var unseen = checks.Count(c => c.Box.IsChecked == true && !shown.Contains(c.Box));
                var warning = unseen == 0 ? "" : L($"\n\n{unseen} deles não aparecem na lista agora.", $"\n\n{unseen} of them are not shown in the list right now.");
                if (Msg(L($"Remover {ids.Count} dispositivo(s) desconectado(s)? Se algum voltar a ser conectado, o Windows reinstala sozinho.", $"Remove {ids.Count} disconnected device(s)? If any is plugged in again, Windows reinstalls it on its own.") + warning,
                    L("Dispositivos", "Devices"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                (int Removed, List<string> Failed) result = (0, new());
                SetBusy(remove, true);
                try { await ExecuteTrackedAsync(L("Remover dispositivos fantasmas", "Remove ghost devices"), _ => Task.Run(() => result = DeviceCleanupService.Remove(ids))); }
                finally { SetBusy(remove, false); }
                _log.Write(result.Failed.Count == 0 ? "INFO" : "WARN", $"Dispositivos fantasmas: {result.Removed} removidos, {result.Failed.Count} falhas" + (result.Failed.Count > 0 ? ": " + string.Join("; ", result.Failed.Take(5)) : ""));
                ShowToast(L("Dispositivos", "Devices"), L($"{result.Removed} removido(s)", $"{result.Removed} removed") + (result.Failed.Count > 0 ? L($", {result.Failed.Count} falha(s)", $", {result.Failed.Count} failed") : "."), result.Failed.Count == 0 ? "Success" : "Warning");
                ShowDevices();
            };
            UpdateSummary();
            root.Children.Add(ActionBar(summary, all, none, remove));
        }

        // ---------- Portas COM ----------
        root.Children.Add(DeviceGroup(L("Portas COM", "COM ports"), null));
        root.Children.Add(ComPortsCard(com));
    }

    /// <summary>Quantos fantasmas aparecem antes de "Mostrar todos".</summary>
    private const int DevicesFirst = 12;

    private static DockPanel DeviceGroup(string title, FrameworkElement? right)
    {
        if (right != null) right.Margin = new Thickness(12, 0, 0, 0);
        var head = GroupTitle(title, null, right);
        head.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(10));
        return head;
    }

    /// <summary>Linha de dispositivo: seleção (opcional), nome com a porta, identificador e a classe à direita.</summary>
    private static UIElement DeviceRow(DeviceEntry d, CheckBox? box)
    {
        var name = d.Name + (d.Port != null ? $" ({d.Port})" : "");
        // Só a falta de driver vira selo; a classe é informação de apoio
        FrameworkElement kind = d.Class.Length > 0 ? HomeText(d.Class, 12, "MutedBrush") : Pill(L("Sem driver", "No driver"), "Warning");
        var row = HomeAsData(BenchRow(null, name, null, kind));
        var id = HomeText(d.InstanceId, 12, "MutedBrush", mono: true); id.ToolTip = d.InstanceId; id.Margin = new Thickness(0, 2, 0, 0);
        row.Children.OfType<StackPanel>().First().Children.Add(id);
        row.Margin = new Thickness(0, AppearanceService.Space(9), 0, AppearanceService.Space(9));
        if (box is null) return row;
        var dock = new DockPanel();
        box.Margin = new Thickness(0, 0, 14, 0);
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        DockPanel.SetDock(box, Dock.Left); dock.Children.Add(box);
        dock.Children.Add(row);
        return dock;
    }

    private Border ComPortsCard((List<int> Reserved, List<int> InUse) com)
    {
        var body = new StackPanel();
        var stale = com.Reserved.Except(com.InUse).ToList();
        body.Children.Add(HomeText(stale.Count == 0 ? L("Nenhuma porta presa", "No stuck ports") : stale.Count == 1 ? L("1 porta reservada sem uso", "1 reserved port not in use") : L($"{stale.Count} portas reservadas sem uso", $"{stale.Count} reserved ports not in use"), 16, weight: FontWeights.SemiBold, wrap: true));
        var intro = HomeText(L("Cada Arduino, ESP32 ou adaptador USB-serial ganha uma porta COM, e o Windows nunca a devolve: depois de um tempo os novos aparelhos aparecem como COM15, COM23… Liberar solta só as reservas que não pertencem a nenhum aparelho instalado (remova antes os fantasmas para liberar as deles); dá para desfazer.",
            "Every Arduino, ESP32 or USB-serial adapter gets a COM port and Windows never gives it back: after a while new devices show up as COM15, COM23… Releasing frees only reservations that belong to no installed device (remove ghosts first to free theirs); it can be undone."), 13, "MutedBrush", wrap: true);
        intro.Margin = new Thickness(0, 6, 0, AppearanceService.Space(10)); intro.MaxWidth = 760; intro.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(intro);
        string Ports(IEnumerable<int> ports) => ports.Any() ? string.Join(", ", ports.Select(p => "COM" + p)) : L("nenhuma", "none");
        body.Children.Add(HomeSpecRow(L("Com aparelho instalado", "Owned by an installed device"), Ports(com.InUse), mono: true, labelWidth: 190).Row);
        body.Children.Add(HomeSpecRow(L("Reservadas sem dono", "Reserved, no owner"), Ports(stale), mono: true, labelWidth: 190).Row);
        var buttons = new WrapPanel { Margin = new Thickness(0, AppearanceService.Space(10), 0, 0) };
        var release = IconButton(Glyphs.Broom, L("Liberar portas sem uso", "Release unused ports"));
        release.Margin = new Thickness(0, 0, 8, 0);
        release.IsEnabled = stale.Count > 0;
        release.Click += (_, _) =>
        {
            try
            {
                // Backup gravado antes de mexer: se não der para gravar, nada é alterado
                var backup = DeviceCleanupService.ReadComDb() ?? throw new InvalidOperationException(L("O Windows não tem o registro de portas COM.", "Windows has no COM port database."));
                var folder = Path.GetDirectoryName(ComBackupPath)!;
                RegistryTweakStore.EnsureProtectedDirectory(folder);
                File.WriteAllBytes(ComBackupPath, backup);
                DeviceCleanupService.ReleaseOrphanPorts();
                _log.Write("INFO", $"Portas COM liberadas: {Ports(stale)} (backup em {ComBackupPath})");
                ShowToast(L("Portas COM", "COM ports"), L($"{stale.Count} porta(s) liberada(s).", $"{stale.Count} port(s) released."));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException or System.Security.SecurityException)
            {
                ShowToast(L("Portas COM", "COM ports"), ex.Message, "Danger");
            }
            ShowDevices();
        };
        buttons.Children.Add(release);
        if (File.Exists(ComBackupPath))
        {
            var undo = IconButton(Glyphs.Undo, L("Desfazer última liberação", "Undo last release"));
            undo.Margin = new Thickness(0);
            undo.Click += (_, _) =>
            {
                try
                {
                    DeviceCleanupService.RestoreComDb(File.ReadAllBytes(ComBackupPath));
                    File.Delete(ComBackupPath);
                    ShowToast(L("Portas COM", "COM ports"), L("Reservas restauradas.", "Reservations restored."));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException or System.Security.SecurityException)
                {
                    ShowToast(L("Portas COM", "COM ports"), ex.Message, "Danger");
                }
                ShowDevices();
            };
            buttons.Children.Add(undo);
        }
        body.Children.Add(buttons);
        return HomeCard(body);
    }

    private void StartSystemTool(string file)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SystemTools.Resolve("mmc.exe"), file) { UseShellExecute = false }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException) { ShowToast(file, ex.Message, "Danger"); }
    }
}
