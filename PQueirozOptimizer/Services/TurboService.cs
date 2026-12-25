using System.ComponentModel;
using System.IO;
using System.Text.Json;

namespace PQueirozOptimizer.Services;

public enum TurboAction { None, Eco, Close }

/// <summary>Um programa (todos os processos do mesmo executável) com o uso somado.</summary>
public sealed record TurboItem(string Key, string Name, string? Path, IReadOnlyList<TurboProcess> Processes, TurboVerdict Verdict, string Reason, bool Suggested)
{
    public double Mb => Processes.Sum(p => p.PrivateMb);
    public double Cpu => Processes.Sum(p => p.CpuPercent);
    public bool UsingAudio => Processes.Any(p => p.UsingAudio);
}

public sealed record TurboServiceItem(PausableService Service, bool HasRunningDependents);

public sealed record TurboAnalysis(IReadOnlyList<TurboItem> Items, IReadOnlyList<TurboItem> Protected, IReadOnlyList<TurboServiceItem> Services, TurboMeasure Measure, DateTime At, bool EcoDisabledBySystem, string? PowerPlanNote, Guid? PowerPlanTarget);

/// <summary>Medição do PC inteiro num instante.</summary>
public sealed record TurboMeasure(double RamUsedGb, double RamTotalGb, int Processes, double CpuPercent);

/// <summary>Prioridade e EcoQoS de um processo, como estavam (ou como ficaram).</summary>
public sealed record TurboPriority(uint PriorityClass, uint ControlMask, uint StateMask);

public sealed record TurboChoice(IReadOnlyDictionary<string, TurboAction> Programs, IReadOnlyCollection<string> Services, bool PowerPlan, bool ForceWindowless, bool ReopenClosed, bool EndWithGame);

