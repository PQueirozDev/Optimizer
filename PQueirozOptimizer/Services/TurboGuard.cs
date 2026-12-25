using System.IO;
using System.Text.RegularExpressions;

namespace PQueirozOptimizer.Services;

/// <summary>Um processo visto pela análise. <see cref="Path"/> nulo = o Windows não deixou ler (processo protegido).</summary>
public sealed record TurboProcess(int Pid, int ParentPid, long StartTicks, string Name, string? Path, int SessionId, string? WindowTitle, double PrivateMb, double CpuPercent, string? Company, bool UsingAudio = false);

public enum TurboVerdict
{
    /// <summary>Pode economizar e, se o usuário marcar, fechar.</summary>
    Allowed,
    /// <summary>Pode economizar, mas nunca é fechado pelo app (trabalho que pode não estar salvo).</summary>
    NeverClose,
    /// <summary>Intocável: nem a prioridade muda.</summary>
    Protected,
}

/// <summary>O que o PC está fazendo agora, para decidir o que é intocável.</summary>
public sealed record TurboScene(int OwnPid, int OwnSession, int? ForegroundPid, string WindowsDirectory, IReadOnlyCollection<string> GameDirectories, IReadOnlyCollection<string> GameProcesses, IReadOnlyCollection<int>? Fullscreen = null);

/// <summary>
/// Lista de proteção do Modo Turbo. É código, não configuração: nada no app nem num arquivo editado consegue liberar um
/// item daqui. Na dúvida, protege: processo de outra sessão, sem caminho legível ou da pasta do Windows fica de fora.
/// </summary>
public static class TurboGuard
{
    private static HashSet<string> Names(params string[] names) => new(names, StringComparer.OrdinalIgnoreCase);

    public static readonly IReadOnlySet<string> Windows = Names(
        "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "LsaIso", "svchost", "dwm", "explorer",
        "fontdrvhost", "audiodg", "ctfmon", "sihost", "taskhostw", "RuntimeBroker", "conhost", "dllhost", "spoolsv", "Taskmgr", "TrustedInstaller", "TiWorker", "msiexec", "ShellExperienceHost",
        "StartMenuExperienceHost", "SearchHost", "TextInputHost", "ApplicationFrameHost", "LockApp", "LogonUI", "consent", "SystemSettings", "WUDFHost", "vmmem", "vmmemWSL", "vmwp", "vmcompute", "wslservice", "wslhost");

    public static readonly IReadOnlySet<string> Security = Names(
        "MsMpEng", "NisSrv", "MpDefenderCoreService", "SecurityHealthService", "SecurityHealthSystray", "SgrmBroker", "smartscreen", "avp", "avpui", "ekrn", "egui", "avastui", "avastsvc", "avgui", "avgsvc",
        "mbam", "mbamservice", "mbamtray", "bdagent", "bdservicehost", "ccSvcHst", "NortonSecurity", "mcshield", "sophosui", "WRSA", "CSFalconService", "SentinelAgent");

    /// <summary>Anti-cheats: mexer neles pode expulsar o jogador da partida ou parecer trapaça.</summary>
    public static readonly IReadOnlySet<string> AntiCheat = Names(
        "vgc", "vgtray", "vgk", "BEService", "BEService_x64", "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheat_Setup", "start_protected_game", "faceit", "faceitclient", "FACEITService",
        "GameMon", "GameMon64", "GameMon.des", "GameMon64.des", "npggsvc", "xhunter1", "PnkBstrA", "PnkBstrB", "ESEADriver2", "ESEAClient", "EAAntiCheat.GameService", "EAAntiCheat.GameServiceLauncher", "randgrid", "GamersClubAC", "gcac", "GamersClub", "equ8", "mhyprot2", "wardenclient", "ACE-Tray", "ACE-Base", "SGuard64", "SGuardSvc64", "mhyprot", "HoYoKProtect", "nProtect");

