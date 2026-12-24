using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Recursos: automação, atalhos, downloads e benchmarks.</summary>
public partial class MainWindow
{
    private int _resourcesTab;

    // ================= Recursos =================
    private void ShowResources()
    {
        PageTitle.Text = "Recursos";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        root.Children.Add(Tabs(new[] { (Glyphs.Rocket2, "Automação"), (Glyphs.Lightning, "Atalhos"), (Glyphs.Download, "Downloads"), (Glyphs.Speed, "Benchmark") }, _resourcesTab, tab =>
        {
            _resourcesTab = tab; ShowResources(); AnimatePageIn();
        }));
        switch (_resourcesTab)
        {
            case 1: root.Children.Add(ShortcutsCard()); break;
            case 2: root.Children.Add(LinksCard("Downloads recomendados", "Ferramentas gratuitas e confiáveis para drivers, monitoramento e manutenção. Todos os links levam ao site oficial.", Downloads)); break;
            case 3: root.Children.Add(BenchmarkCard()); break;
            default: root.Children.Add(AutomationCards()); break;
        }
        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private UIElement AutomationCards()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeader("Manutenção sem esforço", "Siga a ordem: verifique o sistema, instale os runtimes e reinstale o driver de vídeo."));
        var steps = new List<UIElement>();

