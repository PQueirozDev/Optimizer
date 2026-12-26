using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Página do overlay: prévia sempre à vista e tudo o que dá para personalizar em abas. Cada mudança vale na hora, na
/// prévia e no overlay aberto. Quem desenha na prévia é o mesmo <see cref="OverlayView"/> da janela sobre o jogo.
/// </summary>
public partial class MainWindow
{
    private int _overlayTab;
    /// <summary>Configuração em edição: null = a padrão; senão, o jogo.</summary>
    private string? _overlayTarget;
    private OverlaySettings _overlayDraft = new();
    private bool _overlayLightStage;
    private DispatcherTimer? _overlayPageTimer, _overlayCommit;
    private Action? _overlayRefreshPreview;

    /// <summary>Números de exemplo da prévia, sempre identificados como exemplo na tela.</summary>
    private static readonly OverlayReading OverlaySample = new(
        new FrameStats(0, "Jogo", 144, 6.9, 118)
        {
            Low1 = 118, Low01 = 83, AverageFps = 139,
            Recent = Enumerable.Range(0, 180).Select(i => i is 62 or 141 ? 21.0 : i % 37 == 0 ? 12.5 : 6.9 + Math.Sin(i / 5.0) * 0.9).ToArray(),
        },
        new HardwareSample(42, 61, 19.5, 32, 97, 0, 0, 18, 4650, 180, 66, 7.4, 12), new DateTime(2026, 1, 1, 21, 45, 0));

    private static TextBlock Raw(TextBlock text) { text.Tag = Translator.SystemDataTag; return text; }

    private void ShowOverlay()
    {
        PageTitle.Text = "Overlay";
        PageBadge.Visibility = Visibility.Collapsed;
        FlushOverlayDraft();
        _overlayPageTimer?.Stop();
        var document = OverlayController.Document;
        if (_overlayTarget is not null && !document.Games.ContainsKey(_overlayTarget)) _overlayTarget = null;
        _overlayDraft = document.For(_overlayTarget).Clone();

        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        root.Children.Add(OverlayStageCard());
        root.Children.Add(Tabs(new[]
        {
            (Glyphs.Rocket2, L("Modelos", "Presets")), (Glyphs.Sliders, L("Métricas", "Metrics")), (Glyphs.Palette, L("Aparência", "Look")),
            (Glyphs.Monitor, L("Posição", "Position")), (Glyphs.Game, L("Por jogo", "Per game")), (Glyphs.AreaChart, L("Partidas", "Matches")),
        }, _overlayTab, tab => { _overlayTab = tab; KeepScroll(ShowOverlay); }));
        root.Children.Add(_overlayTab switch
        {
            1 => OverlayMetricsCard(), 2 => OverlayLookCard(), 3 => OverlayPositionCard(), 4 => OverlayGamesCard(), 5 => OverlayMatchesCard(), _ => OverlayPresetsCard(),
        });

        // Ligar pelo atalho, trocar de jogo ou arrastar o overlay aparece aqui sem recarregar a página
        void OnChanged() => Dispatcher.BeginInvoke(() => { if (_currentPage == "overlay" && root.IsLoaded) KeepScroll(ShowOverlay); });
        OverlayController.Changed += OnChanged;
        root.Unloaded += (_, _) => { OverlayController.Changed -= OnChanged; FlushOverlayDraft(); };
    }

    // ================= Edição =================
    /// <summary>Aplica uma mudança: a prévia muda agora; a gravação espera 300 ms para um controle deslizante não gravar dezenas de vezes.</summary>
    private void EditOverlay(Action<OverlaySettings> change, bool rebuild = false)
    {
        change(_overlayDraft);
        _overlayDraft.Sanitize();
        if (rebuild)
        {
            _overlayCommit ??= NewCommitTimer();
            _overlayCommit.Start();
            KeepScroll(ShowOverlay);
            return;
        }
        _overlayRefreshPreview?.Invoke();
        _overlayCommit ??= NewCommitTimer();
        _overlayCommit.Stop(); _overlayCommit.Start();
    }

