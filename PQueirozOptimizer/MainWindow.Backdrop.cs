using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Moldura da janela no Windows: ocultação durante a abertura, área útil ao maximizar e barra escura.</summary>
public partial class MainWindow
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int WmGetMinMaxInfo = 0x0024;
    private const int MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public PointStruct Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    private const int DwmCloak = 13;

    private bool _settingsHooked;

    /// <summary>
    /// Enquanto a tela de abertura toca, a janela principal fica oculta pelo DWM (cloak): ela continua
    /// desenhando normalmente por trás, mas só aparece quando a abertura termina. Também escurece a moldura.
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (StartupSplash.Active) SetCloaked(true);
        // Primeiro momento em que a janela tem handle: no construtor a moldura ainda não pode ser alterada
        ApplyBackdrop();
    }

    private void SetCloaked(bool cloaked)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var value = cloaked ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DwmCloak, ref value, sizeof(int));
    }

    /// <summary>
    /// Maximizada sem a moldura do Windows, a janela pode passar da área útil do monitor (bordas cortadas e a
    /// barra de status atrás da barra de tarefas). Mede quanto passou em cada lado e recua o conteúdo exatamente isso.
    /// </summary>
    private void FitMaximizedToWorkArea()
    {
        if (WindowState != WindowState.Maximized) { MainRootBorder.Padding = new Thickness(0); return; }
        var hwnd = new WindowInteropHelper(this).Handle;
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (hwnd == IntPtr.Zero || monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || !GetWindowRect(hwnd, out var window)) return;
        // Pixels físicos → unidades do WPF (escala do monitor)
        var dpi = VisualTreeHelper.GetDpi(this);
        Thickness Inset(int left, int top, int right, int bottom) => new(
            Math.Max(0, left) / dpi.DpiScaleX, Math.Max(0, top) / dpi.DpiScaleY,
            Math.Max(0, right) / dpi.DpiScaleX, Math.Max(0, bottom) / dpi.DpiScaleY);
        MainRootBorder.Padding = Inset(info.Work.Left - window.Left, info.Work.Top - window.Top, window.Right - info.Work.Right, window.Bottom - info.Work.Bottom);
    }

    /// <summary>Moldura do Windows escura e fundo opaco; chamado quando a janela ganha handle.</summary>
    private void ApplyBackdrop()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        HookSystemSettings(hwnd);
        if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target) target.BackgroundColor = Colors.Black;
        var dark = 1;
        DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref dark, sizeof(int));
    }

    /// <summary>Mantém a janela maximizada dentro da área útil do monitor em que ela está.</summary>
    private void HookSystemSettings(IntPtr hwnd)
    {
        if (_settingsHooked || HwndSource.FromHwnd(hwnd) is not { } source) return;
        _settingsHooked = true;
        // Janela maximizada levada para outro monitor (outra barra de tarefas ou outra escala): mede de novo
        LocationChanged += (_, _) => { if (WindowState == WindowState.Maximized) FitMaximizedToWorkArea(); };
        DpiChanged += (_, _) => FitMaximizedToWorkArea();
        source.AddHook((IntPtr _, int msg, IntPtr _, IntPtr lParam, ref bool _) =>
        {
            if (msg == WmGetMinMaxInfo && lParam != IntPtr.Zero)
            {
                var monitor = MonitorFromWindow(new WindowInteropHelper(this).Handle, MonitorDefaultToNearest);
                if (monitor != IntPtr.Zero)
                {
                    var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                    if (GetMonitorInfo(monitor, ref info))
                    {
                        var data = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                        data.MaxPosition = new PointStruct { X = info.Work.Left - info.Monitor.Left, Y = info.Work.Top - info.Monitor.Top };
                        data.MaxSize = new PointStruct { X = info.Work.Right - info.Work.Left, Y = info.Work.Bottom - info.Work.Top };
                        data.MinTrackSize = new PointStruct
                        {
                            X = Math.Min(data.MinTrackSize.X > 0 ? data.MinTrackSize.X : 760, info.Work.Right - info.Work.Left),
                            Y = Math.Min(data.MinTrackSize.Y > 0 ? data.MinTrackSize.Y : 520, info.Work.Bottom - info.Work.Top)
                        };
                        Marshal.StructureToPtr(data, lParam, false);
                    }
                }
            }
            return IntPtr.Zero;
        });
    }
}
