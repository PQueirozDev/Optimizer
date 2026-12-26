using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Camada visual: cabeçalho de cada página, busca rápida (Ctrl+K), notificações e abas.</summary>
public partial class MainWindow
{
    // ================= Cabeçalho de cada página =================
    // Linha discreta acima do título = categoria da barra lateral (no Início, o nome do computador)
    private static readonly Dictionary<string, (string Eyebrow, string Glyph, string Subtitle)> PageHeaders = new()
    {
        ["dashboard"] = ("Principal", Glyphs.Home, "Visão geral do desempenho e da saúde do seu computador."),
        ["mypc"] = ("Principal", Glyphs.MyPc, "Hardware, sistema e estado do seu computador, lidos agora."),
        ["perflab"] = ("Desempenho", Glyphs.Flask, "FPS, tempo de quadro e sensores reais, com histórico e comparação antes e depois."),
        ["profiles"] = ("Desempenho", Glyphs.Person, "Perfis por jogo ou uso, com ativação automática do Modo Jogo."),
        ["auto"] = ("Principal", Glyphs.Lightning, "Poucos ajustes seguros, com ponto de restauração antes e conferência depois."),
        ["undo"] = ("Ferramentas", Glyphs.Undo, "Volta o que o app mudou, usando os backups guardados."),
        ["smart"] = ("Otimização", Glyphs.Lightning, "Análise do PC e ajustes recomendados pelo objetivo, com risco e reversão."),
        ["restore"] = ("Ferramentas", Glyphs.Restore2, "Crie e restaure pontos de restauração para proteger o sistema."),
        ["resources"] = ("Ferramentas", Glyphs.Library, "Automação, atalhos, downloads e testes para preparar qualquer PC."),
        ["fixes"] = ("Ferramentas", Glyphs.Repair, "Correções rápidas para problemas comuns do Windows."),
        ["services"] = ("Otimização", Glyphs.Services, "Desligue serviços e tarefas em segundo plano para liberar o sistema."),
        ["apps"] = ("Otimização", Glyphs.Apps, "Ajuste Discord, navegadores e outros aplicativos e remova o que não usa."),
        ["optimization"] = ("Otimização", Glyphs.Sliders, "Ajustes revisados item por item, com backup e reversão."),
        ["startup"] = ("Otimização", Glyphs.Power, "Programas, tarefas e serviços que iniciam com o Windows."),
        ["drivers"] = ("Otimização", Glyphs.Devices, "Drivers oficiais, instalação limpa com DDU e utilitários."),
        ["isos"] = ("Otimização", Glyphs.Disc, "ISO oficial do Windows e as suas imagens."),
        ["tools"] = ("Ferramentas", Glyphs.Settings, "Atalhos e utilitários do dia a dia."),
        ["customize"] = ("Otimização", Glyphs.Personalize, "Barra de tarefas, Explorador, área de trabalho e outras preferências do Windows."),
        ["history"] = ("Ferramentas", Glyphs.History, "Tudo o que foi feito e como desfazer."),
        ["diagnostics"] = ("Ferramentas", Glyphs.Diagnostic, "Uma leitura guiada dos principais componentes do Windows."),
        ["gaming"] = ("Desempenho", Glyphs.Game, "Sessão de jogo, perfis, NVIDIA, configurações dos jogos e Defender."),
        ["network"] = ("Desempenho", Glyphs.Network, "Velocidade, DNS, latência e reparos de conexão."),
        ["library"] = ("Desempenho", Glyphs.Library, "Todos os jogos instalados, de qualquer loja, num só lugar."),
        ["turbo"] = ("Jogos", Glyphs.Speed, "Alivie o segundo plano para jogar e devolva tudo como estava."),
        ["overlay"] = ("Desempenho", Glyphs.Monitor, "FPS, tempo de quadro e uso do hardware por cima do jogo."),
        ["stress"] = ("Desempenho", Glyphs.Lightning, "Teste de estabilidade de CPU e memória com conferência de erros."),
        ["health"] = ("Ferramentas", Glyphs.Health, "Discos, bateria e erros de hardware lidos do Windows."),
        ["devices"] = ("Ferramentas", Glyphs.Devices, "Dispositivos fantasmas, drivers com problema e portas COM."),
        ["settings"] = ("Sistema", Glyphs.Settings, "Aparência, idioma, tutoriais e atualizações."),
        ["bios"] = ("Ferramentas", Glyphs.Chip, "Editor de BIOS pelo SCEWIN e ajustes recomendados."),
        ["biosadvisor"] = ("Ferramentas", Glyphs.Diagnostic, "Análise do hardware e recomendações de BIOS, sem alterar nada automaticamente."),
        ["patchnotes"] = ("Sistema", Glyphs.Document, "Novidades de cada versão."),
        ["about"] = ("Sistema", Glyphs.Info, "Sobre o Qrztweaks."),
    };