    /// <summary>Áudio, vídeo, periféricos, rede e acessibilidade: parar tira som, DPI do mouse, macros, VPN ou leitura de tela.</summary>
    public static readonly IReadOnlySet<string> Devices = Names(
        "nvcontainer", "NVDisplay.Container", "NVIDIA App", "NVIDIA Overlay", "NVIDIA Share", "nvsphelper64", "RadeonSoftware", "AMDRSServ", "atieclxx", "atiesrxx", "igfxEM", "igfxCUIService", "IntelGraphicsSoftware",
        "RtkAudUService64", "RtkNGUI64", "RAVBg64", "NahimicService", "Nahimic3", "NahimicSvc64", "WavesSvc64", "Dolby", "Voicemod", "VoicemodV3", "Krisp", "FxSound", "Peace", "JoyToKey", "LosslessScaling", "ArmouryCrate", "voicemeeter", "voicemeeterpro", "voicemeeter8", "voicemeeter8x64", "SteelSeriesGG", "SteelSeriesEngine", "SteelSeriesSonar",
        "lghub", "lghub_agent", "lghub_updater", "LCore", "Razer Synapse 3", "RazerCentralService", "Razer Central", "RazerAppEngine", "iCUE", "Corsair.Service", "HyperXNGENUITY", "wootility", "Wooting", "SignalRgb", "OpenRGB",
        "MSIAfterburner", "RTSS", "RTSSHooksLoader64", "FanControl", "HWiNFO64", "ThrottleStop", "EqualizerAPO", "PeaceEqualizer", "rewasd", "DS4Windows", "ViGEmBus", "AutoHotkey64", "AutoHotkeyU64",
        "Narrator", "Magnify", "osk", "nvda", "jfw", "openvpn", "openvpn-gui", "wireguard", "NordVPN", "ProtonVPN", "ExpressVPN", "tailscaled", "tailscale-ipn", "warp-svc", "Cloudflare WARP", "ExitLag", "ExitLagPmService", "NoPing", "WTFast", "GearUPBooster", "LagoFast", "Hamachi", "hamachi-2-ui", "RvRvpnGui", "zerotier-one_x64", "zerotier_desktop_ui", "tailscale", "Mullvad VPN", "Surfshark");

    /// <summary>Voz, transmissão, lojas e acesso remoto: fazem parte da partida.</summary>
    public static readonly IReadOnlySet<string> GameSession = Names(
        "Discord", "DiscordPTB", "DiscordCanary", "ts3client_win64", "TeamSpeak", "TeamSpeak3", "Vesktop", "Legcord", "Equibop", "mumble", "GuildedApp", "obs64", "obs32", "Streamlabs OBS", "Streamlabs Desktop", "XSplit.Core", "Medal", "MedalEncoder", "Outplayed", "parsecd", "sunshine",
        "RockstarService", "SocialClubHelper", "RockstarErrorHandler", "Playnite.DesktopApp", "Playnite.FullscreenApp", "Heroic", "Overwolf", "OverwolfBrowser", "CurseForge", "PrismLauncher", "steam", "steamwebhelper", "steamservice", "gameoverlayui64", "EpicGamesLauncher", "EpicWebHelper", "RiotClientServices", "RiotClientUx", "RiotClientUxRender", "Riot Client", "Battle.net", "Agent", "EADesktop", "EABackgroundService", "GalaxyClient", "upc", "UbisoftConnect", "UplayWebCore",
        "XboxPcApp", "XboxGameBarWidgets", "GameBar", "GameBarFTServer", "GamingServices", "GamingServicesNet", "AnyDesk", "TeamViewer", "rustdesk", "mstsc", "RemoteDesktop");

    /// <summary>Jogos e emuladores que não aparecem nas lojas e costumam rodar em janela.</summary>
    public static readonly IReadOnlySet<string> KnownGames = Names(
        "RobloxPlayerBeta", "RobloxPlayerLauncher", "FiveM", "Minecraft.Windows", "MinecraftLauncher", "osu!", "Dolphin", "pcsx2", "pcsx2-qt", "rpcs3", "duckstation-qt-x64-ReleaseLTCG", "yuzu", "eden", "Ryujinx", "Cemu", "retroarch",
        "PPSSPPWindows64", "xenia", "xenia_canary", "citra-qt", "azahar", "melonDS", "ePSXe", "shadps4");

    /// <summary>Terminais e ferramentas que podem estar no meio de uma tarefa longa.</summary>
    public static readonly IReadOnlySet<string> Shells = Names(
        "cmd", "powershell", "pwsh", "WindowsTerminal", "OpenConsole", "wt", "bash", "sh", "zsh", "mintty", "wsl", "ssh", "sshd", "node", "python", "pythonw", "py", "java", "javaw", "dotnet", "MSBuild", "VBCSCompiler", "git", "gradle", "cargo", "rustc", "cl", "link", "ffmpeg", "HandBrakeCLI",
        "docker", "Docker Desktop", "com.docker.backend", "vmware-vmx", "VirtualBoxVM", "VBoxHeadless", "setup", "robocopy", "7zG", "WinRAR", "rufus", "HD-Player", "LdVBoxHeadless", "MuMuVMMHeadless", "claude", "codex");