        // Só o primeiro passo leva o botão principal: a ordem importa e é por ele que se começa
        Grid Automation(string key, string title, string description, string[] features, string action, Action run)
        {
            var button = IconButton(Glyphs.Play, action, primary: steps.Count == 0);
            button.Click += (_, _) => run();
            var row = ActionRow(null, title, description, button);
            var number = Text((steps.Count + 1).ToString(), 20, "TextSecondaryBrush", FontWeights.Medium);
            number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            number.Tag = Translator.SystemDataTag; number.Width = 32; number.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Insert(0, number);
            var included = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var feature in features)
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 4) };
                var mark = GlyphIcon(Glyphs.Check, 14, "MutedBrush"); mark.Margin = new Thickness(0, 0, 6, 0);
                item.Children.Add(mark);
                item.Children.Add(Text(feature, 12, "TextSecondaryBrush"));
                included.Children.Add(item);
            }
            row.Children.OfType<StackPanel>().First(p => Grid.GetColumn(p) == 1).Children.Add(included);
            return Mark(row, key);
        }

        steps.Add(Automation("resources.check", "Verificação de corrupção",
            "Roda ChkDsk, SFC e DISM para encontrar e reparar arquivos corrompidos do Windows, e uma verificação final do SFC.",
            new[] { "Verificação do disco (ChkDsk)", "Arquivos do sistema (SFC)", "Imagem do Windows (DISM)" }, "Iniciar verificação", () =>
            {
                if (Msg("A verificação completa pode levar 30 minutos ou mais. Você pode continuar usando o PC, mas evite jogos pesados enquanto ela roda. Iniciar?", "Verificação de corrupção", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    _ = RunLiveAsync("corrupcao");
            }));
        steps.Add(Automation("resources.runtimes", "Runtimes e DirectX",
            "Baixa e instala o Visual C++, o DirectX e o .NET Desktop Runtime pelo winget. Corrige erros de DLL faltando.",
            new[] { "Visual C++ 2010–2022", "DirectX (runtime)", ".NET Desktop Runtime" }, "Instalar runtimes", async () =>
            {
                if (!GamingService.IsWingetAvailable()) { Msg("O winget (Instalador de Aplicativos) não foi encontrado. Instale o \"Instalador de Aplicativos\" pela Microsoft Store e tente de novo.", "Runtimes", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                var ids = GamingService.Redistributables.Where(r => r.WingetId != "Microsoft.XNARedist").Select(r => r.WingetId).ToList();
                var progress = new Progress<string>(line => { OperationStatus.Text = line; _log.Write(line.StartsWith("[ERRO]") ? "ERROR" : "INFO", line); });
                await ExecuteTrackedAsync("Instalando runtimes", async token => await Gaming.InstallRedistributablesAsync(ids, progress, token));
            }));
        steps.Add(Automation("resources.driver", "Reinstalação limpa do driver",
            "Remove o driver de vídeo atual com o DDU, reinicia e abre o instalador do driver novo assim que você entrar no Windows.",
            new[] { "Remoção completa com DDU", "Ponto de restauração antes", "Instalador abre sozinho" }, "Abrir instalação limpa", () => NavigateTo("drivers")));
        panel.Children.Add(RowList(steps));

        var note = Text("Depois de reinstalar o driver, os jogos recompilam os shaders: as primeiras partidas podem travar um pouco até o cache ser refeito.", 13, "MutedBrush", wrap: true);
        note.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0); note.MaxWidth = 640; note.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(note);
        return panel;
    }

    private UIElement ShortcutsCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeader("Essenciais para preparar qualquer PC", "Atalhos de um clique para as configurações e ferramentas do Windows que mais importam para desempenho."));
        var items = new (string Glyph, string Title, string Detail, Action Run)[]
        {
            (Glyphs.Restore2, "Criar ponto de restauração", "Antes de qualquer mudança grande", () => NavigateTo("restore")),
            (Glyphs.Broom, "Limpeza rápida", "Arquivos temporários e caches", () => _ = PrepareOperationAsync("quickclean")),
            (Glyphs.Game, "Modo de Jogo do Windows", "Configurações → Jogos", () => Launch("ms-settings:gaming-gamemode")),
            (Glyphs.Monitor, "Gráficos (GPU por app)", "Configurações → Vídeo → Gráficos", () => Launch("ms-settings:display-advancedgraphics")),
            (Glyphs.Monitor, "Taxa de atualização do monitor", "Configurações → Vídeo avançado", () => Launch("ms-settings:display-advanced")),
            (Glyphs.Battery, "Opções de energia", "Planos de energia do Windows", () => Launch("powercfg.cpl")),
            (Glyphs.Speed, "Opções de desempenho", "Efeitos visuais e memória virtual", () => Launch("SystemPropertiesPerformance.exe")),
            (Glyphs.Drive, "Otimizar unidades", "TRIM e desfragmentação", () => Launch("dfrgui.exe")),
            (Glyphs.Broom, "Limpeza de disco", "Ferramenta do Windows", () => Launch("cleanmgr.exe")),
            (Glyphs.Refresh, "Windows Update", "Verificar atualizações", () => Launch("ms-settings:windowsupdate")),
            (Glyphs.Apps, "Programas instalados", "Desinstalar programas", () => NavigateTo("apps")),
            (Glyphs.Power, "Aplicativos de inicialização", "O que abre com o Windows", () => NavigateTo("startup")),
        };
        panel.Children.Add(LinkGrid(items.Select(i => ActionTile(i.Glyph, i.Title, i.Detail, i.Run))));
        return panel;
    }

    /// <summary>Card único com atalhos em colunas: cada um só ganha fundo ao passar o mouse ou receber o foco.</summary>
    private Border LinkGrid(IEnumerable<Button> tiles)
    {
        var grid = Responsive(new UniformGrid { Columns = 3 }, 240, 3);
        foreach (var tile in tiles) grid.Children.Add(tile);
        var card = HomeCard(grid); card.Padding = new Thickness(AppearanceService.Space(8));
        return card;
    }

    /// <summary>Atalho de <see cref="LinkGrid"/>: ícone, título e um detalhe opcional.</summary>
    private static Button ActionTile(string glyph, string title, string? detail, Action run)
    {
        var row = new DockPanel();
        var icon = GlyphIcon(glyph, 18, "TextSecondaryBrush"); icon.Width = 20; icon.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Text(title, 14, "TextBrush", FontWeights.Medium));
        if (detail != null) { var d = Text(detail, 13, "MutedBrush"); d.Margin = new Thickness(0, 2, 0, 0); text.Children.Add(d); }
        row.Children.Add(text);
        var tile = new Button { Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 44, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0) };
        tile.SetResourceReference(StyleProperty, "GhostButton");
        System.Windows.Automation.AutomationProperties.SetName(tile, Translator.Tr(title));
        tile.Click += (_, _) => run();
        return tile;
    }

    private void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { ShowToast("Não foi possível abrir", ex.Message, "Danger"); }
    }

    private static readonly (string Name, string Category, string Description, string Url)[] Downloads =
    {
        ("DDU (Display Driver Uninstaller)", "Drivers", "Remove completamente drivers de vídeo e áudio.", "https://www.wagnardsoft.com/display-driver-uninstaller-ddu-"),
        ("NVCleanstall", "Drivers", "Instalador do driver NVIDIA sem telemetria e componentes extras.", "https://www.techpowerup.com/nvcleanstall/"),
        ("NVIDIA Profile Inspector", "Drivers", "Configurações avançadas e ocultas do driver NVIDIA por jogo.", "https://github.com/Orbmu2k/nvidiaProfileInspector/releases"),
        ("LatencyMon", "Diagnóstico", "Mede a latência DPC e aponta drivers que causam travadas e estalos.", "https://www.resplendence.com/latencymon"),
        ("HWiNFO", "Monitoramento", "Sensores de temperatura, clocks e voltagens de todo o hardware.", "https://www.hwinfo.com/download/"),
        ("MSI Afterburner", "Monitoramento", "Overclock da placa de vídeo e contador de FPS na tela (com o RTSS).", "https://www.msi.com/Landing/afterburner/graphics-cards"),
        ("CPU-Z", "Diagnóstico", "Detalhes do processador, da memória e da placa-mãe.", "https://www.cpuid.com/softwares/cpu-z.html"),
        ("CrystalDiskInfo", "Diagnóstico", "Saúde e temperatura de SSDs e HDs.", "https://crystalmark.info/en/software/crystaldiskinfo/"),
        ("CrystalDiskMark", "Diagnóstico", "Velocidade de leitura e gravação do disco.", "https://crystalmark.info/en/software/crystaldiskmark/"),
        ("Process Explorer", "Sistema", "Gerenciador de tarefas avançado da Microsoft (Sysinternals).", "https://learn.microsoft.com/sysinternals/downloads/process-explorer"),
        ("7-Zip", "Sistema", "Compactador de arquivos gratuito e leve.", "https://www.7-zip.org/"),
        ("Rufus", "Sistema", "Cria pendrives de instalação do Windows.", "https://rufus.ie/"),
    };

    private static readonly (string Name, string Category, string Description, string Url)[] Benchmarks =
    {
        ("Prime95", "CPU", "Teste de estresse da CPU e da memória: estabilidade e temperatura máxima.", "https://www.mersenne.org/download/"),
        ("OCCT", "Sistema", "Estresse de CPU, GPU, memória e fonte com detecção de erros.", "https://www.ocbase.com/"),
        ("Linpack Xtreme", "CPU", "Teste curto e pesado para validar overclock da CPU e da memória.", "https://www.techpowerup.com/download/linpack-xtreme/"),
        ("AIDA64", "Sistema", "Benchmark de memória e cache, estresse e sensores.", "https://www.aida64.com/downloads"),
        ("Cinebench", "CPU", "Pontuação de desempenho em um e em vários núcleos.", "https://www.maxon.net/cinebench"),
        ("3DMark", "GPU", "Benchmark de placa de vídeo usado como referência mundial.", "https://store.steampowered.com/app/223850/3DMark/"),
    };

    /// <summary>Lista de sites oficiais, agrupada pela categoria.</summary>
    private StackPanel LinksCard(string title, string subtitle, (string Name, string Category, string Description, string Url)[] links)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeader(title, subtitle));
        foreach (var group in links.GroupBy(l => l.Category))
        {
            panel.Children.Add(GroupTitle(group.Key));
            var rows = new List<UIElement>();
            foreach (var (name, _, description, url) in group)
            {
                var open = GhostButton("Abrir site", Glyphs.OpenInNew);
                System.Windows.Automation.AutomationProperties.SetName(open, Translator.Tr("Abrir site") + ": " + name);
                open.ToolTip = url;
                open.Click += (_, _) => OpenUrl(url);
                var row = BenchRow(null, name, description, open);
                if (row.Children.OfType<StackPanel>().First().Children[0] is TextBlock label) label.Tag = Translator.SystemDataTag;
                rows.Add(row);
            }
            var card = RowList(rows); card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(16));
            panel.Children.Add(card);
        }
        return panel;
    }

    private UIElement BenchmarkCard()
    {
        var panel = new StackPanel();
        var run = IconButton(Glyphs.Play, "Rodar benchmark", primary: true);
        run.Click += (_, _) => _ = PrepareOperationAsync("benchmark");
        var history = GhostButton("Ver no Histórico");
        history.Click += (_, _) => NavigateTo("history");
        var hero = Lead("Benchmark do Qrztweaks", "Mede CPU, disco e tempo de inicialização para comparar antes e depois das otimizações. Os resultados ficam no Histórico.", null, run, history);
        hero.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        panel.Children.Add(hero);
        panel.Children.Add(LinksCard("Ferramentas de estresse e benchmark", "Use para testar estabilidade depois de overclock ou para comparar com outros PCs.", Benchmarks));
        return panel;
    }
}