    private void UpdatePageHeader(string page)
    {
        PageActions.Children.Clear();
        if (!PageHeaders.TryGetValue(page, out var header)) return;
        PageEyebrow.Tag = null;
        // A linha acima do título é a categoria do trilho em que a página está
        PageEyebrow.Text = CategoryOf(page) is { } category && TopCategories.FirstOrDefault(c => c.Tag == category).Title is { } title ? title : header.Eyebrow;
        PageSubtitle.Text = header.Subtitle;
        // Título e subtítulo entram com um leve deslize (160 ms); sem animação, trocam direto
        if (!AppearanceService.AnimationsEnabled || !IsLoaded) return;
        foreach (var part in new FrameworkElement[] { PageEyebrow, PageTitle, PageSubtitle })
        {
            var slide = new TranslateTransform(0, 4);
            part.RenderTransform = slide;
            part.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(160)));
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = Motion.Ease });
        }
    }

    // ================= Notificações =================
    /// <summary>Notificação discreta no canto inferior direito que some sozinha.</summary>
    private void ShowToast(string title, string message, string tone = "Success") => ShowActionToast(title, message, tone, null, null);

    /// <summary>
    /// Notificação com uma ação opcional (ex.: "Tentar de novo"). Fica na tela enquanto o mouse ou o foco estiver nela, e
    /// Esc a fecha. O tom colore só o ícone; o título diz o que aconteceu.
    /// </summary>
    private void ShowActionToast(string title, string message, string tone, string? actionText, Action? action)
    {
        // Configurações → Notificações: os avisos de sucesso podem ser desligados; erros e alertas aparecem sempre
        if (tone == "Success" && !_configService.Config.SuccessNotifications) return;
        var glyph = tone switch { "Success" => Glyphs.CheckCircle, "Danger" => Glyphs.Error, "Warning" => Glyphs.Warning, _ => Glyphs.Info };
        var dock = new DockPanel();
        var icon = GlyphIcon(glyph, 18, tone == "Info" ? "TextSecondaryBrush" : tone + "Brush");
        icon.Width = 20; icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 1, 12, 0);
        DockPanel.SetDock(icon, Dock.Left); dock.Children.Add(icon);
        var close = QuietIcon(Glyphs.Cancel, "Fechar");
        close.Width = close.Height = 28; close.Margin = new Thickness(8, -5, -6, 0); close.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(close, Dock.Right); dock.Children.Add(close);
        var text = new StackPanel();
        text.Children.Add(Text(Translator.Tr(title), 14, "TextBrush", FontWeights.SemiBold, wrap: true));
        if (!string.IsNullOrWhiteSpace(message))
        {
            var m = Text(Translator.Tr(message), 13, "TextSecondaryBrush", wrap: true);
            m.Margin = new Thickness(0, 2, 0, 0);
            text.Children.Add(m);
        }
        Button? run = null;
        if (action != null && actionText != null)
        {
            run = new Button { Content = Translator.Tr(actionText), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 2) };
            text.Children.Add(run);
        }
        dock.Children.Add(text);

        var toast = new Border { Child = dock, Padding = new Thickness(16, 14, 16, 14), BorderThickness = new Thickness(1), Margin = new Thickness(0, 8, 0, 0) };
        toast.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        toast.SetResourceReference(Border.BackgroundProperty, "CardElevatedBrush");
        toast.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
        var slide = new TranslateTransform();
        toast.RenderTransform = slide;
        ToastHost.Children.Add(toast);
        while (ToastHost.Children.Count > 4) ToastHost.Children.RemoveAt(0);
        NavAnnounce(Translator.Tr(title) + ". " + Translator.Tr(message), tone is "Danger" or "Warning");

        if (AppearanceService.AnimationsEnabled)
        {
            toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop });
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = Motion.Ease, FillBehavior = FillBehavior.Stop });
        }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(tone == "Danger" || run != null ? 8 : 4.5) };
        var closing = false;
        void Dismiss()
        {
            if (closing) return;
            closing = true; timer.Stop();
            if (toast.IsKeyboardFocusWithin) ContentScroll.Focus(); // o foco não some junto com o aviso
            if (!AppearanceService.AnimationsEnabled) { ToastHost.Children.Remove(toast); return; }
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
            fade.Completed += (_, _) => ToastHost.Children.Remove(toast);
            toast.BeginAnimation(OpacityProperty, fade);
        }
        close.Click += (_, _) => Dismiss();
        if (run != null) run.Click += (_, _) => { Dismiss(); action!(); };
        toast.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Dismiss(); e.Handled = true; } };
        var unseen = false;
        timer.Tick += (_, _) =>
        {
            // Na bandeja ou minimizado ninguém leu: ao voltar, o aviso ainda fica ao menos um intervalo inteiro
            if (!IsVisible || WindowState == WindowState.Minimized) { unseen = true; return; }
            if (unseen) { unseen = false; return; }
            if (!toast.IsMouseOver && !toast.IsKeyboardFocusWithin) Dismiss();
        };
        timer.Start();
    }

    // ================= Abas =================
    private WrapPanel? _lastTabs;

    /// <summary>Abas da página: controle segmentado; a ativa fica um degrau acima, com o ícone preenchido no destaque.</summary>
    private Border Tabs(IReadOnlyList<(string Glyph, string Title)> tabs, int selected, Action<int> onSelect)
    {
        var row = new WrapPanel();
        for (var i = 0; i < tabs.Count; i++)
        {
            var index = i; var active = i == selected;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = GlyphIcon(tabs[i].Glyph, 16, active ? "AccentBrush" : "MutedBrush"); icon.Margin = new Thickness(0, 0, 8, 0);
            if (active) icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFillFont");
            content.Children.Add(icon);
            var label = new TextBlock { Text = tabs[i].Title, FontSize = 13, FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, active ? "TextBrush" : "TextSecondaryBrush");
            content.Children.Add(label);
            var button = new Button { Content = content, Height = 32, Padding = new Thickness(12, 0, 14, 0), Margin = new Thickness(0, 0, 2, 0) };
            button.SetResourceReference(StyleProperty, "GhostButton");
            QrzUi.SetCornerRadius(button, new CornerRadius(6));
            if (active) { button.SetResourceReference(BackgroundProperty, "SecondaryFillBrush"); System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Página atual")); }
            System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(tabs[i].Title));
            button.Click += (_, _) =>
            {
                var hadFocus = button.IsKeyboardFocused;
                onSelect(index);
                // A página é refeita com outra barra: o foco segue para a mesma aba
                if (hadFocus && _lastTabs is { } rebuilt && rebuilt != row && rebuilt.Children.Count == tabs.Count && ContentHost.IsAncestorOf(rebuilt))
                    Dispatcher.BeginInvoke(() => { if (rebuilt.IsVisible) rebuilt.Children[index].Focus(); }, System.Windows.Threading.DispatcherPriority.Loaded);
            };
            row.Children.Add(button);
        }
        _lastTabs = row;
        var bar = new Border { Child = row, Padding = new Thickness(4, 4, 2, 4), CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 16) };
        bar.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
        return bar;
    }

    // ================= Busca rápida (Ctrl+K) =================
    /// <summary>Tipo do resultado, que vira o título do grupo na lista.</summary>
    private enum PaletteKind { Page, Feature, Action }
    /// <summary><paramref name="Section"/>: onde fica (categoria do trilho ou página que abre).</summary>
    private sealed record PaletteEntry(string Title, string Section, string Glyph, string Keywords, Action Run, PaletteKind Kind = PaletteKind.Page);
    private List<PaletteEntry>? _palette;
    private int _paletteIndex;
    private List<PaletteEntry> _paletteResults = new();
    private bool _paletteNothing;

    private List<PaletteEntry> PaletteEntries() => _palette ??= new List<PaletteEntry>
    {
        new("Início", "Início", Glyphs.Home, "dashboard inicio home painel saude monitor visao geral command center", () => NavigateTo("dashboard")),
        new("Meu PC", "Início", Glyphs.MyPc, "hardware processador placa de video memoria armazenamento placa mae bios sistema especificacoes", () => NavigateTo("mypc")),
        new("Laboratório de desempenho", "Desempenho", Glyphs.Flask, "fps frametime tempo de quadro benchmark presentmon teste comparar 1% low performance lab", () => NavigateTo("perflab")),
        new("Perfis", "Jogos", Glyphs.Person, "perfil valorant cs2 fortnite streaming importar exportar automatico", () => NavigateTo("profiles")),
        new("Otimizar agora", "Início", Glyphs.Lightning, "otimizar agora um clique automatico rapido optimize now", StartAutoOptimize, PaletteKind.Action),
        new("Desfazer tudo", "Histórico", Glyphs.Undo, "desfazer tudo reverter restaurar voltar undo all", StartUndoAll, PaletteKind.Action),
        new("Otimização inteligente", "Otimizar", Glyphs.Lightning, "inteligente smart optimize recomendacoes objetivo analise perfil gaming notebook programacao", () => NavigateTo("smart")),
        new("Laboratório de otimização", "Laboratório", Glyphs.Diagnostic, "experimento medir ajuste antes depois optimization lab", () => { _perfTab = "lab"; NavigateTo("perflab"); }, PaletteKind.Feature),
        new("Modo compacto", "Desempenho", Glyphs.Pin, "hud segundo monitor janela pequena compacto", OpenCompactMonitor, PaletteKind.Action),
        new("Otimizações", "Otimizar", Glyphs.Sliders, "ajustes perfil", () => NavigateTo("optimization")),
        new("Versão Padrão", "Otimizar", Glyphs.Speed, "otimizar padrao basico", () => _ = PrepareOperationAsync("padrao"), PaletteKind.Action),
        new("Versão Avançada (jogos)", "Otimizar", Glyphs.Game, "gamer latencia fps avancada", () => _ = PrepareOperationAsync("gamer"), PaletteKind.Action),
        new("Remoção de aplicativos e privacidade", "Otimizar", Glyphs.Shield, "debloat remover apps aplicativos telemetria privacidade bloat", () => _ = PrepareOperationAsync("debloat"), PaletteKind.Action),
        new("Limpeza rápida", "Otimizar", Glyphs.Broom, "limpar temporarios cache lixo", () => _ = PrepareOperationAsync("quickclean"), PaletteKind.Action),
        new("Diagnóstico do PC", "Ferramentas", Glyphs.Diagnostic, "analisar analise saude dpc temperatura", () => _ = PrepareOperationAsync("analisar"), PaletteKind.Action),
        new("Inicialização", "Otimizar", Glyphs.Power, "startup autoruns programas servicos tarefas", () => NavigateTo("startup")),
        new("Drivers", "Otimizar", Glyphs.Devices, "driver nvidia amd intel chipset", () => NavigateTo("drivers")),
        new("Instalação limpa de driver (DDU)", "Drivers", Glyphs.Refresh, "ddu display driver uninstaller limpa reinstalar", () => NavigateTo("drivers"), PaletteKind.Feature),
        new("Utilitários", "Ferramentas", Glyphs.Settings, "ferramentas utilitarios atalhos all black barra", () => NavigateTo("tools")),
        new("DiskLens · Analisador de armazenamento", "Ferramentas", Glyphs.Drive, "disklens disco espaco armazenamento arquivos pastas gigantes duplicados limpeza mapa", OpenDiskLens, PaletteKind.Action),
        new("Modo de energia para notebooks", "Ferramentas", Glyphs.Battery, "energia bateria notebook automatico economia desempenho brilho wallpaper transparente", OpenNotebookEnergy, PaletteKind.Action),
        new("Personalizar Windows", "Otimizar", Glyphs.Personalize, "barra de tarefas esquerda relogio segundos extensoes ocultos menu contexto classico num lock area de trabalho icones mouse aceleracao teclas aderencia finalizar tarefa", () => NavigateTo("customize")),
        new("Histórico", "Início", Glyphs.History, "historico atividade reverter desfazer backup log", () => NavigateTo("history")),
        new("Modo Jogo", "Jogos", Glyphs.Game, "sessao game mode fechar programas pausar servicos ascension", () => OpenGamingTab(0)),
        new("Plano de energia Qrz", "Modo Jogo", Glyphs.Battery, "energia power plan qrz latencia", () => OpenGamingTab(3), PaletteKind.Feature),
        new("Perfis de jogos", "Modo Jogo", Glyphs.Game, "perfil exe gpu prioridade tela cheia", () => OpenGamingTab(1), PaletteKind.Feature),
        new("Configurações dos jogos", "Modo Jogo", Glyphs.Settings, "fortnite apex cs2 rocket league preset competitivo ini", () => OpenGamingTab(1), PaletteKind.Feature),
        new("Perfil NVIDIA", "Modo Jogo", Glyphs.Monitor, "nvidia painel de controle baixa latencia vsync shader cache inspector", () => OpenGamingTab(2), PaletteKind.Feature),
        new("Windows Defender", "Modo Jogo", Glyphs.Shield, "antivirus defender exclusao protecao tempo real", () => OpenGamingTab(3), PaletteKind.Feature),
        new("Biblioteca", "Jogos", Glyphs.Library, "jogos instalados steam epic gog ubisoft jogar launcher library", () => NavigateTo("library")),
        new("Modo Turbo", "Jogos", Glyphs.Speed, "turbo jogo jogos parar segundo plano processos economia ram cpu liberar serviços raio-x boost", () => NavigateTo("turbo")),
        new("Overlay", "Desempenho", Glyphs.Monitor, "fps contador overlay na tela tempo de quadro 1% low hud jogo", () => NavigateTo("overlay")),
        new("Stress test", "Desempenho", Glyphs.Fire, "estresse estabilidade cpu memoria ram overclock undervolt xmp expo whea teste", () => NavigateTo("stress")),
        new("Saúde do hardware", "Ferramentas", Glyphs.Health, "smart disco ssd hd desgaste temperatura bateria whea erros relatorio hardware health", () => NavigateTo("health")),
        new("Relatório do PC", "Ferramentas", Glyphs.Document, "relatorio exportar html suporte hardware report", () => _ = ExportReportAsync(), PaletteKind.Action),
        new("Dispositivos", "Ferramentas", Glyphs.Devices, "dispositivos fantasmas usb remover porta com serial arduino drivers com problema devices", () => NavigateTo("devices")),
        new("Runtimes para jogos", "Modo Jogo", Glyphs.Package, "visual c++ directx net xna redistribuivel dll", () => OpenGamingTab(1), PaletteKind.Feature),
        new("Memória em espera", "Modo Jogo", Glyphs.Memory, "ram standby islc liberar memoria", () => OpenGamingTab(3), PaletteKind.Feature),
        new("Rede", "Desempenho", Glyphs.Network, "internet conexao", () => NavigateTo("network")),
        new("Teste de velocidade", "Rede", Glyphs.Speed, "speedtest ping jitter download upload", () => NavigateTo("network"), PaletteKind.Feature),
        new("Servidor DNS", "Rede", Glyphs.Globe, "dns cloudflare google quad9", () => NavigateTo("network"), PaletteKind.Feature),
        new("Configurações", "Sistema", Glyphs.Settings, "idioma atualizacao perfil aparencia densidade animacoes", () => NavigateTo("settings")),
        new("Código aberto", "Sistema", Glyphs.OpenInNew, "github codigo fonte open source contribuir licenca mit bug sugestao discord", () => NavigateTo("admin")),
        new("Atualizações", "Sistema", Glyphs.CloudDownload, "atualizacao atualizar versao nova update", () => NavigateTo("updates")),
        new("Editor de BIOS", "Ferramentas", Glyphs.Chip, "bios uefi scewin amisce rebar 4g xmp", () => NavigateTo("bios")),
        new("Assistente de BIOS", "Ferramentas", Glyphs.Diagnostic, "bios advisor assistente recomendacoes xmp turbo speed shift pl1 pl2 pbo resizable bar pontuacao benchmark fps", () => NavigateTo("biosadvisor")),
        new("Serviços", "Otimizar", Glyphs.Services, "servicos segundo plano telemetria impressao bluetooth windows update desligar", () => NavigateTo("services")),
        new("Aplicativos", "Otimizar", Glyphs.Apps, "discord navegador chrome edge remover desinstalar programas apps", () => NavigateTo("apps")),
        new("Imagens do Windows", "Otimizar", Glyphs.Disc, "iso windows 11 10 baixar formatar pendrive imagem", () => NavigateTo("isos")),
        new("Central de diagnóstico", "Ferramentas", Glyphs.Diagnostic, "diagnostico problemas componentes erros leitura guiada", () => NavigateTo("diagnostics")),
        new("Pontos de restauração", "Ferramentas", Glyphs.Restore2, "restauracao ponto restaurar sistema voltar backup", () => NavigateTo("restore")),
        new("Correções", "Ferramentas", Glyphs.Repair, "corrigir problema erro audio impressora explorer windows", () => NavigateTo("fixes")),
        new("Recursos", "Ferramentas", Glyphs.Library, "automacao atalhos downloads sfc dism chkdsk runtimes", () => NavigateTo("resources")),
        new("Novidades", "Sistema", Glyphs.Document, "novidades versao changelog patch notes", () => NavigateTo("patchnotes")),
        new("Sobre", "Sistema", Glyphs.Info, "autor contato discord", () => NavigateTo("about")),
    };

    private void OpenGamingTab(int tab) { _gamingTab = tab; NavigateTo("gaming"); }

    private static string Fold(string text)
    {
        var normalized = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalized) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderPalette();
        AnnouncePaletteSoon();
    }

    private System.Windows.Threading.DispatcherTimer? _paletteAnnounce;

    /// <summary>Leitor de telas: diz o resultado ativo quando a pessoa para de digitar, não a cada letra.</summary>
    private void AnnouncePaletteSoon()
    {
        if (_paletteAnnounce is null)
        {
            _paletteAnnounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _paletteAnnounce.Tick += (_, _) =>
            {
                _paletteAnnounce.Stop();
                if (!SearchBox.IsKeyboardFocused || SearchBox.Text.Trim().Length == 0) return;
                if (_paletteNothing) NavAnnounce(Translator.Tr("Nada encontrado."));
                else if (_paletteIndex >= 0 && _paletteIndex < _paletteResults.Count) NavAnnounce(Translator.Tr(_paletteResults[_paletteIndex].Title) + ", " + Translator.Tr(_paletteResults[_paletteIndex].Section));
            };
        }
        _paletteAnnounce.Stop(); _paletteAnnounce.Start();
    }

    private void SearchBox_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        SearchBorder.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        RenderPalette();
    }

    private void SearchBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        SearchBorder.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        // Fecha depois do clique num resultado ser processado
        Dispatcher.BeginInvoke(() => { if (!SearchBox.IsKeyboardFocused) SearchPopup.IsOpen = false; }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { SearchBox.Text = ""; SearchPopup.IsOpen = false; ContentScroll.Focus(); e.Handled = true; }
        else if (e.Key == Key.Down && _paletteResults.Count > 0) { MovePalette((_paletteIndex + 1) % _paletteResults.Count, announce: true); e.Handled = true; }
        else if (e.Key == Key.Up && _paletteResults.Count > 0) { MovePalette((_paletteIndex - 1 + _paletteResults.Count) % _paletteResults.Count, announce: true); e.Handled = true; }
        else if (e.Key == Key.Enter && _paletteResults.Count > 0) { RunPaletteEntry(_paletteResults[_paletteIndex]); e.Handled = true; }
        else if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control && _paletteResults.Count > 0) { ToggleFavorite(_paletteResults[_paletteIndex]); e.Handled = true; }
        else if (e.Key == Key.Tab) SearchPopup.IsOpen = false;
    }

    private void ToggleFavorite(PaletteEntry entry)
    {
        try
        {
            if (!_configService.ToggleFavorite(entry.Title))
                ShowToast("Favoritos", string.Format(Translator.Tr("Até {0} favoritos. Tire um para adicionar outro."), ConfigService.MaxFavorites), "Warning");
        }
        catch (System.IO.IOException ex) { ShowToast("Favoritos", ex.Message, "Warning"); }
        // A função muda de grupo ao virar favorita: a seleção vai junto com ela
        RenderPalette(keepIndex: true);
        if (_paletteResults.IndexOf(entry) is var at and >= 0) MovePalette(at);
        NavAnnounce(Translator.Tr(_configService.IsFavorite(entry.Title) ? "Adicionado aos favoritos" : "Removido dos favoritos"));
        if (_currentPage == "dashboard") _ = ShowDashboardAsync();
    }

    /// <summary>Faixa do Início com as funções favoritas (some quando não há nenhuma).</summary>
    private UIElement? FavoritesRow()
    {
        var entries = _configService.Config.Favorites.Select(t => PaletteEntries().FirstOrDefault(p => p.Title == t)).OfType<PaletteEntry>().ToList();
        if (entries.Count == 0) return null;
        var body = new StackPanel();
        body.Children.Add(HomeBandTitle("Favoritos", false));
        var wrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var entry in entries)
        {
            var button = IconButton(entry.Glyph, entry.Title);
            button.Margin = new Thickness(0, 0, 8, 8);
            button.Click += (_, _) => entry.Run();
            wrap.Children.Add(button);
        }
        body.Children.Add(wrap);
        var hint = Label("Marque mais com a estrela na busca (Ctrl+K).", 12, true);
        hint.Margin = new Thickness(0, 2, 0, 0);
        body.Children.Add(hint);
        return HomeCard(body);
    }

    private void RunPaletteEntry(PaletteEntry entry)
    {
        SearchBox.Text = "";
        SearchPopup.IsOpen = false;
        ContentScroll.Focus();
        entry.Run();
    }

    private sealed record PaletteRow(Border Item, TextBlock Icon, TextBlock Star, Border Key, bool Favorite);
    private readonly List<PaletteRow> _paletteRows = new();
    private Point _palettePointer;

    /// <summary>Quanto a função combina com a busca: 0 começa com o texto, 1 está no nome, 2 nas palavras-chave, 9 não combina.</summary>
    private static int PaletteScore(PaletteEntry entry, string query, string[] words)
    {
        var shown = Fold(Translator.Tr(entry.Title));
        var original = Fold(entry.Title);
        if (shown.StartsWith(query, StringComparison.Ordinal) || original.StartsWith(query, StringComparison.Ordinal)) return 0;
        if (words.All(w => shown.Contains(w) || original.Contains(w))) return 1;
        var all = shown + " " + original + " " + entry.Keywords + " " + Fold(entry.Section) + " " + Fold(Translator.Tr(entry.Section));
        return words.All(all.Contains) ? 2 : 9;
    }

    private static string PaletteGroupTitle(PaletteKind kind) => kind switch { PaletteKind.Action => "Ações", PaletteKind.Feature => "Dentro das páginas", _ => "Páginas" };

    /// <summary>Grupos da lista. Sem texto: favoritos, algumas ações e páginas. Com texto: por tipo, o grupo do melhor resultado primeiro.</summary>
    private List<(string Title, List<PaletteEntry> Items)> PaletteGroups(string query, out bool nothing)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var entries = PaletteEntries();
        var groups = new List<(string, List<PaletteEntry>)>();
        nothing = false;
        if (words.Length == 0)
        {
            var favorites = entries.Where(p => _configService.IsFavorite(p.Title)).ToList();
            var rest = entries.Except(favorites).ToList();
            if (favorites.Count > 0) groups.Add(("Favoritos", favorites));
            groups.Add((PaletteGroupTitle(PaletteKind.Page), rest.Where(p => p.Kind == PaletteKind.Page).Take(Math.Max(3, 6 - favorites.Count)).ToList()));
            groups.Add((PaletteGroupTitle(PaletteKind.Action), rest.Where(p => p.Kind == PaletteKind.Action).Take(3).ToList()));
            return groups;
        }
        var found = entries.Select(p => (Entry: p, Score: PaletteScore(p, query, words))).Where(r => r.Score < 9)
            .OrderBy(r => r.Score).ThenByDescending(r => _configService.IsFavorite(r.Entry.Title)).Take(9).Select(r => r.Entry);
        foreach (var group in found.GroupBy(p => p.Kind)) groups.Add((PaletteGroupTitle(group.Key), group.ToList()));
        if (groups.Count > 0) return groups;
        nothing = true;
        groups.Add(("Sugestões", new[] { "Otimização inteligente", "Modo Jogo", "Correções" }.Select(t => entries.First(p => p.Title == t)).ToList()));
        return groups;
    }

    private void RenderPalette(bool keepIndex = false)
    {
        var groups = PaletteGroups(Fold(SearchBox.Text.Trim()), out var nothing);
        _paletteNothing = nothing;
        _paletteResults = groups.SelectMany(g => g.Items).ToList();
        SearchResults.Children.Clear();
        _paletteRows.Clear();
        if (nothing)
        {
            var none = new StackPanel { Margin = new Thickness(10, 8, 10, 4) };
            none.Children.Add(Text("Nada encontrado.", 14, "TextBrush", FontWeights.SemiBold));
            var hint = Text("Tente outra palavra, como rede, driver ou limpeza, ou abra uma destas.", 13, "MutedBrush", wrap: true);
            hint.Margin = new Thickness(0, 2, 0, 0);
            none.Children.Add(hint);
            SearchResults.Children.Add(none);
        }
        foreach (var (title, items) in groups)
        {
            var head = Text(title, 12, "MutedBrush", FontWeights.Medium);
            head.Margin = new Thickness(10, SearchResults.Children.Count == 0 ? 6 : 12, 10, 4);
            SearchResults.Children.Add(head);
            foreach (var entry in items) SearchResults.Children.Add(PaletteItem(entry, _paletteRows.Count));
        }
        if (SearchHints.Children.Count == 0) FillSearchHints();
        MovePalette(keepIndex ? Math.Clamp(_paletteIndex, 0, _paletteResults.Count - 1) : 0);
        _palettePointer = Mouse.GetPosition(this);
        SearchPopup.PopupAnimation = AppearanceService.AnimationsEnabled ? System.Windows.Controls.Primitives.PopupAnimation.Fade : System.Windows.Controls.Primitives.PopupAnimation.None;
        SearchPopup.IsOpen = SearchBox.IsKeyboardFocused;
    }

    /// <summary>Linha de 40 px: ícone solto, nome, onde fica, estrela e a tecla que abre (as duas últimas só na linha ativa).</summary>
    private Border PaletteItem(PaletteEntry entry, int index)
    {
        var favorite = _configService.IsFavorite(entry.Title);
        var row = new DockPanel();
        var icon = GlyphIcon(entry.Glyph, 18, "TextSecondaryBrush"); icon.Width = 20;
        DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        var key = NavKeycap("Enter"); key.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(key, Dock.Right); row.Children.Add(key);
        var star = GlyphIcon(Glyphs.Star, 16, favorite ? "TextBrush" : "MutedBrush");
        if (favorite) star.SetResourceReference(TextBlock.FontFamilyProperty, "IconFillFont");
        star.Padding = new Thickness(6); star.Margin = new Thickness(6, 0, 0, 0); star.Background = Brushes.Transparent; star.Cursor = Cursors.Hand;
        star.ToolTip = Translator.Tr(favorite ? "Tirar dos favoritos (Ctrl+D)" : "Adicionar aos favoritos (Ctrl+D)");
        star.MouseLeftButtonDown += (_, e) => { e.Handled = true; ToggleFavorite(entry); };
        DockPanel.SetDock(star, Dock.Right); row.Children.Add(star);
        // "Início" dentro de "Início" não informa nada
        if (entry.Section != entry.Title) { var section = Text(entry.Section, 12, "MutedBrush"); section.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(section, Dock.Right); row.Children.Add(section); }
        var title = Text(entry.Title, 14, "TextBrush", FontWeights.Medium);
        title.Margin = new Thickness(12, 0, 12, 0); title.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(title);

        var item = new Border { Child = row, Height = 40, Padding = new Thickness(10, 0, 10, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        item.SetResourceReference(Border.CornerRadiusProperty, "ControlRadius");
        // Só o mouse em movimento escolhe a linha: parado sobre a lista, ele não disputa com as setas do teclado
        item.MouseMove += (_, _) =>
        {
            var at = Mouse.GetPosition(this);
            if (at == _palettePointer) return;
            _palettePointer = at;
            if (_paletteIndex != index) MovePalette(index, scroll: false);
        };
        item.MouseLeftButtonDown += (_, e) => { e.Handled = true; RunPaletteEntry(entry); };
        _paletteRows.Add(new PaletteRow(item, icon, star, key, favorite));
        return item;
    }

    /// <summary>Muda a linha ativa sem remontar a lista.</summary>
    private void MovePalette(int index, bool announce = false, bool scroll = true)
    {
        _paletteIndex = index;
        for (var i = 0; i < _paletteRows.Count; i++)
        {
            var row = _paletteRows[i]; var active = i == index;
            if (active) row.Item.SetResourceReference(Border.BackgroundProperty, "NavSelectedBrush"); else row.Item.Background = Brushes.Transparent;
            row.Icon.SetResourceReference(TextBlock.ForegroundProperty, active ? "AccentBrush" : "TextSecondaryBrush");
            row.Key.Visibility = active ? Visibility.Visible : Visibility.Hidden;
            row.Star.Visibility = active || row.Favorite ? Visibility.Visible : Visibility.Hidden;
        }
        if (index < 0 || index >= _paletteRows.Count) return;
        // No topo, mostra também o título do grupo
        if (scroll && index == 0) (SearchResults.Children[0] as FrameworkElement)?.BringIntoView();
        else if (scroll) _paletteRows[index].Item.BringIntoView();
        if (announce) NavAnnounce(Translator.Tr(_paletteResults[index].Title) + ", " + Translator.Tr(_paletteResults[index].Section));
    }

    private void FillSearchHints()
    {
        foreach (var (keys, does) in new[] { ("\u2191 \u2193", "Navegar"), ("Enter", "Abrir"), ("Ctrl D", "Favoritar"), ("Esc", "Fechar") })
        {
            SearchHints.Children.Add(NavKeycap(keys));
            var text = Text(does, 12, "MutedBrush");
            text.Margin = new Thickness(6, 0, 16, 0); text.VerticalAlignment = VerticalAlignment.Center;
            SearchHints.Children.Add(text);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (HandleTutorialKey(e.Key)) { e.Handled = true; return; }
        // Janela por cima da interface: os atalhos da página ficam parados
        if (UpdateLayer.Visibility == Visibility.Visible || AdvisorLayer.Visibility == Visibility.Visible)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is (Key.K or Key.B)) e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && CloseNavPopup()) { e.Handled = true; return; }
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
    }
}
