using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Personalizar Windows: preferências do sistema com liga/desliga, aplicadas na hora.</summary>
public partial class MainWindow
{
    private WindowsCustomizeService? _customize;
    private WindowsCustomizeService Customize => _customize ??= new WindowsCustomizeService(_log);
    private bool _explorerRestartPending;
    private Action? _refreshCustomizeSwitches;
    private bool _customizeActivationHooked;
    private string _customizeSearch = "";

    /// <summary>Todas as palavras digitadas aparecem no texto, sem diferenciar maiúsculas nem acentos.</summary>
    internal static bool MatchesSearch(string text, string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => System.Globalization.CultureInfo.InvariantCulture.CompareInfo
            .IndexOf(text, word, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0);

    private void ShowCustomize()
    {
        PageTitle.Text = "Personalizar Windows";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        var settings = Customize.Settings;

        // Aviso para reiniciar o Explorer: só aparece depois de mudar algo que precisa dele. Fica na barra fixa do rodapé,
        // então aparece sem empurrar a lista que a pessoa está lendo
        var restart = IconButton(Glyphs.Refresh, "Reiniciar o Explorer");
        var restartCard = HomeCard(BenchRow(Glyphs.Info, "Reinicie o Explorer para ver tudo", "Algumas mudanças só aparecem depois de reiniciar o Explorer (a barra de tarefas some e volta; janelas de pastas abertas fecham).", restart));
        restartCard.Padding = new Thickness(20, 0, 12, 0); restartCard.Margin = new Thickness(0, 8, 0, 0);
        // Um preset de efeitos visuais remonta a página: o aviso continua aparecendo até o Explorer reiniciar
        restartCard.Visibility = _explorerRestartPending ? Visibility.Visible : Visibility.Collapsed;
        restart.Click += (_, _) => { Customize.RestartExplorer(); _explorerRestartPending = false; restartCard.Visibility = Visibility.Collapsed; ShowToast("Personalizar Windows", "Explorer reiniciado: a barra de tarefas volta em alguns segundos."); };

        var switches = new List<(WindowsSetting Setting, CheckBox Check)>();
        var applying = false;
        // Uma alteração por vez, fora da thread da tela: o aviso WM_SETTINGCHANGE para todas as janelas
        // pode levar até 2 s e, na thread da tela, congelava a página e a animação do interruptor.
        // O interruptor fica bloqueado até gravar, para uma falha não desfazer um clique mais novo.
        async Task<bool> Set(WindowsSetting setting, CheckBox check, bool on)
        {
            if (check.Tag is true) return false;
            check.Tag = true;
            var wasFocusable = check.Focusable;
            check.IsHitTestVisible = false;
            check.Focusable = false;
            Interlocked.Increment(ref _pendingSystemMutations);
            await _systemTweakGate.WaitAsync();
            try
            {
                await Task.Run(() => Customize.Apply(setting, on));
                applying = true;
                try { check.IsChecked = setting.Read(); }
                finally { applying = false; }
                if (setting.NeedsExplorerRestart) { _explorerRestartPending = true; restartCard.Visibility = Visibility.Visible; }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                _log.Write("ERROR", $"Personalizar Windows: {setting.Title}: {ex.Message}");
                ShowToast("Não foi possível alterar", $"{setting.Title}: {ex.Message}", "Danger");
                applying = true; check.IsChecked = !on; applying = false;
                return false;
            }
            finally
            {
                _systemTweakGate.Release();
                check.IsHitTestVisible = true;
                check.Focusable = wasFocusable;
                check.Tag = false;
                Interlocked.Decrement(ref _pendingSystemMutations);
            }
            return true;
        }

        // O que ainda está diferente do recomendado: conta na barra e marca só essas linhas
        var recommended = IconButton(Glyphs.Check, "Aplicar recomendados", primary: true);
        var summary = Text("", 14, "TextBrush", FontWeights.Medium, wrap: true); summary.VerticalAlignment = VerticalAlignment.Center;
        void RefreshSummary()
        {
            var different = switches.Count(s => s.Setting.Recommended is { } rec && s.Check.IsChecked != rec);
            summary.Text = different == 0 ? "Tudo já está como recomendado." : OptFmt("Fora do recomendado: {0} de {1}", different, switches.Count(s => s.Setting.Recommended != null));
            recommended.IsEnabled = different > 0;
        }

        var groups = new List<OptListGroup>();
        var noResults = Text("Nenhuma opção encontrada. Tente outra palavra.", 13, "MutedBrush", wrap: true);
        noResults.Margin = new Thickness(0, 12, 0, 12);
        void Filter(string query)
        {
            _customizeSearch = query;
            noResults.Visibility = OptFilter(groups, query) == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        root.Children.Add(OptToolbar(SectionHeader("Ajustes do dia a dia, aplicados na hora", "Cada interruptor mostra como o Windows está agora. As mudanças não passam pela revisão de otimizações: para voltar, é só desligar de novo. As marcadas como recomendadas deixam o Windows mais prático e melhor para jogos."),
            OptSearch(_customizeSearch, "Barra de tarefas, mouse, drivers…", Filter)));
        root.Children.Add(noResults);

        foreach (var group in settings.GroupBy(s => s.Category))
        {
            var rows = new List<(UIElement Row, string Text)>();
            foreach (var setting in group)
            {
                bool current;
                try { current = setting.Read(); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { current = false; }
                var check = new CheckBox { IsChecked = current, Content = "" };
                check.SetResourceReference(StyleProperty, "SwitchCheckBox");
                var right = new List<FrameworkElement>();
                Border? pill = null;
                if (setting.Recommended is { } rec) { pill = Pill(rec ? "Recomendado: ligado" : "Recomendado: desligado", "Accent"); right.Add(pill); }
                right.Add(check);
                void Changed()
                {
                    if (pill != null) pill.Visibility = check.IsChecked == setting.Recommended ? Visibility.Collapsed : Visibility.Visible;
                    RefreshSummary();
                }
                check.Checked += (_, _) => { Changed(); if (!applying) _ = Set(setting, check, true); };
                check.Unchecked += (_, _) => { Changed(); if (!applying) _ = Set(setting, check, false); };
                switches.Add((setting, check));
                Changed();
                System.Windows.Automation.AutomationProperties.SetName(check, Tr(setting.Title));
                var row = BenchRow(null, setting.Title, setting.Description, right.ToArray());
                // Acha pelo texto em português e pelo traduzido, que é o que aparece na tela em inglês
                rows.Add((row, string.Join(' ', group.Key, setting.Title, setting.Description, Translator.Tr(group.Key), Translator.Tr(setting.Title), Translator.Tr(setting.Description))));
            }
            var section = OptGroup(group.Key == WindowsCustomizeService.VisualEffectsCategory ? VisualEffectsHeader() : OptGroupTitle(group.Key), rows);
            groups.Add(section);
            root.Children.Add(section.Title); root.Children.Add(section.Body);
        }
        Filter(_customizeSearch);
        RefreshSummary();
        var bottom = new StackPanel();
        bottom.Children.Add(restartCard);
        bottom.Children.Add(ActionBar(summary, recommended));
        root.Children.Add(OptPin(bottom));

        // Voltar ao app (depois de mexer nas Configurações do Windows, por exemplo) relê cada interruptor no lugar,
        // sem redesenhar a página nem perder a rolagem; o que está gravando agora fica como está
        _refreshCustomizeSwitches = () =>
        {
            foreach (var (setting, check) in switches)
            {
                if (check.Tag is true) continue;
                bool value;
                try { value = setting.Read(); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { continue; }
                if (check.IsChecked == value) continue;
                applying = true;
                try { check.IsChecked = value; }
                finally { applying = false; }
            }
        };
        if (!_customizeActivationHooked)
        {
            _customizeActivationHooked = true;
            Activated += (_, _) => { if (_currentPage == "customize") _refreshCustomizeSwitches?.Invoke(); };
        }

        recommended.Click += async (_, _) =>
        {
            if (_operationRunning || PendingSystemMutations > 0) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
            var pending = switches.Where(s => s.Setting.Recommended is { } rec && s.Check.IsChecked != rec).ToList();
            if (pending.Count == 0) { ShowToast("Personalizar Windows", "Tudo já está como recomendado."); return; }
            var list = string.Join("\n", pending.Select(p => $"• {p.Setting.Title}: {(p.Setting.Recommended == true ? "ligar" : "desligar")}"));
            if (Msg($"Estas opções vão mudar:\n\n{list}\n\nContinuar?", "Aplicar recomendados", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            SetBusy(recommended, true);
            var success = 0;
            try
            {
                foreach (var (setting, check) in pending)
                {
                    applying = true;
                    check.IsChecked = setting.Recommended;
                    applying = false;
                    if (await Set(setting, check, setting.Recommended!.Value)) success++;
                }
            }
            finally { SetBusy(recommended, false); RefreshSummary(); }
            ShowToast("Personalizar Windows", $"{success} de {pending.Count} opções ajustadas para o recomendado.",
                success == pending.Count ? "Success" : "Warning");
        };

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>
    /// Cabeçalho dos efeitos visuais: os mesmos atalhos da janela "Opções de desempenho" do Windows,
    /// aplicados de uma vez e refletidos nos interruptores da seção.
    /// </summary>
    private FrameworkElement VisualEffectsHeader()
    {
        var head = new StackPanel();
        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var performance = IconButton(Glyphs.Lightning, "Melhor desempenho");
        var appearance = IconButton(Glyphs.Personalize, "Melhor aparência");
        var system = GhostButton("Abrir no Windows", Glyphs.OpenInNew);
        system.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("SystemPropertiesPerformance.exe") { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception ex) { ShowToast("Não foi possível abrir", ex.Message, "Danger"); } };
        foreach (var button in new[] { performance, appearance, system }) { button.Margin = new Thickness(0, 0, 8, 4); buttons.Children.Add(button); }
        head.Children.Add(OptGroupTitle(WindowsCustomizeService.VisualEffectsCategory,
            "As Opções de desempenho do Windows, direto aqui. \"Melhor desempenho\" desliga todas as animações e sombras; cada interruptor ajusta um efeito sozinho."));
        head.Children.Add(buttons);

        async void Preset(bool best)
        {
            if (_operationRunning || PendingSystemMutations > 0) { ShowToast("Efeitos visuais", "Aguarde a alteração em andamento terminar.", "Warning"); return; }
            performance.IsEnabled = appearance.IsEnabled = false;
            Interlocked.Increment(ref _pendingSystemMutations);
            await _systemTweakGate.WaitAsync();
            try
            {
                await Task.Run(() => Customize.ApplyVisualPreset(best));
                _explorerRestartPending = true; // barra de tarefas, Espiar e ícones da área de trabalho só mudam com o Explorer reiniciado
                ShowToast("Efeitos visuais", best ? "Ajustado para melhor desempenho." : "Ajustado para melhor aparência.");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                _log.Write("ERROR", $"Efeitos visuais: {ex.Message}");
                ShowToast("Não foi possível alterar", ex.Message, "Danger");
            }
            finally
            {
                _systemTweakGate.Release();
                Interlocked.Decrement(ref _pendingSystemMutations);
                performance.IsEnabled = appearance.IsEnabled = true;
            }
            // A página é montada de novo para os interruptores mostrarem o estado real de cada efeito
            if (_currentPage != "customize") return;
            var offset = ContentScroll.VerticalOffset;
            RenderPage("customize");
            ContentScroll.UpdateLayout();
            ContentScroll.ScrollToVerticalOffset(offset);
        }
        performance.Click += (_, _) => Preset(true);
        appearance.Click += (_, _) => Preset(false);
        return head;
    }
}
