using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Dono do overlay: janela, leituras, configuração por jogo, atalhos globais e resumo das partidas. É do processo inteiro,
/// não da janela principal, que é recriada na troca de idioma. As leituras (quadros, percentis) são feitas fora da thread
/// da interface; só o texto pronto volta para ela.
/// </summary>
public static class OverlayController
{
    private static OverlayDocument? _document;
    private static GameOverlayWindow? _window;
    private static System.Threading.Timer? _timer;
    private static int _reading, _oledTick;
    private static Action<HardwareSample>? _onSample;
    private static volatile HardwareSample? _sample;
    private static readonly MatchRecorder Recorder = new();
    private static int _gameMissing;
    private static long _otherGame;
    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "explorer", "vlc", "obs64", "Discord", "Spotify", "Code", "devenv", "steamwebhelper",
        "ApplicationFrameHost", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "LockApp", "WindowsTerminal", "Photoshop", "blender", "POWERPNT", "mpv", "mpc-hc64", "mpc-be64", "PotPlayerMini64", "Microsoft.Media.Player", "Video.UI", "zen", "librewolf", "thorium", "arc", "Netflix", "Stremio", "stremio-shell-ng", "kodi",
    };

    /// <summary>Ligou, desligou, mudou de jogo ou de posição: a página se atualiza.</summary>
    public static event Action? Changed;
    public static event Action<MatchReport>? MatchEnded;

    public static OverlayDocument Document => _document ??= OverlayStore.Default.Load();
    public static bool IsOn => _window is not null;
    public static bool IsEditing => _window?.Editing == true;
    /// <summary>Último programa visto desenhando quadros em primeiro plano (para criar a configuração dele).</summary>
    public static string? LastGame { get; private set; }
    public static OverlayReading? LastReading { get; private set; }

    public static void Toggle() { if (IsOn) Hide(); else Show(); }

    public static void Show()
    {
        if (IsOn) return;
        var settings = Document.Default;
        _window = new GameOverlayWindow(settings);
        _window.Dragged += (x, y, monitor) =>
        {
            UpdateActive(s =>
            {
                s.Anchor = "Custom"; s.OffsetX = x; s.OffsetY = y;
                // Com monitor fixo, arrastar para outra tela escolhe a outra tela
                if (s.Monitor != "game" && monitor is not null) s.Monitor = monitor;
            });
            Changed?.Invoke(); // a página troca o rascunho dela, senão regravaria a posição antiga
        };
        _window.EditFinished += () => SetEditing(false);
        _window.Closed += (_, _) => { if (_window is not null) Hide(); };
        _onSample = s => _sample = s;
        HardwareMonitorService.Shared.Sampled += _onSample;
        FrameMonitor.Shared.WindowSeconds = settings.LowWindowSeconds;
        FrameMonitor.Shared.Start();
        _window.Show();
        _interval = settings.IntervalMs;
        _timer = new System.Threading.Timer(_ => Tick(), null, 0, settings.IntervalMs);
        Changed?.Invoke();
    }

    public static void Hide()
    {
        if (_window is not { } window) return;
        _window = null;
        _timer?.Dispose(); _timer = null;
        if (_onSample is not null) HardwareMonitorService.Shared.Sampled -= _onSample;
        _onSample = null; _sample = null; LastReading = null;
        FrameMonitor.Shared.Stop();
        lock (Recorder) EndMatch();
        if (PresentationSource.FromVisual(window) is not null) window.Close();
        Changed?.Invoke();
    }

    /// <summary>Jogo cuja configuração está na tela agora; null = a padrão.</summary>
    private static string? _activeKey;

    private static void UpdateActive(Action<OverlaySettings> change) => Update(_activeKey, change);

    /// <summary>Altera a configuração padrão (key null) ou a de um jogo, grava e aplica na hora.</summary>
    public static void Update(string? key, Action<OverlaySettings> change)
    {
        var current = key is not null && Document.Games.TryGetValue(key, out var game) ? game : Document.Default;
        var copy = current.Clone();
        change(copy);
        Replace(key, copy);
    }

    public static void Replace(string? key, OverlaySettings settings)
    {
        settings.Sanitize();
        if (key is null) Document.Default = settings; else Document.Games[key] = settings;
        Save();
    }

    public static bool Save()
    {
        var ok = OverlayStore.Default.Save(Document);
        ApplyNow();
        return ok;
    }

    private static void ApplyNow()
    {
        if (_window is null) return;
        // Sem quadros agora (o próprio Qrztweaks na frente), continua valendo a configuração que estava na tela
        if (!IsEditing && LastReading?.Frames is { } f) _activeKey = OverlayDocument.GameKey(f.ProcessName);
        if (_activeKey is not null && !Document.Games.ContainsKey(_activeKey)) _activeKey = null;
        var settings = Document.For(_activeKey);
        _window.Apply(settings);
        FrameMonitor.Shared.WindowSeconds = settings.LowWindowSeconds;
        _interval = settings.IntervalMs;
        _timer?.Change(0, settings.IntervalMs);
    }

    public static void SetEditing(bool editing) => SetEditing(editing, _activeKey);

    /// <param name="target">Configuração que o arrasto altera: null = a padrão; senão, a do jogo.</param>
    public static void SetEditing(bool editing, string? target)
    {
        if (editing && !IsOn) Show();
        _window?.SetEditing(editing);
        if (editing) { _activeKey = target; ApplyNow(); }
        Changed?.Invoke();
    }

    private static void Tick()
    {
        // Uma leitura por vez: se a máquina estiver ocupada, pula em vez de acumular
        if (Interlocked.Exchange(ref _reading, 1) == 1) return;
        try
        {
            FrameMonitor.Shared.Flush(expectFrames: GameOverlayWindow.ForegroundCoversMonitor());
            var snapshot = FrameMonitor.Shared.GetForegroundSnapshot();
            var message = snapshot is not null ? null
                : FrameMonitor.Shared.Error is { } error ? Translator.Tr("Sem FPS: ") + error : Translator.Tr("aguardando um jogo DirectX");
            var reading = new OverlayReading(snapshot?.Stats, _sample, DateTime.Now, message);
            var fullscreen = snapshot is not null && GameOverlayWindow.ForegroundCoversMonitor();
            Record(snapshot, fullscreen);
            Application.Current?.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () => Render(reading));
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        finally { Volatile.Write(ref _reading, 0); }
    }

    private static void Render(OverlayReading reading)
    {
        if (_window is not { } window) return;
        LastReading = reading;
        if (reading.Frames is { } frames)
        {
            var key = OverlayDocument.GameKey(frames.ProcessName);
            if (LastGame != frames.ProcessName) { LastGame = frames.ProcessName; Changed?.Invoke(); }
            // Durante a edição a configuração não troca sozinha: o arrasto cairia na errada
            if (!window.Editing) _activeKey = Document.Games.ContainsKey(key) ? key : null;
        }
        var settings = _activeKey is not null && Document.Games.TryGetValue(_activeKey, out var game) ? game : Document.Default;
        window.Apply(settings);
        if (FrameMonitor.Shared.WindowSeconds != settings.LowWindowSeconds) FrameMonitor.Shared.WindowSeconds = settings.LowWindowSeconds;
        if (_interval != settings.IntervalMs) { _interval = settings.IntervalMs; _timer?.Change(settings.IntervalMs, settings.IntervalMs); }
        // Proteção OLED: anda 1 px a cada minuto, até 5, e volta
        var step = settings.OledShift ? (_oledTick++ * settings.IntervalMs / 60_000) % 10 : 0;
        window.Render(reading, reading.Frames is not null, step <= 5 ? step : 10 - step);
    }
    private static int _interval;

    // ================= Resumo das partidas =================
    private static void Record(FrameSnapshot? snapshot, bool fullscreen)
    {
        lock (Recorder)
        {
            if (!Document.RecordMatches) { EndMatch(); return; }
            var turbo = TurboService.IsActive;
            if (snapshot is not null && snapshot.Stats.ProcessId == Recorder.ProcessId) { _gameMissing = 0; _otherGame = 0; Recorder.Add(snapshot.PresentTimes, turbo); return; }
            // Alt+Tab não termina a partida: só quando o processo do jogo some
            if (Recorder.Game is not null)
            {
                Recorder.Pause();
                if (IsRunning(Recorder.ProcessId))
                {
                    // Outro programa em tela cheia por alguns segundos: aquele era um vídeo ou um jogo já deixado de lado
                    var other = snapshot is not null && fullscreen && !NotGames.Contains(snapshot.Stats.ProcessName);
                    if (!other) { _otherGame = 0; return; }
                    _otherGame = _otherGame == 0 ? Environment.TickCount64 : _otherGame;
                    if (Environment.TickCount64 - _otherGame < 10_000) return;
                }
                else if (++_gameMissing < 3) return;
                EndMatch();
            }
            if (snapshot is null || !fullscreen || NotGames.Contains(snapshot.Stats.ProcessName)) return;
            _gameMissing = 0; _otherGame = 0;
            Recorder.Begin(snapshot.Stats.ProcessId, snapshot.Stats.ProcessName, DateTime.Now, turbo);
            Recorder.Add(snapshot.PresentTimes, turbo);
        }
    }

    private static void EndMatch()
    {
        if (Recorder.End() is not { } report) return;
        MatchStore.Default.Add(report);
        Application.Current?.Dispatcher.BeginInvoke(() => MatchEnded?.Invoke(report));
    }

    private static bool IsRunning(int pid)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
        catch (Win32Exception) { return true; } // existe, mas é protegido
    }

    // ================= Atalhos globais =================
    private static HwndSource? _hotkeySource;
    private const int WmHotkey = 0x0312, ToggleId = 1, EditId = 2;

    /// <summary>Atalhos que o Windows recusou (outro programa já usa).</summary>
    public static IReadOnlyList<string> HotkeyConflicts { get; private set; } = Array.Empty<string>();

    /// <summary>Chamado uma vez, na abertura do app: registra os atalhos e liga o overlay se o usuário pediu.</summary>
    public static void Attach()
    {
        if (_hotkeySource is not null) return;
        // Janela só de mensagens: os atalhos funcionam com o app na bandeja e sobrevivem à troca de idioma
        _hotkeySource = new HwndSource(new HwndSourceParameters("Qrztweaks-Hotkeys") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });
        _hotkeySource.AddHook(HotkeyHook);
        RegisterHotkeys();
        if (Document.StartWithApp) Show();
    }

    public static void RegisterHotkeys()
    {
        if (_hotkeySource is null) return;
        var conflicts = new List<string>();
        // Solta os dois antes: trocar um atalho pelo do outro não pode esbarrar no registro antigo
        UnregisterHotKey(_hotkeySource.Handle, ToggleId); UnregisterHotKey(_hotkeySource.Handle, EditId);
        foreach (var (id, text) in new[] { (ToggleId, Document.ToggleHotkey), (EditId, Document.EditHotkey) })
        {
            if (OverlayHotkey.Parse(text) is { } key && !RegisterHotKey(_hotkeySource.Handle, id, key.Modifiers, key.VirtualKey)) conflicts.Add(key.ToString());
        }
        HotkeyConflicts = conflicts;
    }

    private static IntPtr HotkeyHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmHotkey) return IntPtr.Zero;
        handled = true;
        if (wParam.ToInt32() == ToggleId) Toggle(); else SetEditing(!IsEditing);
        return IntPtr.Zero;
    }

    /// <summary>Fechamento do app: para a sessão do Windows, grava a partida em andamento e solta os atalhos.</summary>
    public static void Shutdown()
    {
        Hide();
        if (_hotkeySource is null) return;
        UnregisterHotKey(_hotkeySource.Handle, ToggleId); UnregisterHotKey(_hotkeySource.Handle, EditId);
        _hotkeySource.Dispose(); _hotkeySource = null;
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
