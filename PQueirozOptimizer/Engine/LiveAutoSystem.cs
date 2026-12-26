using System.IO;
using System.Security.Principal;
using Microsoft.Win32;
using PQueirozOptimizer.BiosAdvisor;
using PQueirozOptimizer.BiosAdvisor.Detector;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer.Engine;

/// <summary>O Windows de verdade para o "Otimizar agora" e o "Desfazer tudo". Só junta os serviços que já existem.</summary>
public sealed class LiveAutoSystem : IAutoSystem, IUndoSystem
{
    public static readonly string ScriptBackupPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OtimizadorPC", "Snapshots", "ultima_otimizacao.json");

    private readonly ActivityLog _log;
    private readonly PowerShellBridge _script;
    private readonly QuickCleanService _cleaner;
    private readonly Func<Task<SystemSnapshot>> _snapshot;
    private readonly Func<int, CancellationToken, Task<bool>> _keepRate;

    public LiveAutoSystem(ActivityLog log, PowerShellBridge script, QuickCleanService cleaner, Func<Task<SystemSnapshot>> snapshot, Func<int, CancellationToken, Task<bool>> keepRate)
    {
        _log = log; _script = script; _cleaner = cleaner; _snapshot = snapshot; _keepRate = keepRate;
    }

    public bool IsAdministrator
    {
        get { using var identity = WindowsIdentity.GetCurrent(); return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }
    }

    public bool EnergySessionActive() => TurboService.IsActive || GamingService.ActiveSession() is not null;
    public bool OnBattery() => PowerModeService.GetSource() is { HasBattery: true, PluggedIn: false };

    // ================= Otimizar agora =================

    public string? BackupProblem() => ScriptBackup.Read(ScriptBackupPath) is { State: ScriptBackupState.Unreadable, Problem: var why } ? why ?? "" : null;

    public IReadOnlyCollection<string> Steps(string operation) => _script.GetSteps(operation).Select(s => s.Name).ToHashSet();

    public async Task<AutoReading> ReadAsync(CancellationToken token)
    {
        var snapshot = await _snapshot();
        token.ThrowIfCancellationRequested();
        var hardware = await Task.Run(() => new HardwareDetector().Detect(), token);
        var clean = await _cleaner.AnalyzeAsync(token);
        return await Task.Run(() =>
        {
            var machine = MachineReader.Read(hardware, snapshot);
            // Os ajustes do automático só dependem do registro e do plano: não é preciso listar apps e tarefas
            return new AutoReading(machine, MachineReader.Context(new LiveSystemState(), machine, hardware))
            {
                OnBattery = OnBattery(), SystemFreeBytes = SystemFree(), Nvidia = TryNvidia(), Display = DisplayService.Primary(),
                Clean = clean, StartupItems = DiagnosticsCollector.StartupCount(), Pagefile = PagefileReading.Read(),
                PriorityChosen = PriorityChosenInApp(),
            };
        }, token);
    }

