using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Overlay por cima do jogo: janela transparente, sempre no topo, que não recebe clique nem foco (o mouse passa direto
/// para o jogo). Não injeta nada no processo do jogo; por isso só aparece em tela cheia sem bordas ou em janela.
/// No modo de edição ela passa a receber o mouse, para ser arrastada. Quem lê os dados é o <see cref="OverlayController"/>.
/// </summary>
public sealed class GameOverlayWindow : Window
{
    private OverlaySettings _settings;
    private OverlayView _view;
    private readonly Grid _host = new();
    private readonly Border _editFrame;
    private IntPtr _monitor;
    private (int X, int Y)? _placed;
    private int _oledShift;
    private bool _dragging, _usingFallback;

    /// <summary>O usuário arrastou e soltou: nova posição, como fração do espaço livre do monitor, e o nome do monitor.</summary>
    public event Action<double, double, string?>? Dragged;
    public event Action? EditFinished;
    public bool Editing { get; private set; }

    public GameOverlayWindow(OverlaySettings settings)
    {
        _settings = settings;
        Title = "Qrztweaks · Overlay";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false;
        AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -10000;

        _view = new OverlayView(settings);
        _host.Children.Add(_view);
        var hint = new TextBlock { Text = Translator.Tr("Arraste para posicionar · clique duplo conclui"), FontSize = 12, Foreground = Brushes.White, Margin = new Thickness(10, 5, 10, 5), Tag = Translator.SystemDataTag };
        _editFrame = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6),
            Child = new Border { Child = hint, Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8)), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Stretch },
            Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.SizeAll,
        };
        _host.Children.Add(_editFrame);
        Content = _host;

        Loaded += (_, _) => { SetClickThrough(!Editing); Place(false); };
        SizeChanged += (_, _) => { _placed = null; if (!_dragging) Place(false); };
        MouseLeftButtonDown += OnMouseDown;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Editing) return;
        if (e.ClickCount == 2) { EditFinished?.Invoke(); return; }
        var hwnd = new WindowInteropHelper(this).Handle;
        GetWindowRect(hwnd, out var start);
        _dragging = true;
        try { DragMove(); }
        catch (InvalidOperationException) { } // o botão já foi solto
        finally { _dragging = false; }
        // Só um clique, sem mover: a posição escolhida (um canto, por exemplo) continua
        if (!GetWindowRect(hwnd, out var own) || own.Left == start.Left && own.Top == start.Top) return;
        // Pode ter sido arrastado para outro monitor
        _monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (MonitorArea(_monitor) is not { } area) return;
        var (x, y) = OverlayPlacement.ToFraction(own.Left, own.Top, area, ViewSize(own).Width, ViewSize(own).Height);
        var info = NewInfo();
        Dragged?.Invoke(x, y, GetMonitorInfo(_monitor, ref info) ? info.Device : null);
    }

    /// <summary>Troca aparência e posição sem fechar a janela (nem reiniciar a contagem de quadros).</summary>
    public void Apply(OverlaySettings settings)
    {
        if (ReferenceEquals(settings, _settings)) return;
        _settings = settings;
        _host.Children.Remove(_view);
        _view = new OverlayView(settings);
        _host.Children.Insert(0, _view);
        _placed = null;
        if (settings.Monitor != "game") _monitor = IntPtr.Zero;
        UpdateLayout();
        Place(false);
    }

    public void Render(OverlayReading reading, bool followForeground, int oledShift)
    {
        _view.Update(reading);
        // Sem jogo e com "ocultar" ligado: some, mas continua pronto. Na edição aparece sempre
        var visibility = _settings.HideWithoutGame && reading.Frames is null && !Editing ? Visibility.Hidden : Visibility.Visible;
        if (_view.Visibility != visibility) _view.Visibility = visibility;
        if (_oledShift != oledShift) { _oledShift = oledShift; _placed = null; }
        // A cada leitura volta para o topo e para a tela do jogo: ele pode ter passado na frente ou trocado a resolução
        if (!_dragging) Place(followForeground);
    }

    public void SetEditing(bool editing)
    {
        Editing = editing;
        _editFrame.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        _host.MinHeight = editing ? 60 : 0; _host.MinWidth = editing ? 280 : 0;
        _view.VerticalAlignment = editing ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        _view.HorizontalAlignment = editing ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        _view.Margin = new Thickness(0, 0, 0, editing ? 30 : 0);
        SetClickThrough(!editing);
    }

    /// <summary>Jogo em tela cheia exclusiva (Direct3D): nenhuma janela aparece por cima, só overlays injetados.</summary>
    public static bool IsExclusiveFullscreen() => SHQueryUserNotificationState(out var state) == 0 && state == QunsRunningD3DFullScreen;

    /// <summary>A janela em primeiro plano cobre o monitor inteiro (jogo sem bordas ou exclusivo).</summary>
    public static bool ForegroundCoversMonitor()
    {
        var window = GetForegroundWindow();
        return window != IntPtr.Zero && GetWindowRect(window, out var r) && MonitorArea(MonitorFromWindow(window, MonitorDefaultToPrimary)) is { } area
            && r.Left <= area.Left && r.Top <= area.Top && r.Right >= area.Right && r.Bottom >= area.Bottom;
    }

    /// <summary>Monitores ligados: nome do Windows, tamanho e se é o principal.</summary>
    public static IReadOnlyList<(string Device, int Width, int Height, bool Primary)> Monitors()
    {
        var list = new List<(string, int, int, bool)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = NewInfo();
            if (GetMonitorInfo(monitor, ref info)) list.Add((info.Device, info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top, (info.Flags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static MonitorInfo NewInfo() => new() { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };

    private static OverlayPlacement.Area? MonitorArea(IntPtr monitor)
    {
        var info = NewInfo();
        return GetMonitorInfo(monitor, ref info) ? new(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom) : null;
    }

    private static IntPtr FindMonitor(string device)
    {
        var found = IntPtr.Zero;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = NewInfo();
            if (GetMonitorInfo(monitor, ref info) && (device == "primary" ? (info.Flags & 1) != 0 : info.Device == device)) found = monitor;
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Tamanho do overlay em pixels. Na edição a janela é maior (moldura e dica), e a moldura não conta para a posição.</summary>
    private (int Width, int Height) ViewSize(Rect own)
    {
        if (!Editing) return (own.Right - own.Left, own.Bottom - own.Top);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return ((int)Math.Round(_view.DesiredSize.Width * dpi), (int)Math.Round(Math.Max(1, _view.DesiredSize.Height - 30) * dpi));
    }

    private void Place(bool followForeground)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var own)) return;
        if (_settings.Monitor == "game")
        {
            // Segue o monitor do jogo só enquanto ele desenha quadros: clicar no navegador em outro monitor não leva o overlay
            var foreground = followForeground && !Editing ? GetForegroundWindow() : IntPtr.Zero;
            if (foreground != IntPtr.Zero && GetWindowThreadProcessId(foreground, out var pid) != 0 && pid != Environment.ProcessId)
                _monitor = MonitorFromWindow(foreground, MonitorDefaultToPrimary);
        }
        else if (_monitor == IntPtr.Zero || _usingFallback) { _monitor = FindMonitor(_settings.Monitor); _usingFallback = false; }
        // O monitor escolhido foi desligado: usa o principal e volta para ele quando for religado
        if (_monitor == IntPtr.Zero) { _monitor = FindMonitor("primary"); _usingFallback = true; }
        // Tela cheia sem bordas cobre a barra de tarefas: usa o monitor inteiro. Lido na hora, em pixels
        if (MonitorArea(_monitor) is not { } area) { _monitor = IntPtr.Zero; return; }
        if (_view.Fit(area.Width / VisualTreeHelper.GetDpi(this).DpiScaleX)) { UpdateLayout(); if (!GetWindowRect(hwnd, out own)) return; }
        var (x, y) = OverlayPlacement.Compute(_settings, area, ViewSize(own).Width, ViewSize(own).Height, VisualTreeHelper.GetDpi(this).DpiScaleX, _oledShift);
        var flags = SwpNoSize | SwpNoActivate | SwpShowWindow;
        if (_placed == (x, y) && own.Left == x && own.Top == y) flags |= SwpNoMove;
        _placed = (x, y);
        SetWindowPos(hwnd, HwndTopmost, x, y, 0, 0, flags);
    }

    private void SetClickThrough(bool on)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() | WsExLayered | WsExToolWindow | WsExNoActivate;
        // Transparente ao mouse, sem foco e fora do Alt+Tab; na edição, só deixa de ser transparente ao mouse
        style = on ? style | WsExTransparent : style & ~WsExTransparent;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style));
    }

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x20, WsExLayered = 0x80000, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoActivate = 0x0010, SwpShowWindow = 0x0040, MonitorDefaultToPrimary = 1, MonitorDefaultToNearest = 2;
    private const int QunsRunningD3DFullScreen = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size; public Rect Monitor, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
