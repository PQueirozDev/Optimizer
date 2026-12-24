using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    private GamingService? _gaming;
    private GamingService Gaming => _gaming ??= new GamingService(_log);

    #region Gaming Page
    private void ShowGaming()
    {
        PageTitle.Text = "Modo Jogo";
        var session = GamingService.ActiveSession();
        PageBadge.Visibility = session is null ? Visibility.Collapsed : Visibility.Visible;
        PageBadgeText.Text = session?.RecoveryPending == true ? "Restauração pendente" : "Modo Jogo ativo";
        UpdateGameModeBadge();
        var root = new StackPanel();
        root.Children.Add(Mark(Tabs(new[] { (Glyphs.Game, "Modo Jogo"), (Glyphs.Settings, "Jogos"), (Glyphs.Monitor, "NVIDIA"), (Glyphs.Lightning, "Sistema") }, _gamingTab, tab =>
        {
            _gamingTab = tab;
            ShowGaming();
            AnimatePageIn();
        }), "gaming.tabs"));

        switch (_gamingTab)
        {
            case 1:
                root.Children.Add(GameConfigsCard());
                root.Children.Add(TwoColumns(GameProfilesCard(), RedistributablesCard()));
                break;
            case 2:
                root.Children.Add(NvidiaCard());
                break;
            case 3:
                root.Children.Add(QuickBoostsCard());
                root.Children.Add(DefenderCard());
                root.Children.Add(Win32PriorityCard());
                break;
            default:
                root.Children.Add(session is null ? GameModeSetupCard() : GameModeActiveCard(session));
                if (GamingService.DetectX3d(GamingService.ProcessorName()) is { } x3d) root.Children.Add(X3dCard(x3d));
                break;
        }

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>Duas colunas iguais; abaixo de 700 px uma vai para baixo da outra.</summary>
    private static Grid TwoColumns(UIElement left, UIElement right) => GamesSplit((FrameworkElement)left, (FrameworkElement)right, 700, 16, 1, 0);

    // ================= Peças desta área (jogos, desempenho, rede e BIOS) =================
    // Listas recolhidas que o usuário abriu: continuam abertas quando a página é redesenhada
    private readonly HashSet<string> _gamesOpen = new();

    /// <summary>
    /// Duas partes lado a lado que se empilham quando a largura fica abaixo de <paramref name="stackBelow"/>.
    /// Com <paramref name="rightWeight"/> 0, a direita ocupa só o que precisa.
    /// </summary>
    private static Grid GamesSplit(FrameworkElement left, FrameworkElement right, double stackBelow, double gap = 24, double rightWeight = 0, double? stackGap = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = rightWeight > 0 ? new GridLength(rightWeight, GridUnitType.Star) : GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(left); grid.Children.Add(right);
        var margin = right.Margin;
        bool? stacked = null;
        void Fit(double width)
        {
            var stack = width > 0 && width < stackBelow;
            if (stack == stacked) return;
            stacked = stack;
            Grid.SetColumnSpan(left, stack ? 2 : 1);
            Grid.SetRow(right, stack ? 1 : 0); Grid.SetColumn(right, stack ? 0 : 1); Grid.SetColumnSpan(right, stack ? 2 : 1);
            right.Margin = stack ? new Thickness(margin.Left, margin.Top + (stackGap ?? gap), margin.Right, margin.Bottom) : new Thickness(margin.Left + gap, margin.Top, margin.Right, margin.Bottom);
        }
        grid.SizeChanged += (_, e) => Fit(e.NewSize.Width);
        Fit(0);
        return grid;
    }

    /// <summary>Abertura da página: como o Lead, mas a leitura desce para baixo do texto em janelas estreitas e aceita controles antes das ações.</summary>
    private static Border GamesLead(string title, string text, FrameworkElement? right, FrameworkElement? controls, params Button[] actions)
    {
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Text(title, 20, "TextBrush", FontWeights.SemiBold, wrap: true));
        var body = Text(text, 13, "TextSecondaryBrush", wrap: true); body.Margin = new Thickness(0, 6, 0, 0); body.LineHeight = 20; body.MaxWidth = 680; body.HorizontalAlignment = HorizontalAlignment.Left;
        left.Children.Add(body);
        if (controls != null) left.Children.Add(controls);
        if (actions.Length > 0)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 16, 0, -8) };
            foreach (var action in actions) { action.Margin = new Thickness(0, 0, 8, 8); row.Children.Add(action); }
            left.Children.Add(row);
        }
        if (right != null) right.VerticalAlignment = VerticalAlignment.Center;
        var card = HomeCard(right is null ? left : GamesSplit(left, right, 700, 32, 0, 20), "HeroBrush");
        card.Padding = new Thickness(AppearanceService.Space(24));
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        return card;
    }

    /// <summary>Cabeçalho de card: título 16, explicação e, à direita, um selo ou botão.</summary>
    private static DockPanel GamesHead(string title, string? detail, FrameworkElement? right = null)
    {
        var dock = new DockPanel();
        if (right != null) { right.VerticalAlignment = VerticalAlignment.Top; right.Margin = new Thickness(16, 0, 0, 0); DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var texts = new StackPanel();
        texts.Children.Add(Text(title, 16, "TextBrush", FontWeights.SemiBold, wrap: true));
        if (!string.IsNullOrWhiteSpace(detail)) { var d = Text(detail, 13, "MutedBrush", wrap: true); d.Margin = new Thickness(0, 4, 0, 0); d.LineHeight = 19; texts.Children.Add(d); }
        dock.Children.Add(texts);
        return dock;
    }

    /// <summary>Grupo da página: cabeçalho e conteúdo, com 24 px até o próximo.</summary>
    private static StackPanel GamesSection(FrameworkElement? header, params UIElement[] content)
    {
        var section = new StackPanel { Margin = new Thickness(0, 0, 0, AppearanceService.Space(24)) };
        if (header != null) section.Children.Add(header);
        foreach (var item in content) section.Children.Add(item);
        return section;
    }

    /// <summary>Leituras lado a lado, que quebram de linha quando falta espaço.</summary>
    private static WrapPanel GamesReadings(params FrameworkElement[] readings)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, -12) };
        for (var i = 0; i < readings.Length; i++) { readings[i].Margin = new Thickness(0, 0, i == readings.Length - 1 ? 0 : 32, 12); row.Children.Add(readings[i]); }
        return row;
    }

    /// <summary>Linha com interruptor para uma <see cref="RowList"/>: a linha inteira liga e desliga.</summary>
    private static CheckBox GamesSwitchRow(CheckBox check, string title, string? detail, FrameworkElement? badge = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text(title, 14, "TextBrush", FontWeights.Medium, wrap: true));
        if (!string.IsNullOrWhiteSpace(detail)) { var d = Text(detail, 13, "MutedBrush", wrap: true); d.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(d); }
        grid.Children.Add(texts);
        if (badge != null) { badge.Margin = new Thickness(12, 0, 0, 0); badge.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(badge, 1); grid.Children.Add(badge); }
        check.Content = grid;
        check.SetResourceReference(StyleProperty, "SwitchCheckBox");
        check.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        check.Margin = new Thickness(0, AppearanceService.Space(12), 0, AppearanceService.Space(12));
        System.Windows.Automation.AutomationProperties.SetName(check, Translator.Tr(title));
        return check;
    }

    /// <summary>Marca o título (e, se pedido, o detalhe) de uma <see cref="BenchRow"/> como dado do sistema, que não se traduz.</summary>
    private static Grid GamesData(Grid row, bool detailToo = false)
    {
        var texts = row.Children.OfType<StackPanel>().First();
        foreach (var block in texts.Children.OfType<TextBlock>().Take(detailToo ? 2 : 1)) block.Tag = Translator.SystemDataTag;
        return row;
    }

    /// <summary>Campo de formulário com o rótulo em cima.</summary>
    private static StackPanel GamesField(string caption, FrameworkElement input)
    {
        var field = new StackPanel { Margin = new Thickness(0, 0, 12, 12) };
        var label = Text(caption, 12, "MutedBrush"); label.Margin = new Thickness(0, 0, 0, 6);
        field.Children.Add(label);
        input.Margin = new Thickness(0);
        field.Children.Add(input);
        return field;
    }

    /// <summary>Filtro em pastilha: o escolhido fica um degrau acima. Nunca usa o botão principal.</summary>
    private static Button GamesChip(string text, bool selected, Action click)
    {
        var chip = new Button { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 4, 4) };
        chip.SetResourceReference(StyleProperty, selected ? "SecondaryButton" : "GhostButton");
        if (selected) System.Windows.Automation.AutomationProperties.SetItemStatus(chip, Translator.Tr("Filtro atual"));
        chip.Click += (_, _) => click();
        return chip;
    }

    /// <summary>Campo de busca com o texto de exemplo por cima enquanto está vazio.</summary>
    private static Grid GamesSearch(string value, string placeholder, Action<string> changed)
    {
        var host = new Grid();
        var box = new TextBox { Text = value, Height = 36, Padding = new Thickness(36, 0, 12, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, Translator.Tr(placeholder));
        var icon = GlyphIcon(Glyphs.Search, 16, "MutedBrush"); icon.HorizontalAlignment = HorizontalAlignment.Left; icon.Margin = new Thickness(12, 0, 0, 0); icon.IsHitTestVisible = false;
        var hint = Text(placeholder, 13, "MutedBrush"); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(38, 0, 12, 0);
        hint.Visibility = value.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; changed(box.Text); };
        host.Children.Add(box); host.Children.Add(icon); host.Children.Add(hint);
        return host;
    }

    /// <summary>Parte menos importante recolhida atrás de um botão de texto.</summary>
    private StackPanel GamesDisclosure(string key, string closed, string open, FrameworkElement content)
    {
        var host = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var button = GhostButton(closed, Glyphs.ChevronDown);
        button.HorizontalAlignment = HorizontalAlignment.Left; button.Margin = new Thickness(0, 0, 0, 8);
        var parts = (StackPanel)button.Content;
        void Sync()
        {
            var on = _gamesOpen.Contains(key);
            content.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)parts.Children[0]).Text = on ? Glyphs.ChevronUp : Glyphs.ChevronDown;
            ((TextBlock)parts.Children[1]).Text = on ? open : closed;
        }
        button.Click += (_, _) => { if (!_gamesOpen.Remove(key)) _gamesOpen.Add(key); Sync(); };
        Sync();
        host.Children.Add(button); host.Children.Add(content);
        return host;
    }

    // ================= Sessão do Modo Jogo =================
    private FrameworkElement GameModeSetupCard()
    {
        var root = new StackPanel();
        var closing = Reading("Programas a fechar", "0", null, 30);
        var pausing = Reading("Serviços a pausar", "0", null, 30);
        var running = GamingService.RunningBackgroundApps();
        var appChecks = new List<(CheckBox Check, string Name)>();
        var serviceChecks = new List<(CheckBox Check, string Name)>();
        void Count()
        {
            closing.Value.Text = appChecks.Count(c => c.Check.IsChecked == true).ToString();
            pausing.Value.Text = serviceChecks.Count(c => c.Check.IsChecked == true).ToString();
        }
        CheckBox Switch(CheckBox check, string title, string detail, FrameworkElement? badge = null)
        {
            check.Checked += (_, _) => Count(); check.Unchecked += (_, _) => Count();
            return GamesSwitchRow(check, title, detail, badge);
        }

        // Primeiro os que estão abertos agora: são os que fazem diferença. Os outros ficam recolhidos
        var open = new List<UIElement>(); var notOpen = new List<UIElement>();
        foreach (var app in GamingService.BackgroundApps)
        {
            var isRunning = running.Contains(app.Name);
            var check = new CheckBox { IsChecked = isRunning && !app.Description.StartsWith("Feche só", StringComparison.Ordinal) };
            (isRunning ? open : notOpen).Add(Switch(check, app.Name, app.Description));
            appChecks.Add((check, app.Name));
        }
        var programs = new StackPanel();
        programs.Children.Add(GroupTitle("Programas abertos agora"));
        programs.Children.Add(open.Count > 0 ? RowList(open) : RowList(new UIElement[] { BenchRow(null, "Nenhum programa da lista está aberto", "Não há o que fechar em segundo plano agora.") }));
        if (notOpen.Count > 0)
            programs.Children.Add(GamesDisclosure("gaming.closed", L($"Mostrar {notOpen.Count} que não estão abertos", $"Show {notOpen.Count} that aren't open"), L("Ocultar os que não estão abertos", "Hide the ones that aren't open"), RowList(notOpen)));

        var x3d = GamingService.DetectX3d(GamingService.ProcessorName());
        var planCheck = new CheckBox { IsChecked = x3d is not { DualCcd: true } };
        var standbyCheck = new CheckBox { IsChecked = true };
        programs.Children.Add(GroupTitle("Energia e memória"));
        programs.Children.Add(RowList(new UIElement[]
        {
            Switch(planCheck, PowerPlanService.IsQrzInstalled() ? "Plano de energia Qrz" : "Plano de energia Alto desempenho",
                x3d is { DualCcd: true } ? "Desmarcado: no seu Ryzen X3D o plano Equilibrado é o que deixa o Windows usar o CCD com cache." : "O processador mantém a frequência alta durante o jogo. O plano anterior volta ao desativar."),
            Switch(standbyCheck, "Liberar memória em espera ao iniciar", "Esvazia o cache de arquivos que o Windows guarda na RAM. Ajuda em jogos com engasgos quando a memória está quase cheia."),
        }));

        var services = new StackPanel();
        services.Children.Add(GroupTitle("Serviços para pausar durante a sessão"));
        services.Children.Add(RowList(GamingService.PausableServices.Select(service =>
        {
            var check = new CheckBox { IsChecked = service.Default };
            serviceChecks.Add((check, service.Name));
            return (UIElement)Switch(check, service.Title, service.Description);
        }).ToList()));
        Count();

        var start = Mark(IconButton(Glyphs.Play, "Ativar Modo Jogo", primary: true), "gaming.start");
        start.Click += async (_, _) =>
        {
            var apps = appChecks.Where(c => c.Check.IsChecked == true).Select(c => c.Name).ToList();
            var paused = serviceChecks.Where(c => c.Check.IsChecked == true).Select(c => c.Name).ToList();
            var progress = new Progress<string>(line => { OperationStatus.Text = line; _log.Write("INFO", line); });
            SetBusy(start, true);
            try
            {
                await ExecuteTrackedAsync("Ativando Modo Jogo", async _ =>
                    await Gaming.StartSessionAsync(apps, paused, planCheck.IsChecked == true, standbyCheck.IsChecked == true, progress));
            }
            finally { SetBusy(start, false); }
            if (_currentPage == "gaming") ShowGaming();
            UpdateGameModeBadge();
        };
        var safe = Text("Nada é desinstalado nem desativado de forma permanente.", 13, "MutedBrush", wrap: true); safe.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(GamesLead("Modo Jogo desligado",
            "Fecha programas em segundo plano, pausa serviços que disputam disco e internet e ativa o plano Alto desempenho enquanto você joga. Ao desativar, tudo volta como estava — mesmo que o PC reinicie no meio.",
            GamesReadings(closing.Panel, pausing.Panel), safe, start));
        root.Children.Add(GamesSection(null, GamesSplit(programs, services, 760, 24, 1, 16)));
        return root;
    }

    private FrameworkElement GameModeActiveCard(GamingService.GameSession session)
    {
        var root = new StackPanel();
        var since = session.StartedAtUtc.ToLocalTime();
        var stop = IconButton(session.RecoveryPending ? Glyphs.Undo : Glyphs.Stop, session.RecoveryPending ? "Tentar novamente" : "Desativar Modo Jogo", primary: true);
        stop.Click += async (_, _) =>
        {
            var progress = new Progress<string>(line => { OperationStatus.Text = line; _log.Write("INFO", line); });
            SetBusy(stop, true);
            try { await ExecuteTrackedAsync("Desativando Modo Jogo", async _ => await Gaming.EndSessionAsync(progress)); }
            finally { SetBusy(stop, false); }
            if (_currentPage == "gaming") ShowGaming();
            UpdateGameModeBadge();
        };
        var standby = SecondaryButton(Glyphs.Memory, "Liberar memória em espera");
        standby.Click += (_, _) => PurgeStandbyNow();
        var tone = session.RecoveryPending ? "WarningBrush" : "TextBrush";
        root.Children.Add(GamesLead(session.RecoveryPending ? "Restauração pendente" : "Modo Jogo ligado",
            session.RecoveryPending ? "Alguns itens não foram restaurados. Tente novamente para concluir a restauração." :
            $"Ativo desde {since:HH:mm} de {since:dd/MM}. Ao terminar de jogar, desative para reiniciar os serviços e voltar ao plano de energia anterior. Os programas fechados podem ser abertos de novo normalmente.",
            GamesReadings(Reading("Programas fechados", session.ClosedApps.Count.ToString(), null, 30).Panel,
                Reading(session.RecoveryPending ? "Serviços a restaurar" : "Serviços pausados", session.StoppedServices.Count.ToString(), null, 30, tone).Panel),
            null, stop, standby));

        var rows = new List<UIElement>();
        foreach (var name in session.StoppedServices)
        {
            var title = GamingService.PausableServices.FirstOrDefault(s => s.Name == name)?.Title ?? name;
            rows.Add(BenchRow(null, title, null, Pill(session.RecoveryPending ? "Pendente" : "Pausado", session.RecoveryPending ? "Warning" : "Info")));
        }
        if (session.PreviousPowerPlan != null) rows.Add(BenchRow(null, "Plano de energia a restaurar", null, Pill(session.RecoveryPending ? "Pendente" : "Temporário", session.RecoveryPending ? "Warning" : "Info")));
        foreach (var name in session.ClosedApps) rows.Add(BenchRow(null, name, null, Pill("Fechado", "Muted")));
        if (rows.Count > 0) root.Children.Add(GamesSection(GroupTitle("O que mudou nesta sessão"), RowList(rows)));
        return root;
    }

    private void PurgeStandbyNow()
    {
        var ok = GamingService.PurgeStandbyList();
        _log.Write(ok ? "SUCCESS" : "WARN", ok ? "Memória em espera liberada" : "Não foi possível liberar a memória em espera");
        OperationStatus.Text = ok ? "Memória em espera liberada. O Windows volta a usá-la como cache conforme você abre arquivos." : "Não foi possível liberar a memória em espera (é preciso executar como administrador).";
    }

    /// <summary>Recomendações para Ryzen X3D: driver de chipset, Game Bar e plano de energia.</summary>
    private Border X3dCard(X3dInfo x3d)
    {
        var panel = new StackPanel();
        var hasDriver = GamingService.HasX3dChipsetDriver();
        var gameBar = GamingService.IsGameBarAllowed();
        panel.Children.Add(GamesHead($"Ryzen {x3d.Model} detectado",
            x3d.DualCcd
                ? "Seu processador tem dois CCDs e só um tem o 3D V-Cache. Para o Windows mandar o jogo ao CCD certo, ele precisa do driver de chipset da AMD, da Game Bar ativa e do plano de energia Equilibrado."
                : "Processador com 3D V-Cache em um único CCD. Mantenha o driver de chipset da AMD atualizado e ajuste a BIOS (EXPO e PBO) para tirar o máximo do cache.",
            Pill(x3d.DualCcd ? "Dois CCDs" : "Um CCD", "Info")));
        var checks = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        void Check(bool ok, string good, string bad)
        {
            // DockPanel: em fila horizontal o texto longo não quebrava e era cortado
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var icon = GlyphIcon(ok ? Glyphs.Check : Glyphs.Warning, 16, ok ? "SuccessBrush" : "WarningBrush"); icon.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(icon);
            var t = Text(ok ? good : bad, 13, "TextBrush", wrap: true); t.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(t);
            checks.Children.Add(row);
        }
        if (x3d.DualCcd)
        {
            Check(hasDriver, "Driver AMD 3D V-Cache Performance Optimizer instalado", "Driver AMD 3D V-Cache não encontrado: instale o pacote de chipset da AMD");
            Check(gameBar, "Game Bar permitida (o Windows usa ela para reconhecer jogos)", "Game Bar bloqueada por política: o Windows não reconhece o jogo para usar o CCD com cache");
            var plan = GamingService.ActivePowerPlan();
            Check(plan?.Equals("381b4222-f694-41f0-9685-ff5bb260df2e", StringComparison.OrdinalIgnoreCase) == true, "Plano de energia Equilibrado ativo", "Plano diferente do Equilibrado: a AMD recomenda o Equilibrado para estacionar o CCD sem cache");
        }
        else Check(true, "A Versão Avançada do otimizador já é compatível com o seu processador", "");
        panel.Children.Add(checks);
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var drivers = x3d.DualCcd && !hasDriver ? SecondaryButton(Glyphs.Download, "Driver de chipset AMD") : IconButton(Glyphs.Download, "Driver de chipset AMD");
        drivers.Click += (_, _) => OpenUrl("https://www.amd.com/en/support/download/drivers.html");
        var bios = IconButton(Glyphs.Chip, "Ajustes de BIOS");
        bios.Click += (_, _) => NavigateTo("bios");
        actions.Children.Add(drivers); actions.Children.Add(bios);
        if (x3d.DualCcd && !gameBar)
        {
            var fix = IconButton(Glyphs.Repair, "Liberar Game Bar");
            fix.Click += async (_, _) =>
            {
                try
                {
                    await PowerShellBridge.RunScriptAsync("Remove-ItemProperty -Path 'HKLM:\\SOFTWARE\\Policies\\Microsoft\\Windows\\GameDVR' -Name AllowGameDVR -ErrorAction SilentlyContinue");
                    _log.Write("SUCCESS", "Game Bar liberada para o agendamento do Ryzen X3D");
                    ShowGaming();
                }
                catch (Exception ex) { Msg(ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            actions.Children.Add(fix);
        }
        panel.Children.Add(actions);
        return Surface(panel);
    }

    private Border GameProfilesCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeader("Perfis de jogos", "Ajustes que o Windows aplica sempre que o jogo abrir. Removíveis a qualquer momento.", "game-profiles"));
        var gpu = new CheckBox { IsChecked = true, Content = "Usar a placa de vídeo dedicada", Margin = new Thickness(0, 0, 0, 8) };
        var fso = new CheckBox { IsChecked = false, Content = "Desativar otimizações de tela cheia", Margin = new Thickness(0, 0, 0, 8) };
        var priority = new CheckBox { IsChecked = true, Content = "Prioridade de CPU alta", Margin = new Thickness(0, 0, 0, 16) };
        panel.Children.Add(gpu); panel.Children.Add(fso); panel.Children.Add(priority);
        var add = SecondaryButton(Glyphs.Add, "Adicionar jogo (.exe)");
        add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0);
        add.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = L("Jogo (*.exe)|*.exe", "Game (*.exe)|*.exe"), Title = Tr("Escolha o executável do jogo") };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                Gaming.ApplyGameProfile(dialog.FileName, gpu.IsChecked == true, fso.IsChecked == true, priority.IsChecked == true);
                OperationStatus.Text = $"Perfil aplicado: {Path.GetFileName(dialog.FileName)}. Vale na próxima vez que o jogo abrir.";
                KeepScroll(ShowGaming);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Msg(ex.Message, "Perfis de jogos", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        panel.Children.Add(add);

        var profiles = Gaming.GameProfiles();
        if (profiles.Count > 0)
        {
            var list = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            foreach (var p in profiles)
            {
                var path = p.Meta.TryGetValue("path", out var value) ? value : "";
                var remove = QuietIcon(Glyphs.Delete, "Remover perfil", () =>
                {
                    try { Gaming.RevertGameProfile(path); KeepScroll(ShowGaming); }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException) { Msg(ex.Message, "Perfis de jogos", MessageBoxButton.OK, MessageBoxImage.Warning); }
                });
                var row = new DockPanel();
                var thumb = GameBanner(p.Title, 40, 8, () => GameArtService.ExecutableArtAsync(path)); thumb.Width = 72; thumb.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);
                row.Children.Add(GamesData(BenchRow(null, p.Title, p.Meta.TryGetValue("options", out var o) ? o : null, remove)));
                list.Children.Add(Hairline());
                list.Children.Add(row);
            }
            panel.Children.Add(list);
        }
        return Surface(panel);
    }

    private FrameworkElement QuickBoostsCard()
    {
        var qrzActive = PowerPlanService.IsQrzActive();
        var qrzInstalled = qrzActive || PowerPlanService.IsQrzInstalled();
        var planSide = new List<FrameworkElement>();
        if (qrzActive) planSide.Add(Pill("Ativo", "Success"));
        else
        {
            var planBtn = IconButton(Glyphs.Battery, qrzInstalled ? "Ativar" : "Instalar");
            planBtn.Click += async (_, _) =>
            {
                if (GamingService.DetectX3d(GamingService.ProcessorName()) is { DualCcd: true } &&
                    Msg("O plano Qrz desliga o estacionamento de núcleos. Em Ryzen X3D com dois CCDs isso pode fazer o jogo rodar no CCD sem 3D V-Cache. Ativar mesmo assim?", "Plano de energia Qrz", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                SetBusy(planBtn, true);
                try { await ExecuteTrackedAsync("Ativando plano de energia Qrz", async _ => await Task.Run(() => new PowerPlanService(_log).InstallAndActivate())); }
                finally { SetBusy(planBtn, false); }
                if (_currentPage == "gaming") ShowGaming();
            };
            planSide.Add(planBtn);
        }
        if (qrzInstalled)
        {
            var restore = GhostButton("Restaurar", Glyphs.Undo);
            restore.Click += async (_, _) =>
            {
                await ExecuteTrackedAsync("Restaurando plano de energia", async _ => await Task.Run(() => new PowerPlanService(_log).Restore()));
                if (_currentPage == "gaming") ShowGaming();
            };
            planSide.Add(restore);
        }
        var plan = BenchRow(null, "Plano de energia Qrz", qrzActive
            ? "Ativo. Plano de baixa latência: processador sempre em 100% e sem estacionamento de núcleos; PCIe, disco e Wi-Fi sem economia de energia."
            : "Plano de baixa latência: processador sempre em 100% e sem estacionamento de núcleos; PCIe, disco e Wi-Fi sem economia de energia. Restaurar volta ao plano anterior.", planSide.ToArray());

        var standbyBtn = IconButton(Glyphs.Memory, "Liberar");
        standbyBtn.Click += (_, _) => PurgeStandbyNow();
        var standby = BenchRow(null, "Memória em espera", "Esvazia o cache de arquivos na RAM, como o ISLC.", standbyBtn);

        var applied = Gaming.IsSvchostReductionApplied;
        var svchostBtn = IconButton(applied ? Glyphs.Undo : Glyphs.Check, applied ? "Reverter" : "Aplicar");
        svchostBtn.Click += (_, _) =>
        {
            try
            {
                if (applied) Gaming.RevertSvchostReduction(); else Gaming.ApplySvchostReduction();
                OperationStatus.Text = "Agrupamento de serviços alterado. Reinicie o PC para valer.";
                KeepScroll(ShowGaming);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException) { Msg(ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        var svchost = BenchRow(null, "Menos processos svchost", applied ? "Aplicado. Agrupa os serviços em menos processos (vale após reiniciar)." : "Agrupa os serviços do Windows em menos processos. Vale após reiniciar.", svchostBtn);

        var gamerBtn = new Button { Content = "Revisar", Tag = "gamer" };
        gamerBtn.Click += RunOperation_Click;
        var gamer = BenchRow(null, "Versão Avançada (jogos)", "Os ajustes permanentes de latência e desempenho, revisados item por item.", gamerBtn);
        return GamesSection(SectionHeader("Ajustes rápidos", "Ações pontuais e ajustes reversíveis com um clique.", "quick-tweaks"), RowList(new UIElement[] { plan, standby, svchost, gamer }));
    }

    private Border RedistributablesCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(GamesHead("Runtimes para jogos", "Bibliotecas que muitos jogos exigem. Faltando uma delas, o jogo fecha ao abrir ou mostra erro de DLL (MSVCP140, d3dx9, XINPUT...)."));
        var checks = new List<(CheckBox Check, string Id)>();
        foreach (var r in GamingService.Redistributables)
        {
            var check = new CheckBox { IsChecked = r.WingetId.StartsWith("Microsoft.VCRedist.2015", StringComparison.Ordinal) || r.WingetId == "Microsoft.DirectX" };
            if (checks.Count > 0) panel.Children.Add(Hairline());
            panel.Children.Add(GamesSwitchRow(check, r.Title, r.Description));
            checks.Add((check, r.WingetId));
        }
        var install = SecondaryButton(Glyphs.Download, "Instalar selecionados");
        install.HorizontalAlignment = HorizontalAlignment.Left; install.Margin = new Thickness(0, 12, 0, 0);
        install.Click += async (_, _) =>
        {
            var ids = checks.Where(c => c.Check.IsChecked == true).Select(c => c.Id).ToList();
            if (ids.Count == 0) { OperationStatus.Text = "Selecione pelo menos um runtime."; return; }
            if (!GamingService.IsWingetAvailable())
            {
                Msg("O winget (Instalador de Aplicativos) não foi encontrado. Instale o \"Instalador de Aplicativos\" pela Microsoft Store e tente de novo.", "Runtimes", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var progress = new Progress<string>(line => { OperationStatus.Text = line; _log.Write(line.StartsWith("[ERRO]") ? "ERROR" : "INFO", line); });
            SetBusy(install, true);
            try { await ExecuteTrackedAsync("Instalando runtimes", async token => await Gaming.InstallRedistributablesAsync(ids, progress, token)); }
            finally { SetBusy(install, false); }
        };
        panel.Children.Add(install);
        var summary = Text("Já instalados são ignorados. Pode levar alguns minutos.", 13, "MutedBrush", wrap: true); summary.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(summary);
        var source = Text("A instalação usa o winget, o gerenciador de pacotes da Microsoft.", 13, "MutedBrush", wrap: true);
        panel.Children.Add(source);
        return Surface(panel);
    }

    #endregion
}