    /// <summary>Editores: podem ter trabalho não salvo mesmo sem avisar no título.</summary>
    public static readonly IReadOnlySet<string> Editors = Names(
        "WINWORD", "EXCEL", "POWERPNT", "ONENOTE", "OUTLOOK", "olk", "MSACCESS", "VISIO", "WINPROJ", "soffice", "soffice.bin", "wps", "et", "wpp", "notepad", "Notepad", "notepad++", "sublime_text", "Code", "Code - Insiders", "Cursor", "Windsurf", "devenv", "rider64", "idea64", "pycharm64", "webstorm64", "clion64", "studio64", "eclipse",
        "Photoshop", "Illustrator", "InDesign", "AfterFX", "Adobe Premiere Pro", "Lightroom", "Acrobat", "AcroRd32", "Resolve", "blender", "Figma", "gimp-2.10", "gimp-3", "krita", "inkscape", "paintdotnet", "mspaint", "CapCut", "vegas180", "Audacity", "reaper", "FL64", "Ableton Live", "Cubase", "acad", "SLDWORKS", "Fusion360", "FreeCAD", "Unity", "UnrealEditor", "Godot", "RobloxStudioBeta", "Obsidian", "Notion", "OneNoteM");

    /// <summary>Componentes usados por dentro de outros programas: fechar quebraria quem depende deles.</summary>
    public static readonly IReadOnlySet<string> Shared = Names("msedgewebview2", "CefSharp.BrowserSubprocess", "QtWebEngineProcess");

