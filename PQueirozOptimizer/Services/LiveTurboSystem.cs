using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace PQueirozOptimizer.Services;

/// <summary>Implementação real do Modo Turbo: APIs documentadas do Windows, sem abrir PowerShell nem ferramentas.</summary>
public sealed class LiveTurboSystem : ITurboSystem
{
    private static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), Ultimate = new("e9a42b02-d5df-448d-aa00-03f14749eb61");
    private readonly Dictionary<string, string?> _companies = new(StringComparer.OrdinalIgnoreCase);
    private volatile TurboScene? _lastScene;

    public LiveTurboSystem()
    {
        using var self = Process.GetCurrentProcess();
        OwnPid = self.Id; OwnStartTicks = self.StartTime.ToUniversalTime().Ticks; _session = self.SessionId;
    }

    private readonly int _session;
    public int OwnPid { get; }
    public long OwnStartTicks { get; }
    public DateTime BootTimeUtc => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public TurboScene Scene()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var foreground);
        // Relida a cada análise: um jogo instalado com o app aberto também precisa ser protegido
        return _lastScene = new TurboScene(OwnPid, _session, foreground == 0 || foreground == OwnPid ? null : foreground, Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            GameDirectories(GameLibraryService.Scan()), Engine.ProfileStore.Default.Profiles.SelectMany(p => p.Processes).Where(Engine.ProfileStore.IsGameTrigger).Select(p => Path.GetFileNameWithoutExtension(p)!)
                .Concat(OverlayController.Document.Games.Keys).ToList(), FullscreenProcesses());
    }

    // Uma pasta genérica (raiz do disco, Arquivos de Programas) protegeria o PC inteiro
    internal static List<string> GameDirectories(IEnumerable<LibraryGame> games)
    {
        var generic = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.DesktopDirectory }
            .Select(f => Environment.GetFolderPath(f).TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return games.Select(g => g.InstallDir.Replace('/', '\\').TrimEnd('\\')).Where(d => d.Length > 3 && !generic.Contains(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase) { "wallpaper32", "wallpaper64", "wallpaperservice32", "webwallpaper32", "ui32", "LosslessScaling", "Soundpad", "SoundpadService", "vrserver", "vrmonitor", "vrdashboard", "vrcompositor", "RainWallpaper", "Borderless Gaming" };

    /// <summary>
    /// Processos com uma janela sem moldura do tamanho do monitor, mesmo minimizada: quase sempre um jogo. Quem clica em
    /// "Ligar" está com o Qrztweaks na frente, então a janela em primeiro plano não basta para achar o jogo.
    /// </summary>
    private static IReadOnlyCollection<int> FullscreenProcesses()
    {
        var found = new HashSet<int>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || GetWindow(window, 4) != IntPtr.Zero || DwmGetWindowAttribute(window, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            const long caption = 0x00C00000;
            if ((GetWindowLongPtr(window, -16).ToInt64() & caption) == caption) return true;
            var placement = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetWindowPlacement(window, ref placement) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor)) return true;
            var (r, m) = (placement.Normal, monitor.Monitor);
            if (r.Right - r.Left >= m.Right - m.Left && r.Bottom - r.Top >= m.Bottom - m.Top && GetWindowThreadProcessId(window, out var pid) != 0) found.Add(pid);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Algum jogo da biblioteca ou de um perfil está aberto agora.</summary>
    public bool AnyGameRunning()
    {
        var scene = _lastScene ?? Scene();
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                if (process.SessionId != _session) continue;
                // Utilitários da Steam que ficam sempre abertos: contados como jogo, o Turbo nunca desligaria sozinho
                if (TurboGuard.AntiCheat.Contains(process.ProcessName) || NotGames.Contains(process.ProcessName)) continue;
                if (scene.GameProcesses.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) return true;
                if (PathOf(process.Id) is { } path && scene.GameDirectories.Any(d => TurboGuard.InDirectory(path, d))) return true;
            }
        return false;
    }

    public IReadOnlyList<TurboProcess> Processes()
    {
        var parents = Parents();
        var titles = WindowTitles();
        var audio = AudioSessions.ActiveProcesses();
        var first = CpuTimes();
        var clock = Stopwatch.StartNew();
        Thread.Sleep(900);
        var list = new List<TurboProcess>();
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try
                {
                    var pid = process.Id;
                    long start = 0; double cpu = 0;
                    if (Times(pid) is { } t)
                    {
                        start = t.Start;
                        if (first.TryGetValue(pid, out var before) && before.Start == t.Start) cpu = (t.Cpu - before.Cpu) / (double)TimeSpan.TicksPerMillisecond / clock.Elapsed.TotalMilliseconds / Environment.ProcessorCount * 100;
                    }
                    // Sem hora de criação não dá para garantir que é o mesmo processo depois: entra como protegido
                    var path = start == 0 ? null : PathOf(pid);
                    list.Add(new TurboProcess(pid, parents.GetValueOrDefault(pid), start, process.ProcessName, path, process.SessionId, titles.GetValueOrDefault(pid),
                        process.PrivateMemorySize64 / 1048576d, Math.Clamp(cpu, 0, 100), process.SessionId == _session ? CompanyOf(path) : null, audio.Contains(pid)));
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { } // fechou durante a leitura
            }
        return list;
    }

    private string? CompanyOf(string? path)
    {
        if (path is null) return null;
        if (_companies.TryGetValue(path, out var company)) return company;
        try { var info = FileVersionInfo.GetVersionInfo(path); company = info.CompanyName + " " + info.ProductName; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { company = null; }
        return _companies[path] = company;
    }

    public TurboMeasure Measure()
    {
        GetSystemTimes(out var idle, out var kernel, out var user);
        Thread.Sleep(1500);
        GetSystemTimes(out var idle2, out var kernel2, out var user2);
        double total = kernel2 + user2 - kernel - user;
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref status);
        const double gb = 1073741824d;
        var processes = Process.GetProcesses();
        foreach (var p in processes) p.Dispose();
        return new TurboMeasure((status.TotalPhys - status.AvailPhys) / gb, status.TotalPhys / gb, processes.Length, total <= 0 ? 0 : Math.Clamp((1 - (idle2 - idle) / total) * 100, 0, 100));
    }

    /// <summary>O ajuste "Desligar o Power Throttling" (deste app ou de outro) faz o Windows ignorar o EcoQoS.</summary>
    public bool EcoDisabledBySystem
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling");
            return key?.GetValue("PowerThrottlingOff") is 1;
        }
    }

    // ================= Processos =================
    private const uint QueryLimited = 0x1000, SetInformation = 0x0200, TerminateRight = 0x0001, Synchronize = 0x00100000;
    private const int PowerThrottling = 4;

    /// <summary>Abre o processo e confere a hora de criação no mesmo handle: o número pode ter sido reaproveitado.</summary>
    private static T With<T>(int pid, long start, uint access, T fallback, Func<IntPtr, T> use)
    {
        var handle = OpenProcess(access | QueryLimited, false, pid);
        if (handle == IntPtr.Zero) return fallback;
        try { return GetProcessTimes(handle, out var created, out _, out _, out _) && ToTicks(created) == start ? use(handle) : fallback; }
        finally { CloseHandle(handle); }
    }

    public bool IsAlive(int pid, long startTicks) => With(pid, startTicks, 0, false, h => GetExitCodeProcess(h, out var code) && code == 259);

    public TurboPriority? ReadPriority(int pid, long startTicks) => With<TurboPriority?>(pid, startTicks, SetInformation, null, h =>
    {
        var priority = GetPriorityClass(h);
        if (priority == 0) return null;
        var state = new ThrottlingState { Version = 1 };
        // Sem resposta (Windows antigo): 0/0 é "o sistema decide", o padrão
        return GetProcessInformation(h, PowerThrottling, ref state, Marshal.SizeOf<ThrottlingState>()) ? new(priority, state.ControlMask, state.StateMask) : new(priority, 0, 0);
    });

    public bool SetPriority(int pid, long startTicks, TurboPriority value) => With(pid, startTicks, SetInformation, false, h =>
    {
        if (!SetPriorityClass(h, value.PriorityClass)) return false;
        var state = new ThrottlingState { Version = 1, ControlMask = value.ControlMask, StateMask = value.StateMask & value.ControlMask };
        // Windows sem EcoQoS: a prioridade já foi aplicada e continua valendo
        SetProcessInformation(h, PowerThrottling, ref state, Marshal.SizeOf<ThrottlingState>());
        return true;
    });

    public bool RequestClose(int pid, long startTicks)
    {
        if (!IsAlive(pid, startTicks)) return false;
        var sent = false;
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindow(window, 4) == IntPtr.Zero && GetWindowThreadProcessId(window, out var owner) != 0 && owner == pid) sent |= PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        return sent;
    }

    public bool WaitExit(int pid, long startTicks, int milliseconds) => With(pid, startTicks, Synchronize, true, h => WaitForSingleObject(h, (uint)milliseconds) == 0);
    public bool HasVisibleWindow(int pid) => AnyVisibleWindow(pid);

    /// <summary>Qualquer janela, com ou sem título, com dono ou em outra área de trabalho: pode ser uma pergunta "deseja salvar?".</summary>
    internal static bool AnyVisibleWindow(int pid)
    {
        var found = false;
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindowThreadProcessId(window, out var owner) != 0 && owner == pid) found = true;
            return !found;
        }, IntPtr.Zero);
        return found;
    }
    public bool Terminate(int pid, long startTicks) => With(pid, startTicks, TerminateRight, false, h => TerminateProcess(h, 0));

    public bool Relaunch(string path)
    {
        if (!File.Exists(path)) return false;
        // Pelo Explorer: o programa volta como usuário comum, não como administrador
        using var _ = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + path + "\"") { UseShellExecute = false });
        return true;
    }

    public bool IsPathRunning(string path)
    {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            using (process) if (string.Equals(PathOf(process.Id), path, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // ================= Serviços e energia =================
    public TurboServiceState Service(string name)
    {
        try
        {
            using var service = new ServiceController(name);
            var running = service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
            var dependents = false;
            foreach (var d in service.DependentServices) using (d) dependents |= d.Status != ServiceControllerStatus.Stopped;
            return new(true, running, dependents);
        }
        catch (InvalidOperationException) { return new(false, false, false); }
    }

    public void StopService(string name)
    {
        using var service = new ServiceController(name);
        service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
    }

    public void StartService(string name)
    {
        using var service = new ServiceController(name);
        if (service.Status == ServiceControllerStatus.StopPending) service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
        service.Refresh();
        if (service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending) return;
        try { service.Start(); }
        catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: 1056 or 1058 }) { } // já religou, ou o usuário o desativou
    }

    public Guid? ActivePlan => PowerModeService.GetActivePlan();
    public bool PlanExists(Guid plan) => PowerModeService.GetPlans().Any(p => p.Id == plan);
    public IReadOnlyList<(int Pid, int ParentPid, long StartTicks)> Tree() =>
        Parents().Select(p => (Pid: p.Key, ParentPid: p.Value, StartTicks: Times(p.Key)?.Start ?? 0)).Where(p => p.StartTicks != 0).ToList();
    public string? ProgramOf(int pid) => PathOf(pid);
    public void SetPlan(Guid plan) => PowerModeService.SetActivePlan(plan);

    public (Guid? Target, string? Note) PlanTarget()
    {
        if (GamingService.DetectX3d(GamingService.ProcessorName()) is { DualCcd: true }) return (null, "Seu Ryzen X3D precisa do plano Equilibrado para usar o CCD com cache. O plano não muda.");
        var source = PowerModeService.GetSource();
        if (source.HasBattery && !source.PluggedIn) return (null, "Na bateria o plano de energia não muda. Ligue na tomada para usar.");
        var active = ActivePlan;
        if (active == HighPerformance || active == Ultimate || active == PowerPlanService.QrzGuid) return (null, "Um plano de desempenho já está ativo.");
        if (PowerPlanService.IsQrzInstalled()) return (PowerPlanService.QrzGuid, null);
        return PowerModeService.GetPlans().Any(p => p.Id == HighPerformance) ? (HighPerformance, null) : (null, "Este PC não tem o plano Alto desempenho.");
    }

    // ================= Leituras nativas =================
    private static long ToTicks(long fileTime) => fileTime <= 0 ? 0 : DateTime.FromFileTimeUtc(fileTime).Ticks;

    private static (long Start, long Cpu)? Times(int pid)
    {
        var handle = OpenProcess(QueryLimited, false, pid);
        if (handle == IntPtr.Zero) return null;
        try { return GetProcessTimes(handle, out var created, out _, out var kernel, out var user) ? (ToTicks(created), kernel + user) : null; }
        finally { CloseHandle(handle); }
    }

    private static Dictionary<int, (long Start, long Cpu)> CpuTimes()
    {
        var map = new Dictionary<int, (long, long)>();
        foreach (var process in Process.GetProcesses()) using (process) if (Times(process.Id) is { } t) map[process.Id] = t;
        return map;
    }

    internal static string? PathOf(int pid)
    {
        var handle = OpenProcess(QueryLimited, false, pid);
        if (handle == IntPtr.Zero) return null;
        try { var buffer = new StringBuilder(1024); var size = buffer.Capacity; return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null; }
        finally { CloseHandle(handle); }
    }

    private static Dictionary<int, int> Parents()
    {
        var map = new Dictionary<int, int>();
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) return map;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (var ok = Process32First(snapshot, ref entry); ok; ok = Process32Next(snapshot, ref entry)) map[(int)entry.ProcessId] = (int)entry.ParentProcessId;
        }
        finally { CloseHandle(snapshot); }
        return map;
    }

    /// <summary>Título da janela visível de cada processo (janelas ocultas pelo DWM, como apps da Store suspensos, não contam).</summary>
    private static Dictionary<int, string> WindowTitles()
    {
        var map = new Dictionary<int, string>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || GetWindow(window, 4) != IntPtr.Zero) return true;
            if (DwmGetWindowAttribute(window, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            var text = new StringBuilder(256);
            if (GetWindowText(window, text, text.Capacity) == 0) return true;
            GetWindowThreadProcessId(window, out var pid);
            // Um título com marca de "não salvo" vale mais que o primeiro encontrado
            if (!map.TryGetValue(pid, out var known) || !(known.Contains('*') || known.Contains('●')) && (text.ToString().Contains('*') || text.ToString().Contains('●'))) map[pid] = text.ToString();
            return true;
        }, IntPtr.Zero);
        return map;
    }

    [StructLayout(LayoutKind.Sequential)] private struct ThrottlingState { public uint Version, ControlMask, StateMask; }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId; public IntPtr DefaultHeap; public uint ModuleId, Threads, ParentProcessId; public int BasePriority; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowPlacement { public int Length, Flags, Show, MinX, MinY, MaxX, MaxY; public Rect Normal; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr window, ref WindowPlacement placement);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")] private static extern uint GetPriorityClass(IntPtr process);
    [DllImport("kernel32.dll")] private static extern bool SetPriorityClass(IntPtr process, uint value);
    [DllImport("kernel32.dll")] private static extern bool GetProcessInformation(IntPtr process, int kind, ref ThrottlingState state, int size);
    [DllImport("kernel32.dll")] private static extern bool SetProcessInformation(IntPtr process, int kind, ref ThrottlingState state, int size);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")] private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint relation);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
