using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Serviços: grupos de serviços e estado dos serviços (verificação da 2ª etapa).</summary>
public partial class MainWindow
{
    private int _servicesTab;
    private string _servicesSearch = "";

    // ================= Serviços =================
    private void ShowServices()
    {
        PageTitle.Text = "Serviços";
        var disabledCount = ServiceGroupsService.Groups.Count(ServiceGroupsService.IsDisabled);
        PageBadge.Visibility = Visibility.Visible;
        PageBadgeText.Text = $"{disabledCount} de {ServiceGroupsService.Groups.Length} desligados";
        var root = new StackPanel();
        root.Children.Add(Tabs(new[] { (Glyphs.Services, "Grupos"), (Glyphs.Diagnostic, "Estado dos serviços") }, _servicesTab, tab => { _servicesTab = tab; ShowServices(); AnimatePageIn(); }));
        if (_servicesTab == 1)
        {
            root.Children.Add(ServiceStatusCard());
            ContentHost.Children.Clear();
            ContentHost.Children.Add(root);
            return;
        }
        var service = new ServiceGroupsService(_log);
        var groups = new List<OptListGroup>();
        var none = Text("Nada encontrado. Tente outra palavra.", 13, "MutedBrush", wrap: true);
        void Filter(string query) { _servicesSearch = query; none.Visibility = OptFilter(groups, query) == 0 ? Visibility.Visible : Visibility.Collapsed; }
        root.Children.Add(OptToolbar(SectionHeader("Grupos de serviços", "Cada grupo desliga um conjunto de serviços e guarda o estado de antes.", "services"),
            OptSearch(_servicesSearch, "Buscar grupo ou serviço…", Filter)));

        var total = Text("", 14, "TextBrush", FontWeights.Medium, wrap: true); total.VerticalAlignment = VerticalAlignment.Center;
        var restoreAll = DangerButton(Glyphs.Undo, "Restaurar todos");
        restoreAll.ToolTip = "Volta os serviços de todos os grupos ao estado de antes.";
        void RefreshTotal()
        {
            var off = ServiceGroupsService.Groups.Count(ServiceGroupsService.IsDisabled);
            total.Text = OptFmt("{0} de {1} grupos desligados", off, ServiceGroupsService.Groups.Length);
            PageBadgeText.Text = $"{off} de {ServiceGroupsService.Groups.Length} desligados";
            restoreAll.IsEnabled = off > 0;
        }

        var host = new StackPanel();
        foreach (var category in ServiceGroupsService.Groups.Select(g => g.Category).Distinct())
        {
            var rows = new List<(UIElement, string)>();
            foreach (var group in ServiceGroupsService.Groups.Where(g => g.Category == category))
            {
                var existing = ServiceGroupsService.Existing(group);
                var disabled = ServiceGroupsService.IsDisabled(group);
                var check = new CheckBox { IsChecked = disabled, IsEnabled = existing.Length > 0 };
                var detail = group.Description + (group.Warning != null ? "\n⚠ " + group.Warning : "") + $"\nServiços: {string.Join(", ", existing.DefaultIfEmpty("nenhum neste Windows"))}";
                // O interruptor já diz se está ligado: o selo só aparece no que foi mudado pelo app
                var row = ChoiceRow(check, group.Name, detail, disabled ? "Aplicado" : "", disabled ? "Success" : "Info");
                BindActionToggle(check,
                    off => off
                        // Grupos com efeito colateral sério (atualizações de segurança, acesso remoto) pedem confirmação
                        ? group.Warning != null && Msg($"{group.Name}?\n\n{group.Warning}\n\nO estado atual dos serviços fica guardado e volta ao desligar este interruptor.",
                                group.Name, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes
                            ? Task.FromResult(false)
                            : ExecuteTrackedAsync("Desligando: " + group.Name, async _ => await service.DisableAsync(group))
                        : ExecuteTrackedAsync("Restaurando: " + group.Name, async _ => await service.RestoreAsync(group)),
                    // Atualiza só a etiqueta: redesenhar a página trocava o interruptor no meio da animação e voltava a rolagem ao topo
                    () =>
                    {
                        var now = ServiceGroupsService.IsDisabled(group);
                        SetChoiceRowPill(check, now ? "Aplicado" : "", now ? "Success" : "Info");
                        if (ContentHost.IsAncestorOf(host)) RefreshTotal();
                    });
                rows.Add((row, string.Join(' ', group.Category, group.Name, group.Description, Tr(group.Category), Tr(group.Name), Tr(group.Description), string.Join(' ', group.Services))));
            }
            var section = OptGroup(OptGroupTitle(category), rows, ruled: false);
            groups.Add(section);
            host.Children.Add(section.Title); host.Children.Add(section.Body);
        }
        root.Children.Add(none);
        root.Children.Add(Mark(host, "services.list"));
        Filter(_servicesSearch);

        root.Children.Add(OptGroupTitle("Relacionado"));
        var open = new Button { Content = "Abrir Modo Jogo" };
        open.Click += (_, _) => OpenGamingTab(3);
        root.Children.Add(RowList(new[] { BenchRow(Glyphs.Shield, "Windows Defender", "Exclusões de pastas de jogos e liga/desliga da proteção em tempo real ficam em Modo Jogo → Sistema.", open) }));

        restoreAll.Click += async (_, _) =>
        {
            if (_operationRunning || PendingSystemMutations > 0) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
            var off = ServiceGroupsService.Groups.Where(ServiceGroupsService.IsDisabled).ToList();
            if (off.Count == 0 || Msg(Tr("Restaurar os serviços destes grupos ao estado de antes?") + "\n\n• " + string.Join("\n• ", off.Select(g => $"{Tr(g.Name)} ({string.Join(", ", ServiceGroupsService.Existing(g))})" + (g.Warning != null ? "\n   " + Tr("Enquanto desligado:") + " " + Tr(g.Warning) : ""))),
                    "Restaurar todos", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            // Um grupo com falha não impede os outros; o que não voltou continua no backup para tentar de novo
            var failures = new List<string>();
            SetBusy(restoreAll, true);
            try
            {
                await ExecuteTrackedAsync("Restaurando os grupos de serviços", async token =>
                {
                    foreach (var group in off)
                    {
                        token.ThrowIfCancellationRequested();
                        try { await service.RestoreAsync(group); }
                        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { failures.Add($"{Tr(group.Name)}: {Tr(ex.Message)}"); }
                    }
                    if (failures.Count > 0) throw new InvalidOperationException(OptFmt("{0} de {1} não concluídos.", failures.Count, off.Count));
                });
            }
            finally { SetBusy(restoreAll, false); }
            if (failures.Count > 0) Msg(Tr("Estes não foram concluídos; os outros continuam valendo:") + "\n\n• " + string.Join("\n• ", failures), "Restaurar todos", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (_currentPage == "services" && _servicesTab == 0) KeepScroll(ShowServices);
        };
        RefreshTotal();
        root.Children.Add(OptPin(ActionBar(total, restoreAll)));
        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>Serviços → Estado dos serviços: o que está rodando, o que está parado e botões para iniciar ou parar.</summary>
    private UIElement ServiceStatusCard()
    {
        var states = new ServiceStateService(_log);
        var root = new StackPanel();

        // Verificação de anti-cheat (2ª etapa): os cinco serviços conferidos
        var checkedStates = ServiceStateService.CheckedServices.Select(ServiceStateService.Read).ToList();
        var stopped = checkedStates.Where(s => s.Exists && !s.Running).ToList();
        var running = checkedStates.Count(s => s.Running);
        var actions = Array.Empty<Button>();
        if (stopped.Count > 0)
        {
            var startAll = IconButton(Glyphs.Play, stopped.Count == 1 ? "Iniciar o serviço parado" : $"Iniciar os {stopped.Count} parados", primary: true);
            startAll.Click += async (_, _) =>
            {
                SetBusy(startAll, true);
                try { await ExecuteTrackedAsync("Iniciando serviços da verificação", async token => { foreach (var s in stopped) await states.StartAsync(s.Name, token); }); }
                finally { SetBusy(startAll, false); }
                if (_currentPage == "services") KeepScroll(ShowServices);
            };
            actions = new[] { startAll };
        }
        root.Children.Add(Lead("Verificação de serviços (2ª etapa)",
            $"{running} de {checkedStates.Count} rodando. Verificações de anti-cheat e de campeonatos conferem se estes serviços estão ativos; parados, a verificação pode reprovar o PC.",
            Reading("Rodando", $"{running}/{checkedStates.Count}", null, 30, stopped.Count == 0 ? "TextBrush" : "WarningBrush").Panel, actions));
        var notice = Notice(stopped.Count == 0
            ? "Todos os serviços da verificação estão rodando."
            : $"Parados: {string.Join(", ", stopped.Select(s => s.Name))}. Use \"Iniciar\" antes da verificação. Para não pará-los de novo, use a otimização \"Avançada sem parar serviços\" e desmarque SysMain e Telemetria no Modo Jogo.", stopped.Count == 0 ? "Success" : "Warning");
        notice.Margin = new Thickness(0, 12, 0, 12);
        root.Children.Add(notice);
        root.Children.Add(RowList(checkedStates.Select(state => ServiceStateRow(state, states, verified: true))));

        var others = new List<OptListGroup>();
        var search = OptSearch(_servicesSearch, "Buscar serviço…", query => { _servicesSearch = query; OptFilter(others, query); });
        var bar = OptToolbar(SectionHeader("Outros serviços que o app pode parar", "Parar aqui vale até o Windows precisar do serviço ou reiniciar; para desligar de vez, use a aba Grupos."), search);
        bar.Margin = new Thickness(0, 24, 0, 0);
        root.Children.Add(bar);
        var list = OptGroup(new Border(), ServiceStateService.OtherServices().Select(ServiceStateService.Read).Where(s => s.Exists).OrderBy(s => s.Running).ThenBy(s => s.DisplayName)
            .Select(state => ((UIElement)ServiceStateRow(state, states), state.DisplayName + " " + state.Name)));
        others.Add(list);
        root.Children.Add(list.Body);
        OptFilter(others, _servicesSearch);
        return root;
    }

    private Grid ServiceStateRow(ServiceState state, ServiceStateService states, bool verified = false)
    {
        var startLabel = state.StartType switch { "auto" => "Automático", "delayed-auto" => "Automático (atrasado)", "disabled" => "Desativado", "demand" => "Manual", _ => state.StartType };
        var right = new List<FrameworkElement>();
        // Rodando é o normal: selo só no que está fora disso
        if (!state.Exists) right.Add(Pill("Ausente", "Warning"));
        else if (state.Disabled && !state.Running) right.Add(Pill("Desativado", "Danger"));
        else if (!state.Running) right.Add(Pill("Parado", "Warning"));
        else right.Add(Text("Rodando", 13, "MutedBrush"));
        if (state.Exists)
        {
            var action = state.Running ? IconButton(Glyphs.Pause, "Parar") : IconButton(Glyphs.Play, "Iniciar");
            action.MinWidth = 96;
            action.IsEnabled = !state.Running || state.CanStop;
            if (state.Running && !state.CanStop) { action.ToolTip = "O Windows não permite parar este serviço."; ToolTipService.SetShowOnDisabled(action, true); }
            System.Windows.Automation.AutomationProperties.SetName(action, Tr(state.Running ? "Parar" : "Iniciar") + ": " + state.DisplayName);
            action.Click += async (_, _) =>
            {
                var title = (state.Running ? "Parando: " : "Iniciando: ") + state.DisplayName;
                SetBusy(action, true);
                try { await ExecuteTrackedAsync(title, token => state.Running ? states.StopAsync(state.Name, token) : states.StartAsync(state.Name, token)); }
                finally { SetBusy(action, false); }
                if (_currentPage == "services") KeepScroll(ShowServices);
            };
            right.Add(action);
        }
        // Serviço da verificação parado: marca de aviso à esquerda e o risco por escrito, além do selo
        var atRisk = verified && state.Exists && !state.Running;
        var row = OptSystemRow(BenchRow(verified ? atRisk ? Glyphs.Warning : state.Exists ? Glyphs.Check : Glyphs.Info : null, state.DisplayName, state.Exists ? $"{state.Name} · Início: {startLabel}" : $"{state.Name} · Não existe neste Windows", right.ToArray()));
        if (atRisk)
        {
            ((TextBlock)row.Children[0]).SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            OptRowTexts(row).Children.Add(Text("Parado, pode reprovar o PC na verificação.", 13, "WarningBrush", wrap: true));
        }
        return row;
    }
}
