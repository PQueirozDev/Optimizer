using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Tutorial guiado: na primeira abertura um tour pela interface e, na primeira visita de algumas páginas, um
/// tutorial curto delas. A janela escurece e só o elemento explicado fica iluminado, com um balão ao lado.
/// </summary>
public partial class MainWindow
{
    /// <summary>Passo do tutorial. <paramref name="Page"/>: página aberta antes do passo (o tour passeia pela interface real).</summary>
    private sealed record TutorialStep(Func<FrameworkElement?> Target, string Title, string Description, string? Page = null);

    private List<TutorialStep>? _tutorialSteps;
    private string? _tutorialId;
    private int _tutorialIndex;
    private Button? _tutorialNext;
    private readonly Dictionary<string, FrameworkElement> _tutorialMarks = new();

    /// <summary>Marca um elemento da página para o tutorial dela encontrar (chamado ao montar a página).</summary>
    private T Mark<T>(T element, string key) where T : FrameworkElement { _tutorialMarks[key] = element; return element; }

    private FrameworkElement? Marked(string key) => _tutorialMarks.TryGetValue(key, out var e) && e.IsVisible ? e : null;

    private bool TutorialDone(string id)
    {
        try { return _configService.IsTutorialCompleted(id); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    private void SaveTutorial(string id, bool done)
    {
        try { _configService.SetTutorialCompleted(id, done); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log.Write("WARN", "Preferências não foram salvas: " + ex.Message); }
    }

    /// <summary>
    /// Tour da primeira abertura. Passeia pelas páginas de verdade (Início, Otimização inteligente, Perfis,
    /// Laboratório, Histórico) só para mostrar: nenhum passo aplica nada nem pede administrador.
    /// </summary>
    private List<TutorialStep> WelcomeTour() => new()
    {
        new(() => null, "Bem-vindo ao Qrztweaks!", "Seu novo centro de controle para personalização, monitoramento e otimização do Windows. Vamos conhecer as ferramentas e aprender a usá-las com segurança. Nada é alterado durante o tutorial.", "dashboard"),
        new(() => Marked("home.hud") ?? Marked("home.primary"), "Painel inicial", "A saúde do PC, o processador, a placa de vídeo, a memória e o disco, com uso ao vivo. O que o Windows não informa aparece como indisponível, nunca estimado.", "dashboard"),
        new(() => TopTabFor("smart"), "Menu lateral", "As páginas ficam aqui, em cinco categorias; clique numa para abrir a lista dela. Em Otimizar estão a Otimização inteligente, os ajustes item por item, serviços, aplicativos, inicialização e drivers.", "dashboard"),
        new(() => Marked("smart.goals"), "Otimização inteligente", "Escolha o objetivo e clique em Analisar: o app só lê o sistema e sugere ajustes. Cada um mostra o risco (Seguro, Moderado ou Arriscado), os efeitos e como desfazer. Nada é aplicado sem você revisar e confirmar.", "smart"),
        new(() => Marked("smart.goals"), "Cuidado com os ajustes avançados", "Itens Moderados e Arriscados podem ter efeito colateral: um recurso do Windows deixa de funcionar ou é preciso reiniciar. Leia o aviso de cada um; na dúvida, deixe desmarcado.", "smart"),
        new(() => Marked("profiles.head"), "Perfis", "Um perfil guarda um objetivo, os ajustes escolhidos e os jogos. Use para aplicar a mesma configuração de novo ou trocar entre o modo competitivo e o uso diário.", "profiles"),
        new(() => Marked("perflab.tabs"), "Monitoramento e FPS", "Grave uma partida para medir FPS médio, 1% low e frametime, e compare antes e depois de um ajuste. Sem dados confiáveis, a comparação avisa em vez de dar um veredito.", "perflab"),
        new(() => Marked("history.backup"), "Desfazer alterações", "Tudo o que o app altera tem backup. Aqui você desfaz um ajuste específico ou restaura tudo de uma vez. Pontos de restauração ficam em Ferramentas.", "history"),
        new(() => SearchHost, "Busca rápida", "Pressione Ctrl+K e digite o que procura para abrir qualquer página ou ação. Ctrl+D marca a função como favorita.", "dashboard"),
        new(() => AvatarButton, "Menu do app", "Configurações, atualizações, novidades e código-fonte ficam neste menu; tema e idioma, nos botões ao lado. O tutorial pode ser refeito em Configurações → Tutoriais.", "dashboard"),
        new(() => null, "Tudo pronto!", "Comece pelo painel inicial ou pela Otimização inteligente. Bom jogo!", "dashboard"),
    };

    /// <summary>Tutoriais das páginas: aparecem na primeira visita, depois que a página foi montada.</summary>
    private List<TutorialStep>? PageTutorial(string page) => page switch
    {
        "resources" => new()
        {
            new(() => Marked("resources.check"), "Verificação do sistema", "Comece aqui! A verificação de corrupção encontra e repara arquivos danificados do Windows (ChkDsk, SFC e DISM)."),
            new(() => Marked("resources.runtimes"), "Instalar runtimes", "Depois, instale o DirectX, o Visual C++ e o .NET que os jogos exigem."),
            new(() => Marked("resources.driver"), "Atualizar o driver de vídeo", "Por fim, reinstale o driver de vídeo do zero com o DDU."),
        },
        "gaming" => new()
        {
            new(() => Marked("gaming.tabs"), "Abas do Modo Jogo", "Modo Jogo para a sessão temporária, Jogos para presets e perfis, NVIDIA para o driver e Sistema para energia e Defender."),
            new(() => Marked("gaming.start"), "Ativar o Modo Jogo", "Escolha o que fechar e pausar e clique aqui antes de jogar. Desative quando terminar: tudo volta como estava."),
        },
        "network" => new()
        {
            new(() => Marked("network.speed"), "Teste de velocidade", "Mede download, upload, ping, jitter e perda de pacotes. Rode antes e depois dos ajustes para comparar."),
            new(() => Marked("network.dns"), "DNS", "Meça e troque o servidor DNS por um mais rápido em um clique."),
            new(() => Marked("network.repair"), "Reparos", "Se a internet der problema, limpe o DNS, sincronize o relógio ou redefina a rede."),
        },
        "services" => new()
        {
            new(() => Marked("services.list"), "Grupos de serviços", "Cada grupo desliga um conjunto de serviços. O estado original é guardado: desmarque para voltar ao que era."),
        },
        "bios" => new()
        {
            new(() => Marked("bios.groups"), "Grupos de BIOS", "Escolha quais grupos o app vai modificar. Cada grupo mostra o valor atual e o novo antes de gravar."),
        },
        _ => null,
    };

    /// <summary>Abre o tutorial da página na primeira visita (o tour inicial tem prioridade).</summary>
    private void MaybeShowPageTutorial(string page)
    {
        if (!IsVisible || _tutorialSteps != null || !TutorialDone("inicio")) return;
        var id = "pagina-" + page;
        if (TutorialDone(id) || PageTutorial(page) is not { } steps) return;
        // Espera a página terminar de entrar (cascata) para os elementos estarem no lugar
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_currentPage == page && _tutorialSteps == null) StartTutorial(id, steps.Where(s => s.Target() != null).ToList());
        };
        timer.Start();
    }