public sealed class TurboChange
{
    public const string Eco = "eco", Close = "fechar", Service = "servico", Plan = "plano";
    public const string Pending = "pendente", Applied = "aplicado", Failed = "falhou", Restored = "restaurado", Skipped = "ignorado";

    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string State { get; set; } = Pending;
    public int Pid { get; set; }
    public long StartTicks { get; set; }
    public string? Path { get; set; }
    public TurboPriority? Before { get; set; }
    /// <summary>O que ficou valendo depois da mudança (o Windows pode ter aceitado só uma parte).</summary>
    public TurboPriority? After { get; set; }
    public Guid PlanBefore { get; set; }
    public Guid PlanAfter { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// Diário da sessão. Cada mudança é gravada como "pendente" ANTES de ser feita: se a energia cair no meio, o que está
/// escrito é tudo o que pode ter mudado.
/// </summary>
public sealed class TurboJournal
{
    public int Version { get; set; } = 1;
    public DateTime StartedAtUtc { get; set; }
    public int OwnerPid { get; set; }
    public long OwnerStartTicks { get; set; }
    public bool ReopenClosed { get; set; }
    public bool EndWithGame { get; set; }
    public TurboMeasure? Before { get; set; }
    public TurboMeasure? After { get; set; }
    public List<TurboChange> Changes { get; set; } = new();
    /// <summary>Uma restauração anterior não conseguiu devolver tudo.</summary>
    public bool RecoveryPending { get; set; }

    public IEnumerable<TurboChange> ToRestore => Changes.Where(c => c.State is TurboChange.Pending or TurboChange.Applied);
}

public sealed record TurboServiceState(bool Exists, bool Running, bool HasRunningDependents);

/// <summary>Tudo o que o Turbo lê e muda no Windows. Os testes usam uma versão falsa.</summary>
public interface ITurboSystem
{
    TurboScene Scene();
    IReadOnlyList<TurboProcess> Processes();
    TurboMeasure Measure();
    bool EcoDisabledBySystem { get; }
    int OwnPid { get; }
    long OwnStartTicks { get; }
    DateTime BootTimeUtc { get; }
    /// <summary>O mesmo processo (número e hora de criação) ainda existe.</summary>
    bool IsAlive(int pid, long startTicks);
    TurboPriority? ReadPriority(int pid, long startTicks);
    bool SetPriority(int pid, long startTicks, TurboPriority value);
    /// <summary>Pede para fechar, como o X da janela. False se não há janela para receber o pedido.</summary>
    bool RequestClose(int pid, long startTicks);
    bool WaitExit(int pid, long startTicks, int milliseconds);
    bool HasVisibleWindow(int pid);
    bool Terminate(int pid, long startTicks);
    /// <summary>Abre o programa de novo sem privilégio de administrador.</summary>
    bool Relaunch(string path);
    bool IsPathRunning(string path);
    TurboServiceState Service(string name);
    void StopService(string name);
    void StartService(string name);
    Guid? ActivePlan { get; }
    void SetPlan(Guid plan);
    bool PlanExists(Guid plan) => true;
    /// <summary>Árvore de processos (número, pai e hora de criação), sem medir uso.</summary>
    IReadOnlyList<(int Pid, int ParentPid, long StartTicks)> Tree() => Processes().Select(p => (p.Pid, p.ParentPid, p.StartTicks)).ToList();
    string? ProgramOf(int pid) => Processes().FirstOrDefault(p => p.Pid == pid)?.Path;
    (Guid? Target, string? Note) PlanTarget();
}

/// <summary>
/// Modo Turbo: alivia o segundo plano enquanto o usuário joga e devolve tudo. Para cada programa escolhido, baixa a
/// prioridade e pede ao Windows os núcleos/frequência econômicos (EcoQoS); fechar é opcional e nunca o padrão. Não usa
/// NtSuspendProcess (pode travar outros programas e deixa tudo congelado se o app cair) nem limpa memória à força.
/// </summary>
public sealed class TurboService
{
    public const uint BelowNormal = 0x4000, Idle = 0x40, ExecutionSpeed = 0x1;
    /// <summary>Abaixo disso o programa não aparece: aliviar não mudaria nada.</summary>
    public const double MinimumMb = 40, MinimumCpu = 0.3, SuggestMb = 90, SuggestCpu = 0.8;

    // Tocam som ou fazem chamadas enquanto o usuário joga: aparecem na lista, mas desmarcados
    private static readonly HashSet<string> Listening = new(StringComparer.OrdinalIgnoreCase) { "Spotify", "vlc", "AIMP", "foobar2000", "iTunes", "AppleMusic", "Deezer", "TIDAL", "Microsoft.Media.Player", "wmplayer", "mpc-hc64", "YouTube Music",
        "ms-teams", "Teams", "Zoom", "WhatsApp", "WhatsApp.Root", "Telegram", "Signal", "slack", "webex", "Skype" };

    private readonly ITurboSystem _system;
    private readonly string _path;
    private readonly Action<string, string> _log;
    private readonly Action<string> _protect;
    private readonly Func<string?> _blocked;
    private readonly object _gate = new(), _operation = new();

    public static string DefaultPath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OtimizadorPC", "Turbo", "sessao.json");

    private static TurboService? _default;
    private static readonly object DefaultGate = new();
    public ITurboSystem Native => _system;
    public static TurboService Default(ActivityLog log)
    {
        // Uma instância só: a trava que impede ligar e devolver ao mesmo tempo mora nela
        lock (DefaultGate) return _default ??= new(new LiveTurboSystem(), DefaultPath, log.Write,
        blocked: () => GamingService.ActiveSession() is null ? null : "O Modo Jogo está ligado e já controla o plano de energia e os serviços. Desative-o antes de ligar o Turbo.");
    }
    public static TurboService? Current => _default;
    /// <summary>Há uma sessão do Turbo gravada (ativa ou esperando restauração).</summary>
    public static bool IsActive => File.Exists(DefaultPath);

    public TurboService(ITurboSystem system, string path, Action<string, string>? log = null, Action<string>? protectDirectory = null, Func<string?>? blocked = null)
    {
        _system = system; _path = path; _log = log ?? ((_, _) => { });
        _blocked = blocked ?? (() => null);
        _protect = protectDirectory ?? RegistryTweakStore.EnsureProtectedDirectory;
    }

    // ================= Análise (só leitura) =================
    public TurboAnalysis Analyze()
    {
        var scene = _system.Scene();
        var processes = _system.Processes();
        var all = processes.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
        var allowed = new List<TurboItem>(); var blocked = new List<TurboItem>();
        foreach (var group in processes.GroupBy(p => Key(p), StringComparer.OrdinalIgnoreCase))
        {
            var list = group.ToList();
            // O veredito do grupo é o mais restritivo: um processo protegido protege o programa inteiro
            var (verdict, reason) = list.Select(p => TurboGuard.Check(p, scene, all)).MaxBy(v => v.Verdict);
            var item = new TurboItem(group.Key, list[0].Name, list[0].Path, list, verdict, reason, false);
            if (verdict == TurboVerdict.Protected) { blocked.Add(item); continue; }
            if (item.Mb < MinimumMb && item.Cpu < MinimumCpu) continue;
            allowed.Add(item with { Suggested = verdict == TurboVerdict.Allowed && !Listening.Contains(item.Name) && !item.UsingAudio && (item.Mb >= SuggestMb || item.Cpu >= SuggestCpu) });
        }
        var services = TurboGuard.Services.Select(s => (Service: s, State: _system.Service(s.Name))).Where(s => s.State.Running)
            .Select(s => new TurboServiceItem(s.Service, s.State.HasRunningDependents)).ToList();
        var (target, note) = _system.PlanTarget();
        return new TurboAnalysis(allowed.OrderByDescending(i => i.Cpu * 40 + i.Mb).ToList(), blocked.OrderByDescending(i => i.Mb).ToList(), services,
            _system.Measure(), DateTime.Now, _system.EcoDisabledBySystem, note, target);
    }

    private static string Key(TurboProcess p) => p.Path ?? "?" + p.Name;

    // ================= Diário =================
    public TurboJournal? Load()
    {
        lock (_gate)
        {
            foreach (var file in new[] { _path, _path + ".bak" })
            {
                try { if (File.Exists(file) && JsonSerializer.Deserialize<TurboJournal>(File.ReadAllText(file)) is { Changes: not null } journal && journal.StartedAtUtc != default && !journal.Changes.Contains(null!)) return journal; }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            }
            return null;
        }
    }

    private void Save(TurboJournal journal)
    {
        lock (_gate)
        {
            _protect(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            // FlushToDisk: sem isso a mudança poderia sobreviver a uma queda de energia e o registro dela, não
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, journal);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, _path, overwrite: true);
            // A reserva é igual ao diário, não a gravação anterior: assim ela nunca esquece a última mudança
            File.Copy(_path, _path + ".bak", true);
        }
    }

    private void Delete() { lock (_gate) { File.Delete(_path); File.Delete(_path + ".bak"); } }

    /// <summary>A sessão gravada é deste processo do app (senão, sobrou de uma queda).</summary>
    public bool OwnedByThisProcess(TurboJournal journal) => journal.OwnerPid == _system.OwnPid && journal.OwnerStartTicks == _system.OwnStartTicks;

    // ================= Ligar =================
    public TurboJournal Start(TurboChoice choice, IProgress<string>? progress = null, CancellationToken token = default)
    {
        lock (_operation) return StartCore(choice, progress, token);
    }

    private TurboJournal StartCore(TurboChoice choice, IProgress<string>? progress, CancellationToken token)
    {
        if (File.Exists(_path) && Load() is null) SetAside();
        if (File.Exists(_path)) throw new InvalidOperationException("O Modo Turbo já está ligado. Desligue antes de ligar de novo.");
        if (_blocked() is { } reason) throw new InvalidOperationException(reason);
        var journal = new TurboJournal { StartedAtUtc = DateTime.UtcNow, OwnerPid = _system.OwnPid, OwnerStartTicks = _system.OwnStartTicks, ReopenClosed = choice.ReopenClosed, EndWithGame = choice.EndWithGame, Before = _system.Measure() };
        Save(journal);
        try
        {
            // A proteção é conferida de novo com o PC de agora: a análise pode ter minutos
            var scene = _system.Scene();
            var now = _system.Processes();
            var all = now.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
            var chosen = now.Where(p => choice.Programs.TryGetValue(Key(p), out var action) && action != TurboAction.None)
                .Select(p => (Process: p, Action: choice.Programs[Key(p)], TurboGuard.Check(p, scene, all).Verdict)).ToList();
            var blocked = chosen.Where(c => c.Verdict == TurboVerdict.Protected).Select(c => Key(c.Process)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            chosen = chosen.Where(c => !blocked.Contains(Key(c.Process))).ToList();

            // 1) Economia
            var eco = new List<TurboChange>();
            foreach (var (p, action, verdict) in chosen)
            {
                if (action == TurboAction.Close && verdict == TurboVerdict.Allowed) continue;
                if (_system.ReadPriority(p.Pid, p.StartTicks) is not { } before) continue;
                eco.Add(new TurboChange { Kind = TurboChange.Eco, Name = p.Name, Pid = p.Pid, StartTicks = p.StartTicks, Path = p.Path, Before = before });
            }
            journal.Changes.AddRange(eco);
            Save(journal);
            foreach (var change in eco)
            {
                token.ThrowIfCancellationRequested();
                change.State = _system.SetPriority(change.Pid, change.StartTicks, EcoOf(change.Before!)) ? TurboChange.Applied : TurboChange.Failed;
                change.After = _system.ReadPriority(change.Pid, change.StartTicks);
                // Recusado pela metade: o que mudou também precisa voltar
                if (change.State == TurboChange.Failed && change.After is not null && change.After != change.Before) change.State = TurboChange.Applied;
            }
            Save(journal);
            if (eco.Count > 0) progress?.Report($"Em economia: {eco.Select(e => e.Name).Distinct().Count()} programa(s)");

            // 2) Fechar (só o que o usuário marcou e a proteção permite)
            foreach (var group in chosen.Where(c => c.Action == TurboAction.Close && c.Verdict == TurboVerdict.Allowed).GroupBy(c => Key(c.Process), StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                CloseProgram(journal, group.Select(g => g.Process).ToList(), choice.ForceWindowless, progress);
            }

            // 3) Serviços: só parar, nunca mudar o tipo de início. Depois de reiniciar o Windows eles voltam sozinhos
            foreach (var service in TurboGuard.Services.Where(s => choice.Services.Contains(s.Name)))
            {
                token.ThrowIfCancellationRequested();
                var state = _system.Service(service.Name);
                if (!state.Running) continue;
                if (state.HasRunningDependents) { progress?.Report($"Mantido: {service.Title} (outro serviço depende dele)"); continue; }
                var change = new TurboChange { Kind = TurboChange.Service, Name = service.Name };
                journal.Changes.Add(change);
                Save(journal);
                try { _system.StopService(service.Name); change.State = TurboChange.Applied; progress?.Report($"Pausado: {service.Title}"); }
                catch (Exception ex) when (Expected(ex))
                {
                    // Pode ter parado mesmo com erro (tempo esgotado): continua pendente se não estiver rodando
                    if (_system.Service(service.Name).Running) change.State = TurboChange.Failed;
                    change.Note = ex.Message; progress?.Report($"Não foi possível pausar {service.Title}: {ex.Message}");
                }
                Save(journal);
            }

            // 4) Plano de energia
            if (choice.PowerPlan && _system.PlanTarget().Target is { } target && _system.ActivePlan is { } current && current != target)
            {
                token.ThrowIfCancellationRequested();
                var change = new TurboChange { Kind = TurboChange.Plan, Name = "Plano de energia", PlanBefore = current, PlanAfter = target };
                journal.Changes.Add(change);
                Save(journal);
                try { _system.SetPlan(target); change.State = TurboChange.Applied; progress?.Report("Plano de energia de desempenho ativado"); }
                catch (Exception ex) when (Expected(ex)) { change.State = _system.ActivePlan == target ? TurboChange.Applied : TurboChange.Failed; change.Note = ex.Message; progress?.Report("Plano de energia mantido: " + ex.Message); }
                Save(journal);
            }
        }
        catch
        {
            // Cancelado ou erro no meio: desfaz o que já foi feito antes de avisar
            Restore(journal, null);
            throw;
        }
        journal.After = _system.Measure();
        Save(journal);
        _log("SUCCESS", $"Modo Turbo ligado: {Count(journal, TurboChange.Eco)} processo(s) em economia, {Count(journal, TurboChange.Close)} fechado(s), {Count(journal, TurboChange.Service)} serviço(s) pausado(s)");
        return journal;
    }

    /// <summary>EcoQoS + prioridade abaixo do normal. Quem já estava mais baixo continua como estava.</summary>
    public static TurboPriority EcoOf(TurboPriority before) =>
        new(before.PriorityClass is Idle or BelowNormal ? before.PriorityClass : BelowNormal, before.ControlMask | ExecutionSpeed, before.StateMask | ExecutionSpeed);

    /// <summary>
    /// Volta só o que continua como o Turbo deixou, prioridade e economia em separado: se o programa (navegadores fazem
    /// isso) ou o usuário mudou uma delas depois, essa fica como ele quis e a outra volta.
    /// </summary>
    internal static TurboPriority Undo(TurboPriority before, TurboPriority after, TurboPriority now)
    {
        var sameEco = (now.ControlMask & ExecutionSpeed, now.StateMask & ExecutionSpeed) == (after.ControlMask & ExecutionSpeed, after.StateMask & ExecutionSpeed);
        return new(now.PriorityClass == after.PriorityClass ? before.PriorityClass : now.PriorityClass,
            sameEco ? now.ControlMask & ~ExecutionSpeed | before.ControlMask & ExecutionSpeed : now.ControlMask,
            sameEco ? now.StateMask & ~ExecutionSpeed | before.StateMask & ExecutionSpeed : now.StateMask);
    }

    private void CloseProgram(TurboJournal journal, List<TurboProcess> processes, bool force, IProgress<string>? progress)
    {
        var first = processes[0];
        var change = new TurboChange { Kind = TurboChange.Close, Name = first.Name, Path = first.Path, Pid = first.Pid, StartTicks = first.StartTicks };
        journal.Changes.Add(change);
        Save(journal);
        var asked = false;
        foreach (var p in processes) asked |= _system.RequestClose(p.Pid, p.StartTicks);
        if (asked) foreach (var p in processes) _system.WaitExit(p.Pid, p.StartTicks, 2000);
        var left = processes.Where(p => _system.IsAlive(p.Pid, p.StartTicks)).ToList();
        if (left.Any(p => _system.HasVisibleWindow(p.Pid)))
        {
            // Ainda há janela: provavelmente a pergunta "deseja salvar?". Nunca forçar aqui
            change.State = TurboChange.Skipped; change.Note = "Continua aberto: pode estar pedindo para salvar.";
            progress?.Report($"{first.Name} continua aberto (pode estar pedindo para salvar)");
        }
        else if (left.Count > 0 && !force)
        {
            change.State = asked && left.Count < processes.Count ? TurboChange.Applied : TurboChange.Skipped;
            change.Note = "Continua em segundo plano. Marque \"Encerrar o que não tem janela\" para parar de vez.";
            progress?.Report($"{first.Name} continua em segundo plano");
        }
        else
        {
            foreach (var p in left) if (_system.Terminate(p.Pid, p.StartTicks)) _system.WaitExit(p.Pid, p.StartTicks, 2000);
            // O Windows pode recusar: só diz "fechado" o que de fato fechou
            var refused = left.Count(p => _system.IsAlive(p.Pid, p.StartTicks));
            change.State = refused < processes.Count ? TurboChange.Applied : TurboChange.Skipped;
            if (refused > 0) change.Note = "O Windows não deixou encerrar este programa.";
            progress?.Report(refused == 0 ? $"Fechado: {first.Name}" : $"{first.Name} continua em segundo plano");
        }
        Save(journal);
    }

    // ================= Devolver =================
    /// <summary>Devolve tudo. O que falhar continua no diário para uma nova tentativa. Devolve as pendências.</summary>
    public IReadOnlyList<TurboChange> Stop(IProgress<string>? progress = null)
    {
        lock (_operation)
        {
            if (Load() is { } journal) return Restore(journal, progress);
            if (File.Exists(_path)) SetAside();
            return Array.Empty<TurboChange>();
        }
    }

    /// <summary>
    /// Um programa aberto por outro em economia nasce com a prioridade baixa dele. Durante o jogo, só solta programas
    /// diferentes do que o abriu (um jogo aberto por um inicializador desconhecido); ao devolver, solta todos.
    /// </summary>
    public int ReleaseChildren()
    {
        lock (_operation) return Load() is { } journal && OwnedByThisProcess(journal) ? ReleaseChildren(journal, onlyOtherPrograms: true) : 0;
    }

    private int ReleaseChildren(TurboJournal journal, bool onlyOtherPrograms)
    {
        var origins = new Dictionary<int, (long Start, uint Class, string? Path)>();
        foreach (var c in journal.Changes.Where(c => c is { Kind: TurboChange.Eco, Before: not null } && c.State is not (TurboChange.Failed or TurboChange.Skipped)))
            if (c.Before!.PriorityClass is not (Idle or BelowNormal)) origins[c.Pid] = (c.StartTicks, c.Before.PriorityClass, c.Path);
        if (origins.Count == 0) return 0;
        var known = journal.Changes.Where(c => c.Kind == TurboChange.Eco).Select(c => (c.Pid, c.StartTicks)).ToHashSet();
        var released = 0;
        foreach (var (pid, parent, start) in _system.Tree().OrderBy(p => p.StartTicks))
        {
            if (start <= journal.StartedAtUtc.Ticks || known.Contains((pid, start)) || !origins.TryGetValue(parent, out var origin) || start < origin.Start) continue;
            var path = _system.ProgramOf(pid);
            // Os filhos dele também herdaram: o alcance segue pela árvore
            origins[pid] = (start, origin.Class, path);
            if (onlyOtherPrograms && string.Equals(path, origin.Path, StringComparison.OrdinalIgnoreCase)) continue;
            if (_system.ReadPriority(pid, start) is { PriorityClass: BelowNormal } now && _system.SetPriority(pid, start, now with { PriorityClass = origin.Class })) released++;
        }
        return released;
    }

    private IReadOnlyList<TurboChange> Restore(TurboJournal journal, IProgress<string>? progress)
    {
        // Depois de reiniciar, os processos são outros e os programas que abrem com o Windows já voltaram
        var rebooted = _system.BootTimeUtc > journal.StartedAtUtc;
        foreach (var change in journal.ToRestore.Reverse().ToList())
        {
            try { change.State = RestoreOne(change, rebooted, journal.ReopenClosed, progress) ? TurboChange.Restored : change.State; }
            catch (Exception ex) when (Expected(ex)) { change.Note = ex.Message; progress?.Report($"Pendente: {change.Name}: {ex.Message}"); }
            if (change.Kind != TurboChange.Eco) TrySave(journal);
        }
        if (!rebooted)
        {
            try { ReleaseChildren(journal, onlyOtherPrograms: false); }
            catch (Exception ex) when (Expected(ex)) { _log("WARN", "Modo Turbo: não foi possível conferir os programas abertos durante a sessão: " + ex.Message); }
        }
        var pending = journal.ToRestore.ToList();
        if (pending.Count == 0)
        {
            Delete();
            _log("SUCCESS", "Modo Turbo desligado: tudo devolvido como estava");
        }
        else
        {
            journal.RecoveryPending = true;
            TrySave(journal);
            _log("WARN", "Modo Turbo: restauração incompleta (" + string.Join(", ", pending.Select(p => p.Name)) + ")");
        }
        return pending;
    }

    private void TrySave(TurboJournal journal)
    {
        // Sem conseguir gravar, o diário antigo continua valendo: repetir a restauração é seguro
        try { Save(journal); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private bool RestoreOne(TurboChange change, bool rebooted, bool reopen, IProgress<string>? progress)
    {
        switch (change.Kind)
        {
            case TurboChange.Eco:
                // Sem olhar o relógio: número + hora de criação já dizem se é o mesmo processo
                if (change.Before is not { } before || !_system.IsAlive(change.Pid, change.StartTicks)) return true;
                if (_system.ReadPriority(change.Pid, change.StartTicks) is not { } now) return !_system.IsAlive(change.Pid, change.StartTicks);
                var target = Undo(before, change.After ?? EcoOf(before), now);
                return target == now || _system.SetPriority(change.Pid, change.StartTicks, target) || !_system.IsAlive(change.Pid, change.StartTicks);
            case TurboChange.Service:
                // O diário fica em disco: um nome fora da lista não é executado
                if (!TurboGuard.CanPause(change.Name)) return true;
                var state = _system.Service(change.Name);
                if (state.Exists && !state.Running) { _system.StartService(change.Name); progress?.Report("Religado: " + change.Name); }
                return true;
            case TurboChange.Plan:
                if (change.PlanBefore == Guid.Empty || _system.ActivePlan != change.PlanAfter) return true;
                if (_system.PlanExists(change.PlanBefore)) { _system.SetPlan(change.PlanBefore); progress?.Report("Plano de energia anterior restaurado"); return true; }
                // O plano de antes foi apagado no meio da sessão: insistir nele prenderia o Turbo ligado
                if (_system.PlanExists(PowerModeService.BalancedPlan)) { _system.SetPlan(PowerModeService.BalancedPlan); progress?.Report("O plano de energia de antes não existe mais: o Equilibrado foi ativado"); }
                else _log("WARN", "Modo Turbo: o plano de energia de antes não existe mais e o Equilibrado também não. Escolha um plano no Windows.");
                return true;
            case TurboChange.Close:
                if (reopen && !rebooted && change.Path is { } path && CanReopen(path) && !_system.IsPathRunning(path) && _system.Relaunch(path)) progress?.Report("Reaberto: " + change.Name);
                return true;
            default: return true;
        }
    }

    /// <summary>Só um .exe local de caminho completo. Apps da Store não abrem pelo caminho.</summary>
    internal static bool CanReopen(string path) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && path.Length > 3 && path[1] == ':' && !path.Contains('"') && !path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Na abertura do app: se sobrou uma sessão de uma queda ou reinício, devolve tudo. Null se não havia nada a fazer.
    /// </summary>
    public IReadOnlyList<TurboChange>? Recover()
    {
        lock (_operation) return RecoverCore();
    }

    private IReadOnlyList<TurboChange>? RecoverCore()
    {
        if (!File.Exists(_path) && !File.Exists(_path + ".bak")) return null;
        if (Load() is not { } journal)
        {
            // Os dois arquivos ilegíveis: não há como saber o que devolver; guarda para diagnóstico e libera o Turbo
            SetAside();
            return Array.Empty<TurboChange>();
        }
        if (OwnedByThisProcess(journal)) return null;
        if (_system.IsAlive(journal.OwnerPid, journal.OwnerStartTicks)) return null; // outra janela do app ainda cuida dela
        _log("WARN", "O app fechou com o Modo Turbo ligado. Devolvendo o que ficou pendente.");
        return Restore(journal, null);
    }

    private void SetAside()
    {
        try { if (File.Exists(_path)) File.Move(_path, _path + ".danificado", true); File.Delete(_path + ".bak"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _log("ERROR", "O registro do Modo Turbo estava danificado. Confira o plano de energia; os serviços voltam ao reiniciar o Windows.");
    }

    private static int Count(TurboJournal journal, string kind) => journal.Changes.Count(c => c.Kind == kind && c.State == TurboChange.Applied);
    internal static bool Expected(Exception ex) => ex is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException or IOException or UnauthorizedAccessException;
}

/// <summary>
/// Percebe quando o jogo fechou, para devolver tudo sozinho. Exige duas verificações seguidas sem o jogo: vários abrem
/// um inicializador, fecham e abrem o executável de verdade.
/// </summary>
public sealed class TurboGameWatch
{
    private int _missing;
    public bool Seen { get; private set; }

    /// <returns>true quando o jogo já foi visto e terminou.</returns>
    public bool Poll(bool gameRunning)
    {
        if (gameRunning) { Seen = true; _missing = 0; return false; }
        return Seen && ++_missing >= 2;
    }
}
