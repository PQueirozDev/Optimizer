using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PQueirozOptimizer.Controls;

namespace PQueirozOptimizer;

/// <summary>
/// Tela de abertura. Roda numa thread própria, então continua animada enquanto a thread principal
/// monta a janela, e mostra as etapas reais da inicialização numa régua de traços, a mesma peça das leituras
/// do app. Com as animações ligadas, a régua acende aos poucos e a tela fica pelo menos <see cref="MinimumDuration"/>;
/// com elas desligadas, fecha assim que a janela principal desenha o primeiro quadro.
/// </summary>
public static class StartupSplash
{
    /// <summary>Cores do tema ativo, copiadas como valores: os pincéis do app pertencem à thread principal.</summary>
    public sealed record Palette(Color Background, Color Card, Color Border, Color Text, Color Muted, Color Accent, Color Track, bool Animations);

    /// <summary>Tempo mínimo na tela com as animações ligadas: o suficiente para a sequência de entrada terminar.</summary>
    private static readonly TimeSpan MinimumDuration = TimeSpan.FromMilliseconds(1400);

    // Estado compartilhado entre a thread principal e a da tela de abertura (sempre sob Gate)
    private static readonly object Gate = new();
    private static bool _started, _closeRequested;
    private static Dispatcher? _dispatcher;
    private static string? _pendingStatus;
    private static double _pendingProgress;
    private static readonly TaskCompletionSource Closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Só usados na thread da tela de abertura
    private static Window? _window;
    private static TextBlock? _status;
    private static TickBar? _ruler;
    private static TextBlock? _percent;
    private static double _shownProgress;
    private static readonly Stopwatch Clock = new();

    /// <summary>A tela de abertura foi aberta e ainda não sumiu.</summary>
    public static bool Active { get { lock (Gate) return _started && !Closed.Task.IsCompleted; } }

    public static Palette CurrentPalette()
    {
        var resources = Application.Current.Resources;
        Color C(string key, Color fallback) => resources[key] is SolidColorBrush b ? b.Color with { A = 255 } : fallback;
        return new Palette(C("BackgroundBrush", Color.FromRgb(0x07, 0x08, 0x0B)), C("SurfaceBrush", Color.FromRgb(0x0F, 0x11, 0x16)),
            C("BorderBrush", Color.FromRgb(0x23, 0x26, 0x2E)), C("TextBrush", Colors.White), C("MutedBrush", Color.FromRgb(0x8A, 0x92, 0xA1)),
            C("AccentBrush", Color.FromRgb(0x5F, 0xDD, 0xE5)), C("TrackBrush", Color.FromRgb(0x36, 0x36, 0x36)), Services.AppearanceService.AnimationsEnabled);
    }