    private static long? SystemFree()
    {
        try { return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private IReadOnlyDictionary<uint, uint?>? TryNvidia()
    {
        if (!NvidiaProfileService.IsAvailable()) return null;
        try { return NvidiaProfileService.ReadCurrent(); }
        catch (InvalidOperationException ex) { _log.Write("WARN", "Otimizar agora: " + ex.Message); return null; }
    }

    public TweakContext Reread(AutoReading before) => new()
    {
        System = new LiveSystemState(), IsDesktop = before.Context.IsDesktop, DualCcdX3d = before.Context.DualCcdX3d, HasAmdGpu = before.Context.HasAmdGpu, WindowsBuild = before.Context.WindowsBuild,
    };

    public bool PriorityChosenInApp() => new Win32PriorityService(_log).ChosenInApp;

    public Task CreateRestorePointAsync() => new RestorePointService(_log).CreateAsync("Qrztweaks", "antes do Otimizar agora", Array.Empty<string>(), "Accent");

    public Task RunScriptAsync(string operation, IReadOnlyList<string> steps, IProgress<string> output, CancellationToken token) =>
        _script.RunAsync(operation, steps, output, token, restorePointVerified: true);

    public Task<QuickCleanResult> CleanAsync(IReadOnlyList<CleanCategory> categories, CancellationToken token) => _cleaner.CleanAsync(categories, null, token, partialOnCancel: true);

    public IReadOnlyDictionary<uint, uint?> ReadNvidia() => NvidiaProfileService.ReadCurrent();
    public void ApplyNvidia(IReadOnlyCollection<uint> ids) => new NvidiaProfileService(_log).Apply(ids);

    public Task<RefreshRateResult> ChangeRefreshRateAsync(DisplayRefresh display, CancellationToken token) =>
        RefreshRateChange.Live(_log).RunAsync(display, t => _keepRate(display.MaxHz, t), token);

    public void Record(SmartHistory.Run run)
    {
        SmartHistory.Default.RecordRun(run);
        _log.Write(run.NotVerified.Length == 0 ? "SUCCESS" : "WARN", $"Otimizar agora: {run.Verified.Length} de {run.Selected.Length} ajustes confirmados");
    }

    // ================= Desfazer tudo =================

    public ScriptBackup ReadScriptBackup() => ScriptBackup.Read(ScriptBackupPath);

    public Task RunRevertAsync(IReadOnlyList<string>? steps, IProgress<string> output, CancellationToken token) => _script.RunAsync("reverter", steps, output, token);
    public RegistryData ReadValue(RegistryHive hive, string key, string name) => RegistryData.Read(hive, key, name);
    public void Log(string text) => _log.Write("WARN", text);
    public IReadOnlyList<SharedValue> SharedWithScript => SharedValue.WithScript;

    public bool IsBack(ScriptBackupItem item)
    {
        string? Text(string name) => item.Raw.TryGetProperty(name, out var v) ? v.ToString() : null;
        switch (item.Type)
        {
            case "Registro": return ScriptTweakDrift.IsBack(item.Raw);
            case "PlanoEnergia": return Guid.TryParse(Text("GuidAnterior"), out var plan) && PowerPlanService.ActiveScheme() == plan;
            case "Servico":
                int? expected = Text("StartupTypeAnterior") switch { "Automatic" or "AutomaticDelayedStart" => 2, "Manual" => 3, "Disabled" => 4, _ => null };
                return expected is not null && new LiveSystemState().ServiceStart(Text("Nome") ?? "") == expected;
            case "Hibernacao": return new LiveSystemState().Registry(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") is 1;
            case "OneDrive": return new LiveSystemState().OneDriveInstalled;
            case "TarefaAgendada": return Text("Nome") is { } task && TaskEnabled(task) == !(item.Raw.TryGetProperty("HabilitadaAnterior", out var was) && was.ValueKind == System.Text.Json.JsonValueKind.False);
            default: return false;
        }
    }

    public string? PlanName(Guid plan) => PowerModeService.GetPlans().FirstOrDefault(p => p.Id == plan)?.Name is { Length: > 0 } name ? name : null;

    private bool? TaskEnabled(string path)
    {
        try
        {
            var output = PowerShellBridge.RunScriptAsync("(Get-ScheduledTask -ErrorAction Stop | Where-Object { ($_.TaskPath + $_.TaskName) -eq $env:QRZ_TASK }).Settings.Enabled",
                new Dictionary<string, string> { ["QRZ_TASK"] = path }, TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();
            return bool.TryParse(output.Trim(), out var enabled) ? enabled : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException) { _log.Write("WARN", "Desfazer tudo: " + ex.Message); return null; }
    }

    public IReadOnlyList<UndoSource> Sources()
    {
        var list = new List<UndoSource>();
        var rate = RefreshRateChange.Live(_log);
        if (rate.HasBackup)
            list.Add(new("display", "Taxa de atualização do monitor", RateDetail(rate), "history", () =>
            {
                int? previous;
                try { previous = rate.Backup()?.PreviousHz; } catch (InvalidDataException) { previous = null; } // o Undo explica
                var (outcome, detail) = rate.Undo();
                return new(outcome switch { RefreshRateUndo.Restored => UndoState.Restored, RefreshRateUndo.ChangedByUser => UndoState.Informed, _ => UndoState.Failed }, detail)
                    { StillBack = () => previous is { } hz && DisplayService.Primary() is { } now && RefreshRateChange.Same(now.CurrentHz, hz) };
            }));

        var nvidia = new NvidiaProfileService(_log);
        if (NvidiaProfileService.IsApplied())
            list.Add(new("nvidia", "Configurações globais da NVIDIA", "Volta aos valores de antes do app.", "gaming", () => RestoreNvidia(null, () => { nvidia.Restore(); return true; })));
        foreach (var preset in GameConfigService.Presets)
        {
            var exe = preset.Processes[0] + ".exe";
            if (!NvidiaProfileService.IsAppliedToGame(exe)) continue;
            list.Add(new("nvidia-" + exe, "NVIDIA: " + preset.Name, "Volta aos valores de antes do app.", "gaming", () => RestoreNvidia(exe, () => nvidia.RestoreGame(exe, preset.Name))));
        }

        var store = new RegistryTweakStore();
        var apps = new AppOptimizerService(_log);
        foreach (var tweak in store.List(""))
            if (Revert(tweak, apps) is { } revert)
                list.Add(RegistrySource(store, tweak, revert, _log.Write));
        // Discord e Spotify guardam uma cópia do próprio arquivo de configurações, não valores do registro
        foreach (var t in AppOptimizerService.Tweaks.Where(t => t.Id is "discord-gpu" or "spotify-gpu" && apps.IsApplied(t)))
            list.Add(new("app-" + t.Id, t.App + ": " + t.Title, "Volta aos valores de antes do app.", "apps", () =>
            {
                apps.Revert(t);
                return apps.IsApplied(t) ? new(UndoState.Failed, "Não voltou; continua no backup.") : new(UndoState.Restored, "Configuração anterior devolvida.");
            }));
        foreach (var file in store.ListUnreadable().Where(f => !f.StartsWith("nvidia", StringComparison.OrdinalIgnoreCase) && f is not ("monitor-taxa.json" or "plano-qrz.json")))
            list.Add(new(SharedValue.UnreadableId(file), "Backup ilegível: " + file, "O arquivo é mantido, mas não dá para restaurar por ele.", "history", () => new(UndoState.Failed, "O backup não pôde ser lido e foi mantido."))
                { Saved = () => throw new InvalidDataException(file) });
        return list;
    }

    /// <summary>Ajuste de uma página, com os valores que o backup dele guarda.</summary>
    internal static UndoSource RegistrySource(RegistryTweakStore store, RegistryTweakStore.AppliedTweak tweak, Action revert, Action<string, string> log) =>
        new(tweak.Id, tweak.Title, "Volta aos valores de antes do app.", PageOf(tweak.Id).Page, () =>
        {
            // A mensagem traz o caminho no registro: na tela fica só o que aconteceu
            try { revert(); }
            catch (InvalidOperationException ex) { log("WARN", $"Desfazer tudo: {tweak.Title}: {ex.Message}"); return new(UndoState.Failed, "Parte dos valores não voltou; o backup foi mantido."); }
            return store.List("").Any(t => t.Id == tweak.Id) ? new(UndoState.Failed, "Não voltou; continua no backup.") : new(UndoState.Restored, "Valores anteriores conferidos.");
        })
        {
            Saved = () => store.Saved(tweak.Id).Select(v => Win32PriorityService.Owns(v.Hive, v.Key, v.Name) ? v with { Possible = Win32PriorityService.PossibleValues } : v).ToList(),
        };

    private static string RateDetail(RefreshRateChange rate)
    {
        try { return rate.Backup() is { } b ? $"{b.AppliedHz} Hz → {b.PreviousHz} Hz" : ""; }
        catch (InvalidDataException ex) { return ex.Message; }
    }

    private static UndoAnswer RestoreNvidia(string? exe, Func<bool> restore)
    {
        if (!NvidiaProfileService.IsAvailable()) return new(UndoState.Failed, "O driver NVIDIA não está disponível; o backup foi mantido.");
        var saved = NvidiaProfileService.SavedValues(exe);
        if (!restore()) return new(UndoState.Informed, "O driver não tem mais esse perfil; não havia o que restaurar.");
        bool Back()
        {
            var now = exe is null ? NvidiaProfileService.ReadCurrent() : NvidiaProfileService.ReadGame(exe);
            // Item que o app não conhece mais não foi restaurado: não pode contar como conferido
            return now is not null && saved.All(s => now.TryGetValue(s.Key, out var value) && value == s.Value);
        }
        return Back() ? new(UndoState.Restored, "Valores anteriores conferidos.") { StillBack = Back } : new(UndoState.Failed, "O valor lido depois não é o anterior.");
    }

    /// <summary>Quem sabe restaurar cada ajuste, sempre com a lista permitida do próprio serviço; null = o app não conhece.</summary>
    private Action? Revert(RegistryTweakStore.AppliedTweak tweak, AppOptimizerService apps) => tweak.Id switch
    {
        GamingService.SvchostTweakId => () => new GamingService(_log).RevertSvchostReduction(),
        NetworkService.LatencyTweakId => () => new NetworkService(_log).RevertLatencyTweak(),
        Win32PriorityService.TweakId => () => new Win32PriorityService(_log).Restore(),
        var id when AppOptimizerService.Tweaks.FirstOrDefault(t => "app-" + t.Id == id) is { } app => () => apps.Revert(app),
        var id when tweak.Meta.TryGetValue("path", out var exe) && GamingService.GameProfileId(exe) == id => () => new GamingService(_log).RevertGameProfile(exe),
        _ => null,
    };

    internal static (string Page, string Where) PageOf(string id) => id switch
    {
        var app when app.StartsWith("app-", StringComparison.Ordinal) => ("apps", "Aplicativos"),
        NetworkService.LatencyTweakId => ("network", "Rede"),
        _ => ("gaming", "Modo Jogo"),
    };

    /// <summary>
    /// O script tira o PC do plano Qrz? Se o Modo Jogo ativou o Qrz antes, o "anterior" do script é o próprio Qrz: o plano
    /// original está no backup do Modo Jogo, e é lá que ele volta.
    /// </summary>
    internal static bool LeavesQrz(ScriptBackup script) => script.Items.Any(i => i.Type == "PlanoEnergia"
        && !(i.Raw.TryGetProperty("GuidAnterior", out var id) && Guid.TryParse(id.ToString(), out var plan) && plan == PowerPlanService.QrzGuid));

    public IReadOnlyList<UndoElsewhere> Elsewhere()
    {
        var list = new List<UndoElsewhere>();
        var apps = new AppOptimizerService(_log);
        foreach (var tweak in new RegistryTweakStore().List("").Where(t => Revert(t, apps) is null)) list.Add(new(tweak.Title, PageOf(tweak.Id).Page, PageOf(tweak.Id).Where));
        foreach (var group in ServiceGroupsService.Groups.Where(ServiceGroupsService.IsDisabled)) list.Add(new(group.Name, "services", "Serviços"));
        if (NetworkService.DnsChanged) list.Add(new("DNS alterado", "network", "Rede"));
        foreach (var preset in GameConfigService.Presets.Where(GameConfigService.HasBackup)) list.Add(new(preset.Name, "gaming", "Modo Jogo → Jogos"));
        if (PowerPlanService.IsQrzActive() && !LeavesQrz(ReadScriptBackup())) list.Add(new("Plano de energia Qrz ativo", "gaming", "Modo Jogo → Sistema"));
        return list;
    }
}