    private DispatcherTimer NewCommitTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => FlushOverlayDraft();
        return timer;
    }

    private void FlushOverlayDraft()
    {
        if (_overlayCommit is not { IsEnabled: true }) return;
        _overlayCommit.Stop();
        OverlayController.Replace(_overlayTarget, _overlayDraft.Clone());
    }

    // ================= Prévia =================
    private Border OverlayStageCard()
    {
        var on = OverlayController.IsOn;
        var panel = new StackPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        if (on)
        {
            var edit = IconButton(Glyphs.Edit, OverlayController.IsEditing ? L("Concluir posição", "Finish positioning") : L("Posicionar na tela", "Position on screen"));
            edit.Margin = new Thickness(0, 0, 8, 0);
            edit.Click += (_, _) => { FlushOverlayDraft(); OverlayController.SetEditing(!OverlayController.IsEditing, _overlayTarget); };
            actions.Children.Add(edit);
        }
        var toggle = IconButton(on ? Glyphs.Stop : Glyphs.Play, on ? L("Desligar overlay", "Turn overlay off") : L("Ligar overlay", "Turn overlay on"), primary: !on);
        toggle.Margin = new Thickness(0);
        toggle.Click += (_, _) => ToggleOverlay();
        actions.Children.Add(toggle);
        panel.Children.Add(CardHeader(Glyphs.Monitor, "", L("Overlay no jogo", "In-game overlay"), actions, titleIsData: false));

        // Palco: representa a tela do jogo. Arrastar aqui também define a posição
        var stage = new Canvas { ClipToBounds = true, Height = 300, Cursor = Cursors.SizeAll };
        var stageFrame = new Border { Child = stage, Margin = new Thickness(0, AppearanceService.Space(14), 0, AppearanceService.Space(10)), BorderThickness = new Thickness(1), Background = StageBrush(_overlayLightStage) };
        stageFrame.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        stageFrame.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        panel.Children.Add(stageFrame);
        OverlayView? view = null;
        Point? grab = null;
        OverlayReading Current() => OverlayController.LastReading is { Frames: not null } live ? live : OverlaySample;
        void Place()
        {
            if (view is null || stage.ActualWidth <= 0) return;
            view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (view.Fit(stage.ActualWidth)) view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var (x, y) = OverlayPlacement.Compute(_overlayDraft, new(0, 0, (int)stage.ActualWidth, (int)stage.ActualHeight), (int)view.DesiredSize.Width, (int)view.DesiredSize.Height);
            Canvas.SetLeft(view, x); Canvas.SetTop(view, y);
        }
        void Rebuild()
        {
            stage.Children.Clear();
            stage.Children.Add(view = new OverlayView(_overlayDraft));
            view.Update(Current());
            Place();
        }
        _overlayRefreshPreview = Rebuild;
        stage.SizeChanged += (_, _) => Place();
        stage.MouseLeftButtonDown += (_, e) => { if (view is null) return; var p = e.GetPosition(view); if (p.X < 0 || p.Y < 0 || p.X > view.ActualWidth || p.Y > view.ActualHeight) return; grab = e.GetPosition(stage) - new Vector(Canvas.GetLeft(view), Canvas.GetTop(view)); stage.CaptureMouse(); };
        stage.MouseMove += (_, e) =>
        {
            if (grab is not { } start || view is null) return;
            var p = e.GetPosition(stage);
            Canvas.SetLeft(view, Math.Clamp(p.X - start.X, 0, Math.Max(0, stage.ActualWidth - view.DesiredSize.Width)));
            Canvas.SetTop(view, Math.Clamp(p.Y - start.Y, 0, Math.Max(0, stage.ActualHeight - view.DesiredSize.Height)));
        };
        stage.MouseLeftButtonUp += (_, _) =>
        {
            if (grab is null || view is null) return;
            grab = null; stage.ReleaseMouseCapture();
            var (x, y) = OverlayPlacement.ToFraction((int)Canvas.GetLeft(view), (int)Canvas.GetTop(view), new(0, 0, (int)stage.ActualWidth, (int)stage.ActualHeight), (int)view.DesiredSize.Width, (int)view.DesiredSize.Height);
            EditOverlay(s => { s.Anchor = "Custom"; s.OffsetX = x; s.OffsetY = y; }, rebuild: _overlayTab == 3);
        };

        var footer = new DockPanel();
        var backdrop = IconButton(_overlayLightStage ? Glyphs.Moon : Glyphs.Sun, _overlayLightStage ? L("Cena escura", "Dark scene") : L("Cena clara", "Light scene"));
        backdrop.Margin = new Thickness(12, 0, 0, 0); backdrop.VerticalAlignment = VerticalAlignment.Top;
        backdrop.Click += (_, _) => { _overlayLightStage = !_overlayLightStage; KeepScroll(ShowOverlay); };
        DockPanel.SetDock(backdrop, Dock.Right); footer.Children.Add(backdrop);
        var status = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0) };
        var dotHost = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var text = Raw(Label("", 12.5, true)); text.Margin = new Thickness(0);
        DockPanel.SetDock(dotHost, Dock.Left);
        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(dotHost); line.Children.Add(text);
        footer.Children.Add(line);
        panel.Children.Add(footer);

        string? shownTone = null;
        void Status()
        {
            var live = OverlayController.LastReading;
            var (tone, message) = !OverlayController.IsOn ? ("Muted", L("Desligado. Os números da prévia são um exemplo.", "Off. The preview numbers are an example."))
                : FrameMonitor.Shared.Error is { } error ? ("Danger", L("O contador de FPS falhou: ", "The FPS counter failed: ") + error)
                : GameOverlayWindow.IsExclusiveFullscreen() ? ("Warning", L("O jogo está em tela cheia exclusiva e cobre qualquer janela. Mude para tela cheia sem bordas para ver o overlay.", "The game is in exclusive fullscreen and covers every window. Switch to borderless fullscreen to see the overlay."))
                : live?.Frames is { } f ? ("Success", L("Ao vivo: ", "Live: ") + f.ProcessName)
                : ("Muted", L("Ligado, aguardando um jogo DirectX 9 a 12. Os números da prévia são um exemplo.", "On, waiting for a DirectX 9 to 12 game. The preview numbers are an example."));
            if (tone != shownTone) { dotHost.Content = StatusDot(tone); shownTone = tone; }
            if (text.Text != message) text.Text = message;
        }
        Rebuild(); Status();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _overlayPageTimer = timer;
        timer.Tick += (_, _) => { Status(); if (grab is null && OverlayController.IsOn && view!.Update(Current())) Place(); };
        timer.Start();
        stage.Unloaded += (_, _) => timer.Stop();

        if (OverlayStore.Default.LastWarning is { } warning) panel.Children.Add(Raw(Label(Tr(warning), 12, true)));
        if (_overlayTarget is not null)
        {
            var editing = Pill(L("Editando só: ", "Editing only: ") + _overlayTarget, "Accent"); ((TextBlock)editing.Child).Tag = Translator.SystemDataTag;
            editing.HorizontalAlignment = HorizontalAlignment.Left; editing.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(editing);
        }
        var card = Surface(panel);
        return card;
    }

    // A cena imita um jogo atrás do overlay (céu e chão): não é cor da interface
    private static Brush StageBrush(bool light)
    {
        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (hex, at) in light ? new[] { ("#BFD9EE", 0.0), ("#E9EEF0", 0.55), ("#B9B49C", 0.56), ("#8F8A70", 1.0) } : new[] { ("#0B1220", 0.0), ("#22314A", 0.55), ("#141A20", 0.56), ("#090C10", 1.0) })
            brush.GradientStops.Add(new GradientStop(C(hex), at));
        brush.Freeze();
        return brush;
    }

    // ================= Modelos =================
    private UIElement OverlayPresetsCard()
    {
        var root = new StackPanel();
        var grid = HomeGrid(230);
        foreach (var (id, title, detail) in OverlayPresets.All)
        {
            var preset = id;
            var look = OverlayPresets.Apply(id, _overlayDraft);
            var stack = new StackPanel();
            var sample = look.Clone(); sample.Scale = Math.Min(1, look.Scale);
            var view = new OverlayView(sample) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            view.Update(OverlaySample);
            // O vertical é alto demais para caber inteiro: cabe na largura e mostra só o começo
            if (look.Layout == "Vertical") view.VerticalAlignment = VerticalAlignment.Top;
            var box = new Border { Height = 130, ClipToBounds = true, Background = StageBrush(_overlayLightStage), Padding = new Thickness(10, 10, 10, look.Layout == "Vertical" ? 0 : 10), Child = look.Layout == "Vertical" ? new StackPanel { Children = { new Viewbox { Child = view, StretchDirection = StretchDirection.DownOnly } } } : new Viewbox { Child = view, StretchDirection = StretchDirection.DownOnly }, Margin = new Thickness(0, 0, 0, 12) };
            box.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
            stack.Children.Add(box);
            var t = Label(title, 14); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0);
            var d = Label(detail, 12, true); d.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(t); stack.Children.Add(d);
            var card = HomeCard(stack);
            MakeClickable(card, () => { _overlayDraft = OverlayPresets.Apply(preset, _overlayDraft); EditOverlay(_ => { }, rebuild: true); }, Tr("Usar o modelo") + " " + Tr(title));
            grid.Children.Add(card);
        }
        root.Children.Add(grid);

        var more = new StackPanel();
        more.Children.Add(CardHeader(Glyphs.Settings, "", L("Atalhos e abertura", "Shortcuts and startup"), null, titleIsData: false));
        more.Children.Add(new Border { Height = AppearanceService.Space(12) });
        var document = OverlayController.Document;
        more.Children.Add(SettingRow(L("Mostrar ou ocultar", "Show or hide"), L("Funciona dentro do jogo. Clique e aperte a combinação; Delete remove.", "Works inside the game. Click and press the combination; Delete removes it."),
            HotkeyBox(document.ToggleHotkey, v => document.ToggleHotkey = v)));
        more.Children.Add(SettingRow(L("Posicionar na tela", "Position on screen"), L("Deixa o overlay arrastável até apertar de novo.", "Makes the overlay draggable until pressed again."),
            HotkeyBox(document.EditHotkey, v => document.EditHotkey = v)));
        if (OverlayController.HotkeyConflicts.Count > 0)
            more.Children.Add(Raw(Label(L("Outro programa já usa: ", "Another program already uses: ") + string.Join(", ", OverlayController.HotkeyConflicts) + L(". Escolha outra combinação.", ". Pick another combination."), 12, true)));
        more.Children.Add(OverlaySwitch(L("Ligar junto com o Qrztweaks", "Turn on with Qrztweaks"), document.StartWithApp, v => { document.StartWithApp = v; OverlayController.Save(); }));
        more.Children.Add(OverlaySwitch(L("Ocultar quando não houver jogo", "Hide when there is no game"), _overlayDraft.HideWithoutGame, v => EditOverlay(s => s.HideWithoutGame = v)));
        var files = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var import = IconButton(Glyphs.Download, L("Importar", "Import")); import.Click += (_, _) => ImportOverlay();
        var export = IconButton(Glyphs.Upload, L("Exportar", "Export")); export.Click += (_, _) => ExportOverlay();
        var reset = IconButton(Glyphs.Undo, L("Voltar ao padrão", "Reset to default"));
        reset.Click += (_, _) => { _overlayDraft = new OverlaySettings().Sanitize(); EditOverlay(_ => { }, rebuild: true); };
        foreach (var b in new[] { import, export, reset }) { b.Margin = new Thickness(0, 0, 8, 8); files.Children.Add(b); }
        more.Children.Add(files);
        root.Children.Add(Surface(more));

        root.Children.Add(Raw(Label(L("Não injeta nada no jogo: lê a contagem de quadros do próprio Windows. Aparece em janela e em tela cheia sem bordas. Alguns jogos com proteção rígida podem esconder qualquer janela por cima, e com geração de quadros (DLSS/FSR) os quadros gerados podem entrar na conta.",
            "Injects nothing into the game: it reads Windows' own frame count. Shows in windowed and borderless fullscreen. Some games with strict protection may hide any window on top, and with frame generation (DLSS/FSR) generated frames may be counted."), 12, true)));
        return root;
    }

    private CheckBox OverlaySwitch(string text, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 2, 0, 8) };
        box.SetResourceReference(StyleProperty, "SwitchCheckBox");
        box.Checked += (_, _) => set(true);
        box.Unchecked += (_, _) => set(false);
        return box;
    }

    private TextBox HotkeyBox(string current, Action<string> set)
    {
        var box = new TextBox { Text = current.Length > 0 ? current : L("Sem atalho", "No shortcut"), IsReadOnly = true, Width = 190, Height = 36, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Cursor = Cursors.Hand };
        box.GotKeyboardFocus += (_, _) => box.Text = L("Aperte as teclas…", "Press the keys…");
        box.LostKeyboardFocus += (_, _) => box.Text = current.Length > 0 ? current : L("Sem atalho", "No shortcut");
        box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) return;
            e.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            string value;
            if (key == Key.Escape) { Keyboard.ClearFocus(); return; }
            if (key is Key.Delete or Key.Back && Keyboard.Modifiers == ModifierKeys.None) value = "";
            else
            {
                var name = key switch { >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(), Key.Prior => "PAGEUP", Key.Next => "PAGEDOWN", _ => key.ToString().ToUpperInvariant() };
                var m = Keyboard.Modifiers;
                if (OverlayHotkey.Parse((m.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (m.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + name) is not { } parsed)
                { ShowToast("Overlay", L("Use Ctrl ou Alt com uma letra, número ou tecla F.", "Use Ctrl or Alt with a letter, number or F key."), "Warning"); return; }
                value = parsed.ToString();
            }
            set(value);
            OverlayController.Save();
            OverlayController.RegisterHotkeys();
            KeepScroll(ShowOverlay);
        };
        return box;
    }

    private void ExportOverlay()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Overlay (*.json)|*.json", FileName = "overlay-" + (_overlayTarget ?? "qrztweaks") + ".json" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, OverlayStore.Export(_overlayDraft)); ShowToast("Overlay", L("Configuração exportada.", "Settings exported."), "Success"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowToast("Overlay", ex.Message, "Danger"); }
    }

    private void ImportOverlay()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Overlay (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > OverlayStore.MaxImportBytes) throw new InvalidDataException("O arquivo é grande demais para ser uma configuração do overlay.");
            _overlayDraft = OverlayStore.Import(File.ReadAllText(dialog.FileName));
            EditOverlay(_ => { }, rebuild: true);
            ShowToast("Overlay", L("Configuração importada.", "Settings imported."), "Success");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { ShowToast("Overlay", Tr(ex.Message), "Danger"); }
    }

    // ================= Métricas =================
    private UIElement OverlayMetricsCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(CardHeader(Glyphs.Sliders, "", L("O que aparece e em que ordem", "What shows and in which order"), null, titleIsData: false));
        panel.Children.Add(new Border { Height = AppearanceService.Space(10) });
        for (var i = 0; i < _overlayDraft.Metrics.Count; i++)
        {
            var index = i; var item = _overlayDraft.Metrics[i]; var metric = OverlayMetrics.Find(item.Id)!;
            if (i > 0) panel.Children.Add(Hairline());
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            var move = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            void Move(int to) => EditOverlay(s => { var m = s.Metrics[index]; s.Metrics.RemoveAt(index); s.Metrics.Insert(to, m); }, rebuild: true);
            var up = RoundIcon(Glyphs.ChevronUp, "Subir", () => Move(index - 1)); up.IsEnabled = index > 0;
            var down = RoundIcon(Glyphs.ChevronDown, "Descer", () => Move(index + 1)); down.IsEnabled = index < _overlayDraft.Metrics.Count - 1;
            move.Children.Add(up); move.Children.Add(down);
            DockPanel.SetDock(move, Dock.Right); row.Children.Add(move);
            var texts = new StackPanel();
            var name = Label(metric.Title, 13.5); name.FontWeight = FontWeights.SemiBold; name.Margin = new Thickness(0);
            var source = Label(metric.Source, 12, true); source.Margin = new Thickness(0, 1, 0, 0);
            texts.Children.Add(name); texts.Children.Add(source);
            var check = new CheckBox { Content = texts, IsChecked = item.Visible, Margin = new Thickness(0) };
            check.SetResourceReference(StyleProperty, "SwitchCheckBox");
            check.Checked += (_, _) => EditOverlay(s => s.Metrics[index].Visible = true);
            check.Unchecked += (_, _) => EditOverlay(s => s.Metrics[index].Visible = false);
            row.Children.Add(check);
            panel.Children.Add(row);
        }
        panel.Children.Add(Hairline(8));
        panel.Children.Add(SettingRow(L("Atualização", "Refresh"), L("Mais lento gasta menos e é mais fácil de ler.", "Slower costs less and is easier to read."),
            Segmented(new[] { "0,25 s", "0,5 s", "1 s", "2 s" }, Array.IndexOf(OverlaySettings.Intervals, _overlayDraft.IntervalMs), i => EditOverlay(s => s.IntervalMs = OverlaySettings.Intervals[i], rebuild: true))));
        panel.Children.Add(SettingRow(L("Janela da média e dos lows", "Window for average and lows"), L("Quantos segundos de quadros entram na conta.", "How many seconds of frames are counted."),
            Segmented(new[] { "10 s", "30 s", "60 s" }, Array.IndexOf(OverlaySettings.LowWindows, _overlayDraft.LowWindowSeconds), i => EditOverlay(s => s.LowWindowSeconds = OverlaySettings.LowWindows[i], rebuild: true))));
        panel.Children.Add(Raw(Label(L("Sem leitura, a métrica mostra “—”. Temperatura da CPU não aparece porque o Windows não a informa sem um driver de terceiros.", "Without a reading, the metric shows “—”. CPU temperature isn't listed because Windows doesn't report it without a third-party driver."), 12, true)));
        return Surface(panel);
    }

    // ================= Aparência =================
    private UIElement OverlayLookCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(CardHeader(Glyphs.Palette, "", L("Formato, texto e cores", "Shape, text and colors"), null, titleIsData: false));
        panel.Children.Add(new Border { Height = AppearanceService.Space(12) });
        panel.Children.Add(SettingRow(L("Formato", "Layout"), L("Compacto destaca o FPS; Horizontal vira uma barra fina.", "Compact highlights FPS; Horizontal becomes a thin bar."),
            Segmented(new[] { L("Compacto", "Compact"), "Vertical", "Horizontal" }, Array.IndexOf(OverlaySettings.Layouts, _overlayDraft.Layout), i => EditOverlay(s => s.Layout = OverlaySettings.Layouts[i], rebuild: true))));
        panel.Children.Add(OverlaySlider(L("Tamanho", "Size"), 60, 300, 5, _overlayDraft.Scale * 100, "%", v => EditOverlay(s => s.Scale = v / 100)));
        var font = new ComboBox { Width = 230, ItemsSource = OverlaySettings.Fonts, SelectedItem = _overlayDraft.Font, Tag = Translator.SystemDataTag };
        font.SelectionChanged += (_, _) => { if (font.SelectedItem is string name) EditOverlay(s => s.Font = name); };
        panel.Children.Add(SettingRow(L("Fonte", "Font"), L("As de largura fixa não balançam quando o número muda.", "Fixed-width fonts don't shift when the number changes."), font));
        panel.Children.Add(SettingRow(L("Peso", "Weight"), L("Dos números.", "Of the numbers."),
            Segmented(new[] { "Normal", L("Médio", "Medium"), L("Negrito", "Bold") }, Array.IndexOf(OverlaySettings.Weights, _overlayDraft.Weight), i => EditOverlay(s => s.Weight = OverlaySettings.Weights[i], rebuild: true))));
        panel.Children.Add(OverlaySlider(L("Fundo", "Background"), 0, 100, 5, _overlayDraft.BackgroundOpacity * 100, "%", v => EditOverlay(s => s.BackgroundOpacity = v / 100)));
        panel.Children.Add(OverlaySlider(L("Opacidade do texto", "Text opacity"), 30, 100, 5, _overlayDraft.TextOpacity * 100, "%", v => EditOverlay(s => s.TextOpacity = v / 100)));
        panel.Children.Add(OverlaySlider(L("Cantos", "Corners"), 0, 24, 1, _overlayDraft.CornerRadius, "px", v => EditOverlay(s => s.CornerRadius = (int)v)));
        panel.Children.Add(OverlaySwitch(L("Contorno", "Border"), _overlayDraft.ShowBorder, v => EditOverlay(s => s.ShowBorder = v)));
        panel.Children.Add(OverlaySwitch(L("Sombra no texto (ajuda sem fundo)", "Text shadow (helps without a background)"), _overlayDraft.TextShadow, v => EditOverlay(s => s.TextShadow = v)));
        panel.Children.Add(Hairline(8));

        FrameworkElement Color(string value, Action<OverlaySettings, string> set, params string[] options) =>
            ColorPicker(value, options.Select(o => ((string?)o, o, o)).ToArray(), System.Windows.Media.Colors.White, hex => { if (hex is not null) EditOverlay(s => set(s, hex), rebuild: true); });
        panel.Children.Add(SettingRow(L("Cor dos números", "Number color"), L("Quando não há cor por limite.", "When there is no limit color."), Color(_overlayDraft.TextColor, (s, c) => s.TextColor = c, "#FFFFFF", "#67E8F9", "#FDE047", "#F0ABFC")));
        panel.Children.Add(SettingRow(L("Cor dos rótulos", "Label color"), "FPS, CPU, GPU…", Color(_overlayDraft.LabelColor, (s, c) => s.LabelColor = c, "#B8B8B8", "#FFFFFF", "#7DD3FC", "#FDBA74")));
        panel.Children.Add(TitleRow(L("Cor do fundo", "Background color"), Color(_overlayDraft.BackgroundColor, (s, c) => s.BackgroundColor = c, "#000000", "#0F172A", "#1E1B4B", "#FFFFFF")));
        panel.Children.Add(Hairline(8));
        panel.Children.Add(OverlaySwitch(L("Mudar a cor conforme o valor", "Change color by value"), _overlayDraft.ColorByLimit, v => EditOverlay(s => s.ColorByLimit = v, rebuild: true)));
        if (_overlayDraft.ColorByLimit)
        {
            panel.Children.Add(TitleRow(L("Bom", "Good"), Color(_overlayDraft.GoodColor, (s, c) => s.GoodColor = c, "#4ADE80", "#22D3EE", "#60A5FA", "#FFFFFF")));
            panel.Children.Add(TitleRow(L("Atenção", "Warning"), Color(_overlayDraft.WarnColor, (s, c) => s.WarnColor = c, "#FACC15", "#FB923C", "#FDE68A", "#C4B5FD")));
            panel.Children.Add(TitleRow(L("Ruim", "Bad"), Color(_overlayDraft.BadColor, (s, c) => s.BadColor = c, "#F87171", "#F43F5E", "#E879F9", "#FF6A00")));
            // O limite "atenção" fica sempre abaixo do outro: Sanitize ajusta se o usuário cruzar os dois
            panel.Children.Add(OverlaySlider(L("FPS bom a partir de", "Good FPS from"), 30, 360, 5, _overlayDraft.FpsGood, "FPS", v => EditOverlay(s => s.FpsGood = (int)v)));
            panel.Children.Add(OverlaySlider(L("FPS ruim abaixo de", "Bad FPS below"), 10, 240, 5, _overlayDraft.FpsWarn, "FPS", v => EditOverlay(s => s.FpsWarn = (int)v)));
            panel.Children.Add(OverlaySlider(L("CPU, RAM e VRAM altas a partir de", "High CPU, RAM and VRAM from"), 50, 99, 1, _overlayDraft.UsageWarn, "%", v => EditOverlay(s => s.UsageWarn = (int)v)));
            panel.Children.Add(OverlaySlider(L("CPU, RAM e VRAM críticas a partir de", "Critical CPU, RAM and VRAM from"), 51, 100, 1, _overlayDraft.UsageBad, "%", v => EditOverlay(s => s.UsageBad = (int)v)));
            panel.Children.Add(OverlaySlider(L("GPU quente a partir de", "GPU hot from"), 50, 100, 1, _overlayDraft.TempWarn, "°C", v => EditOverlay(s => s.TempWarn = (int)v)));
            panel.Children.Add(OverlaySlider(L("GPU muito quente a partir de", "GPU very hot from"), 55, 110, 1, _overlayDraft.TempBad, "°C", v => EditOverlay(s => s.TempBad = (int)v)));
        }
        return Surface(panel);
    }

    private FrameworkElement OverlaySlider(string title, double min, double max, double step, double value, string unit, Action<double> set)
    {
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 4, TickFrequency = step, IsSnapToTickEnabled = true, Value = value, Width = 240, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, Style = SliderStyle };
        System.Windows.Automation.AutomationProperties.SetName(slider, title);
        var number = Raw(new TextBlock { Text = $"{value:0} {unit}", FontSize = 13, MinWidth = 62, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        number.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        slider.ValueChanged += (_, e) => { number.Text = $"{e.NewValue:0} {unit}"; set(e.NewValue); };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(slider); row.Children.Add(number);
        return TitleRow(title, row);
    }

    /// <summary>Linha só com título: sem a segunda linha vazia, o título fica centralizado com o controle.</summary>
    private Grid TitleRow(string title, FrameworkElement control)
    {
        var row = SettingRow(title, "", control);
        ((StackPanel)row.Children[0]).Children[1].Visibility = Visibility.Collapsed;
        return row;
    }

    // Trilho fino com o trecho preenchido no destaque; as cores vêm dos tokens do tema
    private static readonly Style SliderStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
          <Setter Property="Height" Value="28"/>
          <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Slider">
            <Grid Background="Transparent">
              <Border Height="4" CornerRadius="2" VerticalAlignment="Center" Background="{DynamicResource BorderBrush}"/>
              <Track x:Name="PART_Track">
                <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Grid Background="Transparent"><Border Height="4" CornerRadius="2" VerticalAlignment="Center" Background="{DynamicResource AccentBrush}"/></Grid></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                <Track.Thumb><Thumb x:Name="Knob" Focusable="False"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Width="16" Height="16" CornerRadius="8" Background="{DynamicResource TextBrush}" BorderThickness="3" BorderBrush="{DynamicResource AccentBrush}"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              </Track>
              <Border x:Name="Focus" CornerRadius="8" BorderThickness="1" BorderBrush="{DynamicResource AccentBrush}" Margin="-6,0" Visibility="Collapsed" IsHitTestVisible="False"/>
            </Grid>
            <ControlTemplate.Triggers><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Focus" Property="Visibility" Value="Visible"/></Trigger><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.5"/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);

    // ================= Posição =================
    private UIElement OverlayPositionCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(CardHeader(Glyphs.Monitor, "", L("Onde o overlay fica", "Where the overlay sits"), null, titleIsData: false));
        panel.Children.Add(new Border { Height = AppearanceService.Space(12) });
        var pad = new UniformGrid { Rows = 3, Columns = 3, Width = 168, Height = 120 };
        foreach (var anchor in new[] { "TopLeft", "TopCenter", "TopRight", "MiddleLeft", "", "MiddleRight", "BottomLeft", "BottomCenter", "BottomRight" })
        {
            if (anchor.Length == 0) { pad.Children.Add(new Border()); continue; }
            var selected = _overlayDraft.Anchor == anchor;
            var mark = new Border { Width = 18, Height = 10, CornerRadius = new CornerRadius(3) };
            mark.SetResourceReference(Border.BackgroundProperty, selected ? "AccentBrush" : "MutedBrush");
            var button = new Button { Content = mark, Margin = new Thickness(2), Padding = new Thickness(0), ToolTip = AnchorName(anchor) };
            button.SetResourceReference(Button.BackgroundProperty, selected ? "AccentSoftBrush" : "SurfaceSecondaryBrush");
            button.SetResourceReference(Button.BorderBrushProperty, selected ? "AccentBrush" : "SurfaceSecondaryBrush");
            System.Windows.Automation.AutomationProperties.SetName(button, AnchorName(anchor));
            button.Click += (_, _) => EditOverlay(s => s.Anchor = anchor, rebuild: true);
            pad.Children.Add(button);
        }
        panel.Children.Add(SettingRow(L("Lugar na tela", "Place on screen"), _overlayDraft.Anchor == "Custom"
            ? L("Livre: ", "Free: ") + $"{_overlayDraft.OffsetX * 100:0}% × {_overlayDraft.OffsetY * 100:0}%"
            : AnchorName(_overlayDraft.Anchor) + L(". Para uma posição livre, arraste na prévia ou use Posicionar na tela.", ". For a free position, drag in the preview or use Position on screen."), pad));
        if (_overlayDraft.Anchor != "Custom")
        {
            panel.Children.Add(OverlaySlider(L("Distância lateral", "Side margin"), 0, 400, 4, _overlayDraft.MarginX, "px", v => EditOverlay(s => s.MarginX = (int)v)));
            panel.Children.Add(OverlaySlider(L("Distância vertical", "Vertical margin"), 0, 400, 4, _overlayDraft.MarginY, "px", v => EditOverlay(s => s.MarginY = (int)v)));
        }
        var monitors = GameOverlayWindow.Monitors();
        var ids = new[] { "game", "primary" }.Concat(monitors.Select(m => m.Device)).ToList();
        var names = new[] { L("O do jogo", "The game's"), L("O principal", "The main one") }.Concat(monitors.Select((m, i) => $"{i + 1} · {m.Width} × {m.Height}")).ToList();
        if (!ids.Contains(_overlayDraft.Monitor)) { ids.Add(_overlayDraft.Monitor); names.Add(L("Desconectado", "Disconnected")); }
        var monitor = new ComboBox { Width = 230, ItemsSource = names, SelectedIndex = ids.IndexOf(_overlayDraft.Monitor), Tag = Translator.SystemDataTag };
        monitor.SelectionChanged += (_, _) => { if (monitor.SelectedIndex >= 0) EditOverlay(s => s.Monitor = ids[monitor.SelectedIndex]); };
        panel.Children.Add(SettingRow("Monitor", L("“O do jogo” acompanha a janela do jogo.", "“The game's” follows the game window."), monitor));
        panel.Children.Add(OverlaySwitch(L("Proteção OLED: move até 5 px ao longo dos minutos", "OLED protection: moves up to 5 px over the minutes"), _overlayDraft.OledShift, v => EditOverlay(s => s.OledShift = v)));
        return Surface(panel);
    }

    private static string AnchorName(string anchor) => anchor switch
    {
        "TopLeft" => L("Superior esquerdo", "Top left"), "TopCenter" => L("Superior centro", "Top center"), "TopRight" => L("Superior direito", "Top right"),
        "MiddleLeft" => L("Meio esquerdo", "Middle left"), "MiddleRight" => L("Meio direito", "Middle right"),
        "BottomLeft" => L("Inferior esquerdo", "Bottom left"), "BottomCenter" => L("Inferior centro", "Bottom center"), "BottomRight" => L("Inferior direito", "Bottom right"), _ => L("Livre", "Free"),
    };

    // ================= Por jogo =================
    private UIElement OverlayGamesCard()
    {
        var panel = new StackPanel();
        var games = OverlayController.Document.Games;
        panel.Children.Add(CardHeader(Glyphs.Game, "", L("Uma configuração para cada jogo", "One setup for each game"), null, titleIsData: false));
        var intro = Raw(Label(L("Quando o jogo vai para a frente, o overlay troca sozinho para a configuração dele. Os outros jogos usam a padrão.", "When the game comes to the front, the overlay switches to its setup by itself. Other games use the default."), 12.5, true));
        intro.Margin = new Thickness(0, 8, 0, 14); panel.Children.Add(intro);

        void Row(string? key, string name)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var editing = _overlayTarget == key;
            if (key is not null)
            {
                var remove = RoundIcon(Glyphs.Delete, "Remover", () =>
                {
                    FlushOverlayDraft();
                    OverlayController.Document.Games.Remove(key);
                    OverlayController.Save();
                    KeepScroll(ShowOverlay);
                });
                DockPanel.SetDock(remove, Dock.Right); row.Children.Add(remove);
            }
            FrameworkElement right;
            if (editing) right = Pill(L("Em edição", "Editing"));
            else { var edit = IconButton(Glyphs.Edit, L("Editar", "Edit")); edit.Margin = new Thickness(0); edit.Click += (_, _) => { FlushOverlayDraft(); _overlayTarget = key; KeepScroll(ShowOverlay); }; right = edit; }
            DockPanel.SetDock(right, Dock.Right); row.Children.Add(right);
            var text = Raw(Label(name, 13.5)); text.FontWeight = FontWeights.SemiBold; text.Margin = new Thickness(0); text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            panel.Children.Add(row);
        }
        Row(null, L("Padrão (todos os outros jogos)", "Default (every other game)"));
        foreach (var key in games.Keys.OrderBy(k => k)) Row(key, key + ".exe");
        panel.Children.Add(Hairline(8));

        void Add(string name)
        {
            var key = OverlayDocument.GameKey(name);
            if (key.Length == 0 || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { ShowToast("Overlay", L("Escreva o nome do executável, por exemplo cs2.exe.", "Type the executable name, for example cs2.exe."), "Warning"); return; }
            if (!games.ContainsKey(key) && games.Count >= OverlayDocument.MaxGames) return;
            FlushOverlayDraft();
            if (!games.ContainsKey(key)) OverlayController.Replace(key, OverlayController.Document.Default.Clone());
            _overlayTarget = key;
            KeepScroll(ShowOverlay);
        }
        var input = new TextBox { Width = 200, Height = 36, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(input, L("Executável do jogo", "Game executable"));
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(input.Text); };
        var add = IconButton(Glyphs.Add, L("Criar", "Create")); add.Margin = new Thickness(8, 0, 0, 0); add.Click += (_, _) => Add(input.Text);
        var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(input); line.Children.Add(add);
        panel.Children.Add(SettingRow(L("Novo jogo", "New game"), L("Nome do executável, por exemplo cs2.exe. Começa igual à padrão.", "Executable name, for example cs2.exe. Starts as a copy of the default."), line));
        if (OverlayController.LastGame is { } last && !games.ContainsKey(OverlayDocument.GameKey(last)))
        {
            var use = IconButton(Glyphs.Game, L("Criar para ", "Create for ") + last); use.HorizontalAlignment = HorizontalAlignment.Left; use.Margin = new Thickness(0);
            Raw((TextBlock)((StackPanel)use.Content).Children[1]);
            use.Click += (_, _) => Add(last);
            panel.Children.Add(use);
        }
        return Surface(panel);
    }

    // ================= Partidas =================
    private UIElement OverlayMatchesCard()
    {
        var panel = new StackPanel();
        var matches = MatchStore.Default.List();
        FrameworkElement? clear = null;
        if (matches.Count > 0) clear = RoundIcon(Glyphs.Delete, "Apagar partidas", () => { if (Msg("Apagar o resumo de todas as partidas?", "Partidas", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { MatchStore.Default.Clear(); KeepScroll(ShowOverlay); } });
        panel.Children.Add(CardHeader(Glyphs.AreaChart, "", L("Como o jogo rodou de verdade", "How the game really ran"), clear, titleIsData: false));
        var intro = Raw(Label(L("Com o overlay ligado, cada jogo em tela cheia por mais de 2 minutos vira um resumo ao fechar. Fica só neste PC.", "With the overlay on, every fullscreen game played for over 2 minutes becomes a summary when it closes. It stays on this PC."), 12.5, true));
        intro.Margin = new Thickness(0, 8, 0, 8); panel.Children.Add(intro);
        panel.Children.Add(OverlaySwitch(L("Registrar partidas", "Record matches"), OverlayController.Document.RecordMatches, v => { OverlayController.Document.RecordMatches = v; OverlayController.Save(); }));
        foreach (var c in MatchStore.Compare(matches))
        {
            var text = Raw(Label($"{c.Game}: 1% low {c.Low1With:0} {L("com Turbo", "with Turbo")} ({c.With}) · {c.Low1Without:0} {L("sem", "without")} ({c.Without}) · {L("média", "average")} {c.AverageWith:0} / {c.AverageWithout:0} FPS", 13));
            text.FontWeight = FontWeights.SemiBold; text.Margin = new Thickness(0, 4, 0, 4); panel.Children.Add(text);
        }
        if (matches.Count == 0) { panel.Children.Add(EmptyState(Glyphs.AreaChart, L("Nenhuma partida ainda", "No matches yet"), L("Ligue o overlay e jogue: o resumo aparece aqui.", "Turn the overlay on and play: the summary shows up here."))); return Surface(panel); }
        panel.Children.Add(Hairline(8));
        foreach (var m in matches.Reverse().Take(30))
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var numbers = Raw(Label($"{m.AverageFps:0} FPS · 1% {m.Low1Fps:0} · 0,1% {(m.Low01Fps is { } l ? l.ToString("0") : OverlayMetrics.Missing)} · {m.StuttersPerMinute:0.0} {L("engasgos/min", "stutters/min")}", 13));
            numbers.Margin = new Thickness(12, 0, 0, 0); numbers.VerticalAlignment = VerticalAlignment.Center; numbers.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            DockPanel.SetDock(numbers, Dock.Right); row.Children.Add(numbers);
            if (m.Turbo) { var pill = Pill("Turbo", "Success"); pill.Margin = new Thickness(12, 0, 0, 0); DockPanel.SetDock(pill, Dock.Right); row.Children.Add(pill); }
            var texts = new StackPanel();
            var name = Raw(Label(m.Game, 13.5)); name.FontWeight = FontWeights.SemiBold; name.Margin = new Thickness(0);
            var when = Raw(Label($"{m.Start:g} · {m.Seconds / 60:0} min", 12, true)); when.Margin = new Thickness(0);
            texts.Children.Add(name); texts.Children.Add(when); row.Children.Add(texts);
            panel.Children.Add(row);
        }
        panel.Children.Add(Raw(Label(L("Engasgo: quadro com mais que o dobro do tempo da média recente e acima de 25 ms. Mapas e modos diferentes mudam o resultado; compare partidas parecidas.", "Stutter: a frame taking over twice the recent average and above 25 ms. Different maps and modes change the result; compare similar matches."), 12, true)));
        return Surface(panel);
    }

    private void ToggleOverlay()
    {
        FlushOverlayDraft();
        OverlayController.Toggle();
        if (!OverlayController.IsOn) { OperationStatus.Text = L("Overlay desligado.", "Overlay turned off."); return; }
        OperationStatus.Text = FrameMonitor.Shared.Error is { } error ? L("Overlay ligado, mas o contador de FPS falhou: ", "Overlay on, but the FPS counter failed: ") + error : L("Overlay ligado.", "Overlay on.");
        _log.Write("INFO", "Overlay de FPS ligado" + (FrameMonitor.Shared.Error is { } e ? " (erro do ETW: " + e + ")" : ""));
    }

    // ================= Cores do overlay =================
    /// <summary>Amostras de cor prontas e um campo para uma cor própria (#RRGGBB).</summary>
    private FrameworkElement ColorPicker(string? current, (string? Hex, string Name, string Preview)[] choices, Color themeColor, Action<string?> onPick)
    {
        var normalized = ThemeService.ParseColor(current) is { } parsed ? ThemeService.Hex(parsed) : null;
        var isPreset = normalized is null || choices.Any(c => string.Equals(c.Hex, normalized, StringComparison.OrdinalIgnoreCase));
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
        foreach (var (hex, name, preview) in choices)
        {
            var selected = isPreset && string.Equals(hex, normalized, StringComparison.OrdinalIgnoreCase);
            var value = hex;
            var swatch = ColorSwatch(ThemeService.ParseColor(preview) ?? themeColor, name, selected);
            swatch.Click += (_, _) => { if (!selected) onPick(value); };
            swatches.Children.Add(swatch);
        }
        // Cor própria: aparece como amostra extra quando escolhida
        if (!isPreset && ThemeService.ParseColor(normalized) is { } custom)
            swatches.Children.Add(ColorSwatch(custom, Translator.Tr("Personalizada") + " " + normalized, true));

        var input = new TextBox { Width = 92, Text = isPreset ? "" : normalized ?? "", Margin = new Thickness(0, 0, 4, 0), ToolTip = "Código da cor, por exemplo #FF6A00", MaxLength = 7 };
        input.SetResourceReference(FontFamilyProperty, "MonoFont");
        QrzUi.SetHint(input, "#RRGGBB");
        System.Windows.Automation.AutomationProperties.SetName(input, Translator.Tr("Código da cor, por exemplo #FF6A00"));
        var apply = new Button { Content = "Usar", Margin = new Thickness(0) };
        void Submit()
        {
            if (ThemeService.ParseColor(input.Text) is { } color) onPick(ThemeService.Hex(color));
            else ShowToast("Cor personalizada", "Use o formato #RRGGBB, por exemplo #FF6A00.", "Warning");
        }
        apply.Click += (_, _) => Submit();
        input.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Submit(); };
        return new WrapPanel { Children = { swatches, new StackPanel { Orientation = Orientation.Horizontal, Children = { input, apply } } } };
    }

    /// <summary>Amostra redonda de cor, escolhida pelo mouse ou pelo teclado (Tab, setas e Espaço).</summary>
    private static RadioButton ColorSwatch(Color color, string name, bool selected)
    {
        var swatch = new RadioButton { Background = new SolidColorBrush(color), IsChecked = selected, ToolTip = Translator.Tr(name) };
        swatch.SetResourceReference(StyleProperty, "SwatchRadio");
        System.Windows.Automation.AutomationProperties.SetName(swatch, Translator.Tr(name));
        return swatch;
    }
}