    /// <summary>Abre a tela de abertura sem bloquear: ela é montada na própria thread, em paralelo à inicialização.</summary>
    public static void Show(Palette palette, string version, string firstStatus)
    {
        lock (Gate)
        {
            if (_started) return;
            _started = true;
            _pendingStatus = firstStatus;
        }
        var thread = new Thread(() =>
        {
            Services.StartupProfiler.Mark("splash-thread");
            var window = Build(palette, version, firstStatus);
            Services.StartupProfiler.Mark("splash-built");
            lock (Gate)
            {
                // A janela principal ficou pronta antes da tela de abertura: ela nem aparece
                if (_closeRequested) { Closed.TrySetResult(); return; }
                _window = window;
                _dispatcher = Dispatcher.CurrentDispatcher;
            }
            Clock.Start();
            window.Show();
            Services.StartupProfiler.Mark("splash-visible");
            ApplyPending();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Splash" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Etapa atual e quanto já foi feito (0 a 1).</summary>
    public static void Report(string status, double progress)
    {
        Dispatcher? dispatcher;
        lock (Gate) { _pendingStatus = status; _pendingProgress = progress; dispatcher = _dispatcher; }
        dispatcher?.BeginInvoke(ApplyPending);
    }

    private static void ApplyPending()
    {
        string? status; double progress;
        lock (Gate) { status = _pendingStatus; progress = _pendingProgress; }
        if (_window?.Tag is not true) SetRing(progress);
        if (_status is null || status is null || _status.Text == status) return;
        if (_window?.Tag is not true) { _status.Text = status; return; }
        // Troca de etapa com um fade curto: o texto antigo sai, o novo entra
        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
        fadeOut.Completed += (_, _) =>
        {
            _status.Text = status;
            _status.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
        };
        _status.BeginAnimation(UIElement.OpacityProperty, fadeOut);
    }

    /// <summary>
    /// Pede para fechar. Com as animações ligadas, espera completar o tempo mínimo, acende a régua inteira e sai;
    /// <paramref name="immediate"/> pula a espera (quando outra janela, como a ativação, precisa aparecer já).
    /// A tarefa termina quando a tela de abertura sumiu.
    /// </summary>
    public static Task Close(bool immediate = false)
    {
        Dispatcher? dispatcher;
        lock (Gate)
        {
            if (!_started) return Task.CompletedTask;
            if (_closeRequested) return Closed.Task;
            _closeRequested = true;
            dispatcher = _dispatcher;
            _dispatcher = null;
        }
        if (dispatcher is null) return Closed.Task; // ainda montando: a thread vê o pedido e encerra sozinha
        dispatcher.BeginInvoke(() =>
        {
            void Finish()
            {
                _window?.Close();
                Closed.TrySetResult();
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            }
            if (_window is not { } window || window.Tag is not true || immediate) { Finish(); return; }

            var wait = MinimumDuration - Clock.Elapsed;
            var timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                lock (Gate) { _pendingStatus = Services.Translator.Tr("Pronto"); _pendingProgress = 1; }
                ApplyPending();
                PlayExit(window, Finish);
            };
            timer.Start();
        });
        return Closed.Task;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static DoubleAnimation Ease(double? from, double to, double ms, double beginMs = 0, IEasingFunction? easing = null) =>
        new(to, TimeSpan.FromMilliseconds(ms)) { From = from, BeginTime = TimeSpan.FromMilliseconds(beginMs), EasingFunction = easing ?? Motion.Ease };

    // As mesmas fontes de Themes/Tokens.xaml, criadas aqui porque esta thread não lê os recursos do app. O endereço vai em
    // separado: dentro do nome, as vírgulas de "application:,,," seriam lidas como divisão entre famílias
    private static FontFamily AppFont(string names) => new(new Uri("pack://application:,,,/"), "/Qrztweaks;component/Assets/Fonts/#" + names);

    private static Window Build(Palette p, string version, string firstStatus)
    {
        const double width = 480, height = 208;
        var window = new Window
        {
            Width = width, Height = height, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Title = "Qrztweaks", Tag = p.Animations, UseLayoutRounding = true,
        };
        var ui = AppFont("Geist, Segoe UI Variable Text, Segoe UI");
        var mono = AppFont("Geist Mono, Cascadia Mono, Consolas");
        TextBlock Line(string text, double size, Color color, FontFamily font, FontWeight weight) =>
            new() { Text = text, FontSize = size, Foreground = Frozen(color), FontFamily = font, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center };

        // Em cima, a marca e a versão; embaixo, a etapa, quanto falta e a régua de ponta a ponta
        var layers = new Grid { Margin = new Thickness(32, 28, 32, 32) };
        var brand = new DockPanel { VerticalAlignment = VerticalAlignment.Top, LastChildFill = false };
        try
        {
            var image = new BitmapImage();
            image.BeginInit(); image.UriSource = new Uri("pack://application:,,,/Qrztweaks;component/Assets/app.png"); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 96; image.EndInit(); image.Freeze();
            var logo = new Image { Source = image, Width = 36, Height = 36, Margin = new Thickness(0, 0, 14, 0) };
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            brand.Children.Add(logo);
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException) { }
        brand.Children.Add(Line("Qrztweaks", 24, p.Text, ui, FontWeights.SemiBold));
        var versionText = Line("v" + version, 12, p.Muted, mono, FontWeights.Normal);
        DockPanel.SetDock(versionText, Dock.Right); brand.Children.Add(versionText);
        layers.Children.Add(brand);

        var reading = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        _percent = Line("0%", 13, p.Text, mono, FontWeights.Medium);
        DockPanel.SetDock(_percent, Dock.Right); line.Children.Add(_percent);
        _status = Line(firstStatus, 13, p.Muted, ui, FontWeights.Normal);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        line.Children.Add(_status);
        reading.Children.Add(line);
        _ruler = new TickBar { Height = 16, Maximum = 1, Fill = Frozen(p.Accent), Track = Frozen(p.Track) };
        reading.Children.Add(_ruler);
        layers.Children.Add(reading);

        var card = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(12), Background = Frozen(p.Background), BorderBrush = Frozen(p.Border), BorderThickness = new Thickness(1), Child = layers };
        window.Content = card;

        // Sem animações: tudo no lugar; a régua acompanha as etapas sem transição (em ApplyPending)
        if (!p.Animations) return window;

        window.Opacity = 0;
        window.BeginAnimation(UIElement.OpacityProperty, Ease(0, 1, 200));
        foreach (var (part, begin) in new (UIElement, double)[] { (brand, 60), (reading, 140) })
        {
            var slide = new TranslateTransform();
            part.RenderTransform = slide;
            part.Opacity = 0;
            part.BeginAnimation(UIElement.OpacityProperty, Ease(0, 1, 240, begin));
            slide.BeginAnimation(TranslateTransform.YProperty, Ease(8, 0, 280, begin));
        }

        // A régua acende suavemente a cada quadro rumo à etapa atual
        CompositionTarget.Rendering += (_, _) => SetRing(TargetProgress());
        return window;
    }

    /// <summary>
    /// Progresso mostrado na régua: a etapa real informada e, com animações, nunca abaixo do tempo já
    /// passado da sequência (até 90%), para a régua não ficar parada enquanto a interface monta.
    /// </summary>
    private static double TargetProgress()
    {
        double reported;
        lock (Gate) reported = _pendingProgress;
        var byTime = Math.Min(0.9, Clock.Elapsed.TotalMilliseconds / MinimumDuration.TotalMilliseconds * 0.9);
        var target = Math.Max(reported, byTime);
        _shownProgress += (target - _shownProgress) * 0.12; // aproximação suave, sem saltos
        return _shownProgress;
    }

    /// <summary>Progresso de 0 a 1 na régua e no número (o nome vem do anel da versão anterior).</summary>
    private static void SetRing(double progress)
    {
        if (_ruler is null || _percent is null) return;
        var value = Math.Clamp(progress, 0, 1);
        _ruler.Value = value;
        var text = $"{Math.Round(value * 100):0}%";
        if (_percent.Text != text) _percent.Text = text;
    }

    /// <summary>Saída: a régua termina de acender e a tela some.</summary>
    private static void PlayExit(Window window, Action finish)
    {
        var fade = Ease(null, 0, 200, 420);
        fade.Completed += (_, _) => finish();
        window.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