    private static readonly Regex UnsavedTitle = new(@"^\s*[\*●•]|[\*●]\s*(-|–|—|$)|\((não salvo|unsaved|modificado|modified)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex SecurityVendor = new(@"\b(kaspersky|eset|avast|avg technologies|gen digital|norton|mcafee|bitdefender|malwarebytes|sophos|crowdstrike|sentinelone|trend micro|gamers ?club|f-secure|webroot|gas tecnologia|topaz|diebold|warsaw|easyanticheat|battleye|epic games.*anti|faceit|wellbia|inca internet|riot vanguard)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex DeviceVendor = new(@"\b(nvidia|advanced micro devices|intel|realtek|logitech|razer|corsair|steelseries|asustek|micro-star|gigabyte|hyperx|kingston|wooting|elgato|focusrite|nahimic|a-volute|synaptics|elan micro)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex AntiCheatPath = new(@"\\(easyanticheat(_eos)?|battleye|riot vanguard|faceit ac|gameguard|anticheatexpert)\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // "Launcher.exe" é um nome comum demais para proteger sozinho: aqui vale a pasta do fabricante
    private static readonly Regex GameLauncherPath = new(@"\\(rockstar games|playnite|heroic|curseforge|overwolf|prismlauncher)\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static (TurboVerdict Verdict, string Reason) Check(TurboProcess p, TurboScene scene, IReadOnlyDictionary<int, TurboProcess> all)
    {
        static (TurboVerdict, string) No(string reason) => (TurboVerdict.Protected, reason);
        if (p.Pid <= 4 || Windows.Contains(p.Name)) return No("Parte do Windows");
        if (p.Pid == scene.OwnPid || p.Name.Equals("Qrztweaks", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("PQueirozOptimizer", StringComparison.OrdinalIgnoreCase) || IsAncestor(p.Pid, scene.OwnPid, all) || IsAncestor(scene.OwnPid, p.Pid, all)) return No("O próprio Qrztweaks");
        if (AntiCheat.Contains(p.Name) || p.Path is { } path && AntiCheatPath.IsMatch(path)) return No("Anti-cheat");
        if (Security.Contains(p.Name) || p.Company is { } company && SecurityVendor.IsMatch(company)) return No("Segurança");
        // Serviços, drivers e outras contas rodam fora da sessão do usuário
        if (p.SessionId != scene.OwnSession) return No("Serviço ou outra conta");
        if (p.Path is null) return No("Processo protegido pelo Windows");
        if (InDirectory(p.Path, scene.WindowsDirectory)) return No("Parte do Windows");
        if (Devices.Contains(p.Name) || p.Company is { } vendor && DeviceVendor.IsMatch(vendor)) return No("Áudio, vídeo ou periférico");
        if (GameSession.Contains(p.Name) || GameLauncherPath.IsMatch(p.Path)) return No("Voz, transmissão ou loja de jogos");
        if (KnownGames.Contains(p.Name) || scene.Fullscreen is { } full && full.Any(f => p.Pid == f || SameProgram(p, f, all) || IsAncestor(p.Pid, f, all) || IsAncestor(f, p.Pid, all)) || scene.GameProcesses.Contains(p.Name, StringComparer.OrdinalIgnoreCase) || scene.GameDirectories.Any(d => InDirectory(p.Path, d))) return No("Jogo");
        if (scene.ForegroundPid is { } front && (p.Pid == front || IsAncestor(p.Pid, front, all) || IsAncestor(front, p.Pid, all) || SameProgram(p, front, all))) return No("Em uso na tela");
        if (HasProtectedAncestor(p.Pid, all)) return No("Parte de um programa protegido");
        if (Shells.Contains(p.Name)) return No("Terminal ou tarefa em andamento");
        if (p.WindowTitle is { } title && UnsavedTitle.IsMatch(title)) return No("Trabalho não salvo");
        if (Shared.Contains(p.Name)) return (TurboVerdict.NeverClose, "Faz parte de outros programas");
        if (Editors.Contains(p.Name)) return (TurboVerdict.NeverClose, "Pode ter trabalho não salvo");
        return (TurboVerdict.Allowed, "");
    }

    /// <summary>Filho de um programa protegido (a janela interna do Discord, o auxiliar de um anti-cheat, uma tarefa do terminal).</summary>
    private static bool HasProtectedAncestor(int pid, IReadOnlyDictionary<int, TurboProcess> all)
    {
        for (var depth = 0; depth < 16 && all.TryGetValue(pid, out var node); depth++)
        {
            if (node.ParentPid == 0 || !all.TryGetValue(node.ParentPid, out var parent) || parent.StartTicks > node.StartTicks) return false;
            if (parent.Name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return false;
            if (AntiCheat.Contains(parent.Name) || Security.Contains(parent.Name) || Devices.Contains(parent.Name) || GameSession.Contains(parent.Name) || Shells.Contains(parent.Name)) return true;
            pid = parent.Pid;
        }
        return false;
    }

    internal static bool InDirectory(string path, string directory) =>
        directory.Length > 3 && path.StartsWith(directory.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static bool SameProgram(TurboProcess p, int pid, IReadOnlyDictionary<int, TurboProcess> all) =>
        all.TryGetValue(pid, out var other) && other.Path is not null && string.Equals(other.Path, p.Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>O Windows reaproveita números: um "pai" que nasceu depois do filho não é o pai de verdade.</summary>
    private static bool IsAncestor(int ancestor, int pid, IReadOnlyDictionary<int, TurboProcess> all)
    {
        for (var depth = 0; depth < 16 && all.TryGetValue(pid, out var node); depth++)
        {
            if (node.ParentPid == 0 || !all.TryGetValue(node.ParentPid, out var parent) || parent.StartTicks > node.StartTicks) return false;
            if (parent.Name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return false;
            if (parent.Pid == ancestor) return true;
            pid = parent.Pid;
        }
        return false;
    }

    // ================= Serviços =================
    /// <summary>Únicos serviços que o Turbo pode parar. O diário restaurado também só aceita nomes daqui.</summary>
    public static readonly PausableService[] Services =
    {
        new("WSearch", "Windows Search", "Para a indexação de arquivos. A busca do menu Iniciar fica mais lenta enquanto isso.", true),
        new("MapsBroker", "Mapas baixados", "Atualização de mapas offline.", true),
        new("InventorySvc", "Inventário e compatibilidade", "Varredura de programas instalados.", true),
        new("DoSvc", "Otimização de Entrega", "Não pause com um download da Store em andamento. O Windows pode religar sozinho.", false),
        new("SysMain", "SysMain (Superfetch)", "Em SSD muda pouco; em HD pode piorar. Alguns servidores verificam se ele está ligado.", false),
        new("DiagTrack", "Telemetria (DiagTrack)", "Envio de diagnóstico. Alguns servidores verificam se ele está ligado.", false),
        new("Spooler", "Spooler de impressão", "Só pause se não houver nada para imprimir.", false),
    };

    public static bool CanPause(string service) => Services.Any(s => s.Name.Equals(service, StringComparison.OrdinalIgnoreCase));
}
