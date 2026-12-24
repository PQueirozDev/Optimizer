using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Apps: otimizador de apps e desinstalador.</summary>
public partial class MainWindow
{
    private int _appsTab;

    private bool _appsStore;
    private string _appsSearch = "";

    // ================= Apps =================
    private void ShowApps()
    {
        PageTitle.Text = "Aplicativos";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        root.Children.Add(Tabs(new[] { (Glyphs.Lightning, "Otimizar aplicativos"), (Glyphs.Delete, "Desinstalar") }, _appsTab, tab => { _appsTab = tab; ShowApps(); AnimatePageIn(); }));
        if (_appsTab == 0) AddAppOptimizer(root);
        else AddUninstaller(root);
        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private void AddAppOptimizer(StackPanel root)
    {
        root.Children.Add(SectionHeader("Otimizador de aplicativos", "Aplicativos que ficam abertos enquanto você joga também usam GPU e CPU. Cada ajuste é reversível: desmarque para voltar ao que era."));
        var service = new AppOptimizerService(_log);
        var checks = new List<(AppTweak Tweak, CheckBox Check, Func<Task<string?>> Apply)>();
        var total = Text("", 14, "TextBrush", FontWeights.Medium, wrap: true); total.VerticalAlignment = VerticalAlignment.Center;
        var applyAll = IconButton(Glyphs.Check, "Aplicar todos", primary: true);
        void RefreshTotal()
        {
            var on = checks.Count(c => c.Check.IsChecked == true);
            total.Text = checks.Count == 0 ? "Nenhum dos aplicativos desta lista está instalado." : OptFmt("{0} de {1} ajustes aplicados", on, checks.Count);
            applyAll.IsEnabled = on < checks.Count;
        }
        var missing = new List<UIElement>();
        foreach (var tweak in AppOptimizerService.Tweaks)
        {
            if (!AppOptimizerService.IsInstalled(tweak)) { missing.Add(BenchRow(null, $"{tweak.App} — {tweak.Title}", null)); continue; }
            var applied = service.IsApplied(tweak);
            var check = new CheckBox { IsChecked = applied };
            // O interruptor já diz que está no padrão: o selo aparece só no que foi mudado
            var row = ChoiceRow(check, $"{tweak.App} — {tweak.Title}", tweak.Description, applied ? "Aplicado" : "", applied ? "Success" : "Info");
            var syncing = false;
            var busy = false;
            void Sync(bool on) { syncing = true; check.IsChecked = on; syncing = false; }
            // Fora da thread da tela (arquivos, registro, processos) e sem redesenhar a página:
            // antes o interruptor travava, pulava a animação e a rolagem voltava ao topo. Devolve o motivo se falhar.
            async Task<string?> Change(bool apply)
            {
                busy = true;
                var wasFocusable = check.Focusable;
                check.IsHitTestVisible = false;
                check.Focusable = false;
                string? error = null;
                Interlocked.Increment(ref _pendingSystemMutations);
                await _systemTweakGate.WaitAsync();
                try { await Task.Run(() => { if (apply) service.Apply(tweak); else service.Revert(tweak); }); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException)
                {
                    error = ex.Message;
                    _log.Write("ERROR", $"{tweak.App} — {tweak.Title}: {ex.Message}");
                }
                finally
                {
                    _systemTweakGate.Release();
                    // O interruptor mostra o que ficou de fato, não o que foi pedido
                    var now = error is null ? apply : !apply;
                    try { now = service.IsApplied(tweak); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        _log.Write("WARN", $"Não foi possível reler {tweak.Title}: {ex.Message}");
                    }
                    Sync(now);
                    SetChoiceRowPill(check, now ? "Aplicado" : "", now ? "Success" : "Info");
                    check.IsHitTestVisible = true;
                    check.Focusable = wasFocusable;
                    busy = false;
                    Interlocked.Decrement(ref _pendingSystemMutations);
                    RefreshTotal();
                }
                return error;
            }
            async void Run(bool apply)
            {
                if (syncing || busy) return;
                if (_operationRunning) { Sync(!apply); OperationStatus.Text = "Aguarde a operação em andamento."; return; }
                var error = await Change(apply);
                ShowToast(tweak.App, error ?? (apply ? "Ajuste aplicado. Reabra o app para valer." : "Configuração original restaurada."), error is null ? "Success" : "Danger");
            }
            check.Checked += (_, _) => Run(true);
            check.Unchecked += (_, _) => Run(false);
            checks.Add((tweak, check, () => Change(true)));
            root.Children.Add(row);
        }
        if (missing.Count > 0)
        {
            root.Children.Add(OptGroupTitle("Não instalados", "Os ajustes aparecem aqui em cima quando o aplicativo estiver no PC."));
            var list = RowList(missing); list.Opacity = 0.7;
            root.Children.Add(list);
        }
        applyAll.Click += async (_, _) =>
        {
            if (_operationRunning || PendingSystemMutations > 0) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
            var pending = checks.Where(c => c.Check.IsChecked != true).ToList();
            if (pending.Count == 0 || Msg(Tr("Aplicar estes ajustes? Cada um volta ao original ao desmarcar.") + "\n\n• " + string.Join("\n• ", pending.Select(p => $"{p.Tweak.App} — {Tr(p.Tweak.Title)}")),
                    "Aplicar todos", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            // Um por vez, como operação única: uma falha não impede os outros, e no fim aparece quem não foi e por quê
            var failures = new List<string>();
            SetBusy(applyAll, true);
            try
            {
                await ExecuteTrackedAsync("Otimizando aplicativos", async token =>
                {
                    foreach (var (tweak, _, apply) in pending)
                    {
                        token.ThrowIfCancellationRequested();
                        if (await apply() is { } error) failures.Add($"{tweak.App}: {Tr(error)}");
                    }
                    if (failures.Count > 0) throw new InvalidOperationException(OptFmt("{0} de {1} não concluídos.", failures.Count, pending.Count));
                });
            }
            finally { SetBusy(applyAll, false); RefreshTotal(); }
            if (failures.Count > 0) Msg(Tr("Estes não foram concluídos; os outros continuam valendo:") + "\n\n• " + string.Join("\n• ", failures), "Aplicar todos", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        RefreshTotal();
        root.Children.Add(OptPin(ActionBar(total, applyAll)));
    }

    private void AddUninstaller(StackPanel root)
    {
        root.Children.Add(SectionHeader("Desinstalar programas", "Programas da área de trabalho abrem o desinstalador do fabricante; aplicativos da Loja são removidos direto."));
        var list = new StackPanel();
        List<InstalledApp>? apps = null;
        root.Children.Add(OptToolbar(
            OptChips(new[] { (false, "Área de trabalho"), (true, "Microsoft Store") }, _appsStore, store => { _appsStore = store; ShowApps(); }),
            OptSearch(_appsSearch, "Buscar programa…", text => { _appsSearch = text; Render(); })));
        list.Children.Add(LoadingRows("Lendo os programas instalados...", 6));
        root.Children.Add(list);

        var auto = IconButton(Glyphs.Shield, "Remoção automática");
        auto.Click += (_, _) => _ = PrepareOperationAsync("debloat");
        root.Children.Add(OptPin(ActionBar(Text("Tira de uma vez os aplicativos que vêm com o Windows e quase ninguém usa. Você revisa a lista antes.", 13, "TextSecondaryBrush", wrap: true), auto)));

        void Render()
        {
            list.Children.Clear();
            if (apps is null) return;
            var q = _appsSearch.Trim();
            var visible = apps.Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            if (visible.Count == 0) { list.Children.Add(HomeCard(EmptyState(Glyphs.Search, "Nada encontrado", "Tente outro nome ou troque entre Área de trabalho e Microsoft Store."))); return; }
            list.Children.Add(RowList(visible.Take(150).Select(app =>
            {
                var remove = GhostButton("Desinstalar", Glyphs.Delete);
                System.Windows.Automation.AutomationProperties.SetName(remove, Tr("Desinstalar") + ": " + app.Name);
                remove.Click += async (_, _) =>
                {
                    if (Msg($"Desinstalar \"{app.Name}\"?", "Desinstalar", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    SetBusy(remove, true);
                    try
                    {
                        if (await ExecuteTrackedAsync("Desinstalando " + app.Name, async _ => await new AppOptimizerService(_log).UninstallAsync(app)) && _currentPage == "apps") KeepScroll(ShowApps);
                    }
                    finally { SetBusy(remove, false); }
                };
                return OptSystemRow(BenchRow(null, app.Name, string.Join(" · ", new[] { app.Publisher, app.Version }.Where(s => s.Length > 0)), remove), detail: true);
            })));
            if (visible.Count > 150) { var more = Text($"Mostrando 150 de {visible.Count}. Use a busca para encontrar os outros.", 13, "MutedBrush", wrap: true); more.Margin = new Thickness(0, 12, 0, 0); list.Children.Add(more); }
        }
        _ = LoadApps();
        async Task LoadApps()
        {
            try { apps = _appsStore ? await AppOptimizerService.StoreAppsAsync() : await Task.Run(AppOptimizerService.DesktopApps); }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.Text.Json.JsonException) { list.Children.Clear(); list.Children.Add(ErrorState("Não foi possível listar os programas", ex.Message, ShowApps)); return; }
            Render();
        }
    }
}