    private void MaybeShowWelcomeTour()
    {
        if (TutorialDone("inicio")) return;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) }; // depois da abertura
        // Fechou o app no meio do tour: continua do passo em que parou
        timer.Tick += (_, _) => { timer.Stop(); StartTutorial("inicio", WelcomeTour(), _configService.WelcomeTourStep); };
        timer.Start();
    }

    private void StartTutorial(string id, List<TutorialStep> steps, int startAt = 0)
    {
        if (steps.Count == 0 || !IsVisible) return;
        // A janela de atualização fica por cima: o tour começa quando ela fechar, se ainda fizer sentido
        if (UpdateLayer.Visibility == Visibility.Visible)
        {
            void Retry(object _, DependencyPropertyChangedEventArgs e)
            {
                if (UpdateLayer.Visibility == Visibility.Visible) return; // só a janela do app foi escondida
                UpdateLayer.IsVisibleChanged -= Retry;
                Dispatcher.BeginInvoke(() => { if (_tutorialSteps == null && (id == "inicio" || id == "pagina-" + _currentPage)) StartTutorial(id, steps, startAt); });
            }
            UpdateLayer.IsVisibleChanged += Retry;
            return;
        }
        _tutorialId = id; _tutorialSteps = steps; _tutorialIndex = Math.Clamp(startAt, 0, steps.Count - 1);
        TutorialLayer.Visibility = Visibility.Visible;
        TutorialLayer.Focusable = true;
        TutorialLayer.Focus();
        // Janela maximizada, redimensionada ou levada a outro monitor (DPI): o destaque é refeito no lugar certo
        TutorialLayer.SizeChanged -= TutorialLayerResized; TutorialLayer.SizeChanged += TutorialLayerResized;
        DpiChanged -= TutorialDpiChanged; DpiChanged += TutorialDpiChanged;
        GoToTutorialStep(animate: true);
    }

    private bool _tutorialNavigating;

    private void TutorialLayerResized(object? sender, SizeChangedEventArgs e) { if (_tutorialSteps != null && !_tutorialNavigating) ShowTutorialStep(); }
    private void TutorialDpiChanged(object? sender, DpiChangedEventArgs e) { if (_tutorialSteps != null && !_tutorialNavigating) ShowTutorialStep(); }

    /// <summary>Abre a página do passo (se for outra) e só então mede o alvo, depois que a página entrou.</summary>
    private void GoToTutorialStep(bool animate = false)
    {
        if (_tutorialSteps is null) return;
        if (_tutorialId == "inicio") SaveWelcomeProgress(_tutorialIndex);
        var page = _tutorialSteps[_tutorialIndex].Page;
        if (page is null || _currentPage == page) { ShowTutorialStep(animate); return; }
        _tutorialNavigating = true;
        try { NavigateTo(page); }
        catch (Exception ex) { _log.Write("WARN", "Tutorial: a página não pôde ser aberta: " + ex.Message); }
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(AppearanceService.AnimationsEnabled ? 450 : 120) };
        wait.Tick += (_, _) => { wait.Stop(); _tutorialNavigating = false; ShowTutorialStep(animate); };
        wait.Start();
    }

    private void SaveWelcomeProgress(int index)
    {
        try { _configService.SetWelcomeTourStep(index); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log.Write("WARN", "Preferências não foram salvas: " + ex.Message); }
    }

    private void EndTutorial(bool completed)
    {
        if (_tutorialId is { } id) SaveTutorial(id, true);
        var wasWelcome = _tutorialId == "inicio";
        if (wasWelcome) SaveWelcomeProgress(0);
        _tutorialSteps = null; _tutorialId = null; _tutorialNavigating = false;
        TutorialLayer.SizeChanged -= TutorialLayerResized;
        DpiChanged -= TutorialDpiChanged;
        void Hide()
        {
            if (_tutorialSteps != null) return; // outro tutorial começou durante a saída
            TutorialLayer.Visibility = Visibility.Collapsed; TutorialLayer.Children.Clear(); TutorialLayer.BeginAnimation(OpacityProperty, null);
        }
        if (AppearanceService.AnimationsEnabled)
        {
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (_, _) => Hide();
            TutorialLayer.BeginAnimation(OpacityProperty, fade);
        }
        else Hide();
        ContentScroll.Focus();
        if (wasWelcome && completed) ShowToast("Tutorial concluído", "Reveja quando quiser em Configurações → Tutoriais.", "Success");
        // O tour pode terminar em outra página: volta ao Início
        if (wasWelcome && _currentPage != "dashboard") NavigateTo("dashboard");
    }

    private void ShowTutorialStep(bool animate = false)
    {
        if (_tutorialSteps is null) return;
        var step = _tutorialSteps[_tutorialIndex];
        FrameworkElement? target;
        // Um alvo que não existe (seção desligada) não pode travar o tour
        try { target = step.Target(); }
        catch (Exception ex) { _log.Write("WARN", "Tutorial: alvo indisponível: " + ex.Message); target = null; }
        // Garante que o alvo esteja visível na barra lateral ou no conteúdo antes de medir
        target?.BringIntoView();
        TutorialLayer.UpdateLayout();
        TutorialLayer.Children.Clear();

        var w = TutorialLayer.ActualWidth; var h = TutorialLayer.ActualHeight;
        Rect? hole = null;
        // O alvo pode ter saído da tela (página trocada ou redesenhada): sem ele, o passo aparece sem destaque
        if (target != null && target.IsVisible && target.ActualWidth > 0 && target.IsDescendantOf(RootGrid))
        {
            // A camada do tutorial fica por cima da página (irmã, não ancestral do alvo)
            var origin = target.TransformToVisual(TutorialLayer).Transform(new Point(0, 0));
            var area = new Rect(origin.X - 6, origin.Y - 6, target.ActualWidth + 12, target.ActualHeight + 12);
            // Alvo maior que a janela ou meio rolado: o contorno fica dentro do que dá para ver
            area.Intersect(new Rect(4, 4, Math.Max(0, w - 8), Math.Max(0, h - 8)));
            if (!area.IsEmpty) hole = area;
        }

        // Máscara escura com um buraco arredondado no alvo (regra par-ímpar)
        var mask = new GeometryGroup { FillRule = FillRule.EvenOdd };
        mask.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h)));
        if (hole is { } r) mask.Children.Add(new RectangleGeometry(r, 8, 8));
        var shade = new System.Windows.Shapes.Path { Data = mask, Fill = Brushes.Black, Opacity = 0.76 };
        shade.MouseLeftButtonDown += (_, e) => e.Handled = true; // o resto da janela fica bloqueado
        TutorialLayer.Children.Add(shade);

        if (hole is { } ring)
        {
            var outline = new Border { Width = ring.Width, Height = ring.Height, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(ring.X, ring.Y, 0, 0), IsHitTestVisible = false };
            outline.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            TutorialLayer.Children.Add(outline);
            // O elemento destacado é só para ver: clicar nele no meio do tour trocaria de página
            var blocker = new Border { Width = ring.Width, Height = ring.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(ring.X, ring.Y, 0, 0), Background = Brushes.Transparent };
            blocker.MouseLeftButtonDown += (_, e) => e.Handled = true;
            TutorialLayer.Children.Add(blocker);
        }

        var card = TutorialCard(step);
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = card.DesiredSize;
        // Em janela pequena o limite de baixo pode passar do de cima: nunca fica negativo
        double ClampX(double value) => Math.Clamp(value, 12, Math.Max(12, w - size.Width - 12));
        double ClampY(double value) => Math.Clamp(value, 12, Math.Max(12, h - size.Height - 12));
        double x, y;
        if (hole is { } t)
        {
            // À direita do alvo; se não couber, embaixo; senão em cima
            if (t.Right + 16 + size.Width < w) { x = t.Right + 16; y = ClampY(t.Y + t.Height / 2 - size.Height / 2); }
            else if (t.Bottom + 16 + size.Height < h) { x = ClampX(t.X); y = t.Bottom + 16; }
            else { x = ClampX(t.X); y = ClampY(t.Y - size.Height - 16); }
        }
        else { x = ClampX((w - size.Width) / 2); y = ClampY((h - size.Height) / 2); }
        card.HorizontalAlignment = HorizontalAlignment.Left; card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = new Thickness(x, y, 0, 0);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(card, true); // perto do topo, a faixa de arrastar engoliria os cliques
        TutorialLayer.Children.Add(card);
        _tutorialNext?.Focus();
        NavAnnounce(Translator.Tr(step.Title) + ". " + Translator.Tr(step.Description), important: true);

        RiseIn(card);
        if (animate && AppearanceService.AnimationsEnabled) TutorialLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    private Border TutorialCard(TutorialStep step)
    {
        var total = _tutorialSteps!.Count;
        var panel = new StackPanel { Width = 340 };
        // Passo atual em traços da régua, com o número ao lado
        if (total > 1)
        {
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var count = Text($"{_tutorialIndex + 1} / {total}", 12, "MutedBrush");
            count.Tag = Translator.SystemDataTag;
            count.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            DockPanel.SetDock(count, Dock.Right); top.Children.Add(count);
            var ticks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < total; i++)
            {
                var tick = new Border { Width = 2, Height = 12, Margin = new Thickness(0, 0, 6, 0) };
                tick.SetResourceReference(Border.BackgroundProperty, i <= _tutorialIndex ? "AccentBrush" : "TrackBrush");
                ticks.Children.Add(tick);
            }
            top.Children.Add(ticks);
            panel.Children.Add(top);
        }
        panel.Children.Add(Text(Translator.Tr(step.Title), 16, "TextBrush", FontWeights.SemiBold, wrap: true));
        var text = Text(Translator.Tr(step.Description), 13, "TextSecondaryBrush", wrap: true);
        text.Margin = new Thickness(0, 6, 0, 20); text.LineHeight = 20;
        panel.Children.Add(text);

        var buttons = new DockPanel();
        var last = _tutorialIndex == total - 1;
        var next = _tutorialNext = new Button { Content = Translator.Tr(last ? "Concluir" : "Próximo") };
        next.SetResourceReference(StyleProperty, "PrimaryButton");
        next.Margin = new Thickness(0);
        next.Click += (_, _) => NextTutorialStep();
        DockPanel.SetDock(next, Dock.Right); buttons.Children.Add(next);
        if (_tutorialIndex > 0)
        {
            var back = new Button { Content = Translator.Tr("Voltar"), Margin = new Thickness(0, 0, 8, 0) };
            back.SetResourceReference(StyleProperty, "GhostButton");
            back.Click += (_, _) => { if (_tutorialNavigating) return; _tutorialIndex--; GoToTutorialStep(); };
            DockPanel.SetDock(back, Dock.Right); buttons.Children.Add(back);
        }
        if (!last)
        {
            var skip = new Button { Content = Translator.Tr("Pular tutorial"), Margin = new Thickness(-12, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            skip.SetResourceReference(StyleProperty, "GhostButton");
            skip.Click += (_, _) => EndTutorial(completed: false);
            buttons.Children.Add(skip);
        }
        panel.Children.Add(buttons);

        var card = new Border { Child = panel, Padding = new Thickness(20), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        card.SetResourceReference(Border.BackgroundProperty, "CardElevatedBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return card;
    }

    private void NextTutorialStep()
    {
        if (_tutorialSteps is null || _tutorialNavigating) return;
        if (_tutorialIndex >= _tutorialSteps.Count - 1) { EndTutorial(completed: true); return; }
        _tutorialIndex++;
        GoToTutorialStep();
    }

    /// <summary>Teclado durante o tutorial: Enter/→ avança, ← volta, Esc pula; Tab e Espaço usam os botões do balão.</summary>
    private bool HandleTutorialKey(Key key)
    {
        // Atualização aberta por cima do tour: as teclas são dela
        if (_tutorialSteps is null || UpdateLayer.Visibility == Visibility.Visible) return false;
        switch (key)
        {
            // Alt+F4 e afins são do Windows; Enter num botão focado (Voltar, Pular) é daquele botão
            case Key.System: case Key.Tab: case Key.Space: return false;
            case Key.Enter when Keyboard.FocusedElement is Button focused && focused != _tutorialNext && TutorialLayer.IsAncestorOf(focused): return false;
            case Key.Enter: case Key.Right: NextTutorialStep(); return true;
            case Key.Left when _tutorialIndex > 0 && !_tutorialNavigating: _tutorialIndex--; GoToTutorialStep(); return true;
            case Key.Escape: EndTutorial(completed: false); return true;
            default: return true; // bloqueia atalhos da janela enquanto o tutorial está aberto
        }
    }

    /// <summary>Configurações → Tutoriais: mostra o tour de novo e libera os tutoriais das páginas.</summary>
    private void ReplayTutorials()
    {
        try { _configService.ResetTutorials(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log.Write("WARN", ex.Message); }
        NavigateTo("dashboard");
        StartTutorial("inicio", WelcomeTour());
    }
}
