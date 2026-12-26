using System.Text.RegularExpressions;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer.Engine;

/// <summary>Algo que o "Otimizar agora" vai fazer neste PC.</summary>
public sealed record AutoItem(string Id, string Name, string Detail);

/// <summary>Um resultado, com o que foi lido ou o motivo.</summary>
public sealed record AutoOutcome(string Id, string Name, string Detail);

/// <summary>Sugestão: nada é feito, só um caminho. <paramref name="Target"/> é uma página do app, um link ms-settings ou "pagefile".</summary>
public sealed record AutoSuggestion(string Id, string Title, string Detail, string Target);

/// <summary>Motivo para não começar e a página que ajuda a resolver.</summary>
public sealed record AutoBlock(string Title, string Detail, string? Page);

/// <summary>Tudo o que foi lido do PC, sem mudar nada.</summary>
public sealed record AutoReading(MachineSummary Machine, TweakContext Context)
{
    public bool OnBattery { get; init; }
    public long? SystemFreeBytes { get; init; }
    /// <summary>null = sem placa/driver NVIDIA ou leitura falhou.</summary>
    public IReadOnlyDictionary<uint, uint?>? Nvidia { get; init; }
    public DisplayRefresh? Display { get; init; }
    public IReadOnlyList<CleanCategory> Clean { get; init; } = Array.Empty<CleanCategory>();
    public int? StartupItems { get; init; }
    public PagefileState Pagefile { get; init; }
    /// <summary>A pessoa escolheu um nível de Win32 Priority no Modo Jogo.</summary>
    public bool PriorityChosen { get; init; }
}

public sealed record AutoPlan(AutoReading Reading, IReadOnlyList<AutoItem> Items, IReadOnlyList<AutoOutcome> AlreadyRight, IReadOnlyList<AutoSuggestion> Suggestions, IReadOnlyList<string> Preserved);

public sealed class AutoResult
{
    /// <summary>Preenchido = parou antes de mudar qualquer coisa.</summary>
    public AutoBlock? Block { get; set; }
    public bool Cancelled { get; set; }
    public bool RestorePointCreated { get; set; }
    public List<AutoOutcome> Confirmed { get; } = new();
    public List<AutoOutcome> NotConfirmed { get; } = new();
    public List<AutoOutcome> AlreadyRight { get; } = new();
    public List<AutoOutcome> NotExecuted { get; } = new();
    public IReadOnlyList<AutoSuggestion> Suggestions { get; set; } = Array.Empty<AutoSuggestion>();
    public IReadOnlyList<string> Preserved { get; set; } = Array.Empty<string>();
    public long FreedBytes { get; set; }
    public bool RebootNeeded { get; set; }
    /// <summary>Tudo o que estava na lista foi feito e confirmado pelo Windows.</summary>
    public bool Clean => Block is null && !Cancelled && NotConfirmed.Count == 0 && NotExecuted.Count == 0;
}

public enum AutoStepState { Running, Done, Failed }
public sealed record AutoProgress(string Id, AutoStepState State);

/// <summary>Acesso ao sistema do "Otimizar agora". Os testes usam um falso: nada do Windows é tocado.</summary>
public interface IAutoSystem
{
    bool IsAdministrator { get; }
    /// <summary>Motivo pelo qual o backup atual do script não pode ser lido, ou null se está bom (ou não existe).</summary>
    string? BackupProblem();
    Task<AutoReading> ReadAsync(CancellationToken token);
    IReadOnlyCollection<string> Steps(string operation);
    /// <summary>Turbo ou Modo Jogo ligado agora: os dois controlam o plano de energia.</summary>
    bool EnergySessionActive();
    bool OnBattery();
    /// <summary>Há uma escolha de Win32 Priority feita no app, lida agora.</summary>
    bool PriorityChosenInApp();
    /// <summary>Cria e confere um ponto novo. Lança se ele não apareceu.</summary>
    Task CreateRestorePointAsync();
    Task RunScriptAsync(string operation, IReadOnlyList<string> steps, IProgress<string> output, CancellationToken token);
    /// <summary>Ao cancelar, devolve o que já foi apagado.</summary>
    Task<QuickCleanResult> CleanAsync(IReadOnlyList<CleanCategory> categories, CancellationToken token);
    IReadOnlyDictionary<uint, uint?> ReadNvidia();
    void ApplyNvidia(IReadOnlyCollection<uint> ids);
    Task<RefreshRateResult> ChangeRefreshRateAsync(DisplayRefresh display, CancellationToken token);
    /// <summary>Estado do Windows lido de novo.</summary>
    TweakContext Reread(AutoReading before);
    void Record(SmartHistory.Run run);
}

/// <summary>
/// "Otimizar agora": lê o PC, monta a lista do que falta entre poucos ajustes seguros e reversíveis, cria um ponto de
/// restauração conferido, aplica e lê tudo de novo. A lista permitida é código: nada fora dela entra sozinho.
/// </summary>
public sealed class AutoOptimizer
{
    /// <summary>Únicos ajustes do catálogo que entram sem a pessoa escolher um por um.</summary>
    public static readonly IReadOnlyList<string> AllowedTweaks = new[] { "power.qrz", "game.mode", "gpu.windowed", "cpu.priority", "sys.mmcss", "net.deliveryopt", "privacy.suggestions" };

    public const uint NvidiaLatency = 0x007BA09E, NvidiaShaderCache = 0x00AC8497;
    public const string CleanId = "clean.temp", DisplayId = "display.refresh", LatencyId = "nvidia.latency", CacheId = "nvidia.cache";
    /// <summary>Passos que não são itens, só para o andamento.</summary>
    public const string RestoreStep = "step.restore", VerifyStep = "step.verify";
    private const long MinimumCleanBytes = 10L * 1024 * 1024, ShaderCacheFreeBytes = 50L * 1024 * 1024 * 1024;
    private const int MinimumHzGain = 5, ManyStartupItems = 15;
    private const string CancelledText = "Cancelado antes de começar.";
    private const string PriorityId = "cpu.priority";
    /// <summary>A pessoa já escolheu um nível no app: o automático não mexe, mesmo que o nível não reforce o programa em foco.</summary>
    private const string PriorityKept = "Mantida a sua escolha no Modo Jogo.";

    private static readonly (uint Setting, string Id)[] NvidiaItems = { (NvidiaLatency, LatencyId), (NvidiaShaderCache, CacheId) };

    private readonly IAutoSystem _system;
    private int _running;
    public AutoOptimizer(IAutoSystem system) => _system = system;

    public static string NameOf(string id) => id switch
    {
        CleanId => "Limpar arquivos temporários",
        DisplayId => "Taxa máxima do monitor",
        LatencyId => "NVIDIA: modo de baixa latência",
        CacheId => "NVIDIA: cache de sombreador ilimitado",
        RestoreStep => "Criar e conferir o ponto de restauração",
        VerifyStep => "Conferir no Windows",
        _ => TweakCatalog.Find(id)?.Name ?? id,
    };

    public static string Megabytes(long bytes) => (bytes / 1048576d).ToString("N1", System.Globalization.CultureInfo.CurrentCulture);

    // ================= Leitura e plano =================

    /// <summary>O que impede começar; conferido antes de ler e de novo antes de mudar.</summary>
    public AutoBlock? Blocked()
    {
        if (!_system.IsAdministrator)
            return new("Abra como administrador", "O Windows só deixa criar o ponto de restauração e gravar os ajustes com permissão de administrador. Nada foi alterado.", null);
        if (_system.BackupProblem() is { } problem)
            return new("O backup anterior não pôde ser lido", problem + "\nNada foi alterado, para não perder os valores originais.", "history");
        return null;
    }

    public async Task<AutoPlan> PrepareAsync(CancellationToken token = default) => Plan(await _system.ReadAsync(token), _system.Steps);

    /// <summary>Decide, só com o que foi lido, o que entra.</summary>
    public static AutoPlan Plan(AutoReading reading, Func<string, IReadOnlyCollection<string>> steps)
    {
        var items = new List<AutoItem>();
        var right = new List<AutoOutcome>();
        var m = reading.Machine;
        foreach (var tweak in AllowedTweaks.Select(id => TweakCatalog.Find(id)!))
        {
            if (tweak.Id == PriorityId && reading.PriorityChosen) { right.Add(new(tweak.Id, tweak.Name, PriorityKept)); continue; }
            var state = SmartOptimizer.Assess(tweak, reading.Context, steps(tweak.Operation));
            if (state.State == TweakState.Applied) right.Add(new(tweak.Id, tweak.Name, state.Detail));
            if (state.State != TweakState.Recommended) continue;
            if (tweak.Id == "power.qrz" && (m.IsLaptop || m.DualCcdX3d || m.TurboActive || m.GameModeSessionActive)) continue;
            items.Add(new(tweak.Id, tweak.Name, tweak.Id == "power.qrz" ? "Gasta mais energia e aquece mais em repouso." : tweak.Description));
        }

        var bytes = Cleanable(reading.Clean).Sum(c => c.Bytes);
        if (bytes >= MinimumCleanBytes) items.Add(new(CleanId, NameOf(CleanId), $"Até {Megabytes(bytes)} MB sem uso há mais de 48 horas. Arquivos apagados não voltam."));

        foreach (var (setting, id) in NvidiaItems)
        {
            if (reading.Nvidia is not { } current) break;
            if (NvidiaChoice(current, setting) is { } kept) { right.Add(new(id, NameOf(id), kept)); continue; }
            var target = Setting(setting);
            if (setting == NvidiaShaderCache && (m.SystemDiskType != "SSD" || reading.SystemFreeBytes is not >= ShaderCacheFreeBytes)) continue;
            items.Add(new(id, NameOf(id), target.Description));
        }

        if (reading.Display is { CurrentHz: > 1 } display)
        {
            if (display.MaxHz <= display.CurrentHz) right.Add(new(DisplayId, NameOf(DisplayId), $"{display.CurrentHz} Hz"));
            else if (display.MaxHz >= display.CurrentHz + MinimumHzGain && !reading.OnBattery)
                items.Add(new(DisplayId, NameOf(DisplayId), $"{display.CurrentHz} Hz → {display.MaxHz} Hz. O app pergunta se você quer manter; sem resposta, volta sozinho."));
        }
        return new(reading, items, right, Suggestions(reading), Preserved(m));
    }

    private static NvidiaSetting Setting(uint id) => NvidiaProfileService.Settings.First(s => s.Id == id);

    /// <summary>Só o padrão do driver (sem valor) pode ser trocado: qualquer valor gravado foi escolhido por alguém. null = está no padrão.</summary>
    private static string? NvidiaChoice(IReadOnlyDictionary<uint, uint?> current, uint setting) =>
        current.GetValueOrDefault(setting) is not { } value ? null
        : value == Setting(setting).Value ? Setting(setting).ValueLabel : "Mantida a sua escolha: " + Setting(setting).Describe(value);

    private static List<CleanCategory> Cleanable(IEnumerable<CleanCategory> all) => all.Where(c => c is { Extended: false, OptIn: false, IsRecycleBin: false } && c.Files.Count > 0).ToList();

    private static List<AutoSuggestion> Suggestions(AutoReading r)
    {
        var list = new List<AutoSuggestion>();
        // Fora do automático: quem tem a gravação ligada provavelmente a escolheu
        var dvr = TweakCatalog.Find("game.dvr")!;
        if (SmartOptimizer.Assess(dvr, r.Context, new[] { dvr.Step }).State == TweakState.Recommended)
            list.Add(new("dvr", "Gravação em segundo plano ligada", "O Windows grava o jogo o tempo todo. Se você não usa os clipes, desligue.", "ms-settings:gaming-gamedvr"));
        if (r.StartupItems > ManyStartupItems)
            list.Add(new("startup", $"{r.StartupItems} programas iniciam com o Windows", "Escolha quais precisam abrir sozinhos. Nada foi desativado.", "startup"));
        if (r.Pagefile == PagefileState.Off) list.Add(new("pagefile", PagefileReading.OffTitle, PagefileReading.OffDetail, "pagefile"));
        return list;
    }

    private static List<string> Preserved(MachineSummary m)
    {
        var list = new List<string>();
        if (m.WslInstalled) list.Add("WSL");
        if (m.DockerInstalled) list.Add("Docker");
        if (m.HyperVInstalled) list.Add("Hyper-V");
        return list;
    }

    // ================= Execução =================

    public async Task<AutoResult> RunAsync(AutoPlan plan, IProgress<AutoProgress>? progress = null, CancellationToken token = default)
    {
        var result = new AutoResult { Suggestions = plan.Suggestions, Preserved = plan.Preserved };
        if (Interlocked.Exchange(ref _running, 1) == 1) { result.Block = new("Já em andamento", "Aguarde a otimização que está rodando.", null); return result; }
        try
        {
            result.AlreadyRight.AddRange(plan.AlreadyRight);
            if (plan.Items.Count == 0) return result;
            if (Blocked() is { } block) { result.Block = block; return result; }
            if (token.IsCancellationRequested)
            {
                result.Cancelled = true;
                result.NotExecuted.AddRange(plan.Items.Select(i => new AutoOutcome(i.Id, i.Name, CancelledText)));
                return result;
            }

            progress?.Report(new(RestoreStep, AutoStepState.Running));
            try { await _system.CreateRestorePointAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                progress?.Report(new(RestoreStep, AutoStepState.Failed));
                result.Block = new("O ponto de restauração não foi criado", ex.Message + "\nNada foi alterado.", "restore");
                return result;
            }
            result.RestorePointCreated = true;
            progress?.Report(new(RestoreStep, AutoStepState.Done));

            await RunTweaksAsync(plan, result, progress, token);
            await RunCleanAsync(plan, result, progress, token);
            await RunNvidiaAsync(plan, result, progress, token);
            await RunDisplayAsync(plan, result, progress, token);
            result.Cancelled = token.IsCancellationRequested;
            Record(result);
            return result;
        }
        finally { Volatile.Write(ref _running, 0); }
    }

    private async Task RunTweaksAsync(AutoPlan plan, AutoResult result, IProgress<AutoProgress>? progress, CancellationToken token)
    {
        var pending = plan.Items.Select(i => TweakCatalog.Find(i.Id)).OfType<TweakDefinition>().Where(t => AllowedTweaks.Contains(t.Id)).ToList();
        if (pending.Count == 0) return;
        void Skip(TweakDefinition t, string why) { result.NotExecuted.Add(new(t.Id, t.Name, why)); progress?.Report(new(t.Id, AutoStepState.Failed)); }
        if (token.IsCancellationRequested) { foreach (var t in pending) Skip(t, CancelledText); return; }

        // O PC pode ter mudado entre a confirmação e agora (Turbo ligado, plano trocado): vale a leitura deste instante
        TweakContext now;
        bool chosen;
        try { (now, chosen) = await Task.Run(() => (_system.Reread(plan.Reading), _system.PriorityChosenInApp())); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { foreach (var t in pending) Skip(t, "Não foi possível ler o estado: " + ex.Message); return; }
        var selected = new List<TweakDefinition>();
        foreach (var t in pending)
        {
            if (t.Id == PriorityId && chosen) { result.AlreadyRight.Add(new(t.Id, t.Name, PriorityKept)); progress?.Report(new(t.Id, AutoStepState.Done)); continue; }
            var state = SmartOptimizer.Assess(t, now, _system.Steps(t.Operation));
            if (state.State == TweakState.Applied) { result.AlreadyRight.Add(new(t.Id, t.Name, state.Detail)); progress?.Report(new(t.Id, AutoStepState.Done)); }
            else if (state.State != TweakState.Recommended) Skip(t, state.Detail);
            else if (t.Id == "power.qrz" && _system.EnergySessionActive()) Skip(t, "O Turbo ou o Modo Jogo está ligado e controla o plano de energia.");
            else selected.Add(t);
        }

        var started = new HashSet<string>();
        var failures = new Dictionary<string, string>();
        foreach (var (operation, steps) in SmartOptimizer.Plan(selected.Select(t => t.Id).ToList()))
        {
            if (token.IsCancellationRequested) break;
            var group = selected.Where(t => t.Operation == operation).ToList();
            using var gate = new StepGate(token, line =>
            {
                if (line.StartsWith("[ETAPA] ", StringComparison.Ordinal) && group.FirstOrDefault(t => t.Step == line[8..].Trim()) is { } begun)
                {
                    started.Add(begun.Id);
                    progress?.Report(new(begun.Id, AutoStepState.Running));
                }
                else if (line.StartsWith("[FALHA] ", StringComparison.Ordinal) && group.FirstOrDefault(t => line[8..].StartsWith(t.Step, StringComparison.Ordinal)) is { } failed)
                    failures[failed.Id] = line[(8 + failed.Step.Length)..].TrimStart(':', ' ');
            });
            try
            {
                await _system.RunScriptAsync(operation, steps, gate, gate.Token);
                foreach (var t in group) started.Add(t.Id); // terminou limpo: todas as etapas pedidas passaram
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Uma operação que falha não impede a outra; quem não chegou a começar fica com o motivo
                foreach (var t in group.Where(t => !started.Contains(t.Id))) failures.TryAdd(t.Id, ex.Message);
            }
        }

        progress?.Report(new(VerifyStep, AutoStepState.Running));
        TweakContext? after = null;
        var unread = "";
        try { after = await Task.Run(() => _system.Reread(plan.Reading)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { unread = ex.Message; }
        foreach (var t in selected)
        {
            if (!started.Contains(t.Id)) { Skip(t, failures.TryGetValue(t.Id, out var why) ? why : CancelledText); continue; }
            var state = after is null ? null : SmartOptimizer.Assess(t, after, _system.Steps(t.Operation));
            var ok = false;
            // Falha informada pelo script pesa mais que a leitura, que olha só parte dos valores
            if (failures.TryGetValue(t.Id, out var failure)) result.NotConfirmed.Add(new(t.Id, t.Name, "O script informou uma falha: " + failure));
            else if (state is null) result.NotConfirmed.Add(new(t.Id, t.Name, "Não conferido: " + unread));
            else if (state.State != TweakState.Applied) result.NotConfirmed.Add(new(t.Id, t.Name, "Estado continua: " + state.Detail));
            else { ok = true; result.Confirmed.Add(new(t.Id, t.Name, ChangedNow(t.Id, state.Detail))); result.RebootNeeded |= t.RequiresReboot; }
            progress?.Report(new(t.Id, ok ? AutoStepState.Done : AutoStepState.Failed));
        }
        progress?.Report(new(VerifyStep, AutoStepState.Done));
    }

    /// <summary>
    /// Cancelar para entre uma etapa e outra do script, nunca no meio de uma: o pedido espera a linha de resultado da
    /// etapa atual. Se ela travar, para à força depois de um tempo (o backup de cada item já está gravado).
    /// </summary>
    private sealed class StepGate : IProgress<string>, IDisposable
    {
        private static readonly Regex StepEnd = new(@"^\s*\[\d+/\d+\]", RegexOptions.Compiled);
        private readonly CancellationTokenSource _stop = new();
        private readonly CancellationTokenRegistration _registration;
        private readonly Action<string> _line;
        private readonly object _lock = new();
        private bool _inStep, _wanted;

        public StepGate(CancellationToken outer, Action<string> line)
        {
            _line = line;
            _registration = outer.Register(() =>
            {
                bool now;
                lock (_lock) { _wanted = true; now = !_inStep; }
                if (now) _stop.Cancel(); else _stop.CancelAfter(TimeSpan.FromSeconds(20));
            });
        }

        public CancellationToken Token => _stop.Token;

        // Chamado direto pela leitura da saída (saída e erro podem chegar juntas), sem passar pela fila da tela
        public void Report(string value)
        {
            bool stop;
            lock (_lock)
            {
                _line(value);
                if (value.StartsWith("[ETAPA] ", StringComparison.Ordinal)) _inStep = true;
                else if (StepEnd.IsMatch(value)) _inStep = false;
                stop = _wanted && !_inStep;
            }
            if (stop) _stop.Cancel();
        }

        public void Dispose() { _registration.Dispose(); _stop.Dispose(); }
    }

    private async Task RunCleanAsync(AutoPlan plan, AutoResult result, IProgress<AutoProgress>? progress, CancellationToken token)
    {
        if (plan.Items.All(i => i.Id != CleanId)) return;
        var name = NameOf(CleanId);
        if (token.IsCancellationRequested) { result.NotExecuted.Add(new(CleanId, name, CancelledText)); return; }
        progress?.Report(new(CleanId, AutoStepState.Running));
        var ok = false;
        try
        {
            var categories = Cleanable(plan.Reading.Clean);
            var done = await _system.CleanAsync(categories, token);
            result.FreedBytes = done.BytesFreed;
            var freed = $"{Megabytes(done.BytesFreed)} MB liberados";
            if (token.IsCancellationRequested) result.NotConfirmed.Add(new(CleanId, name, "A limpeza foi interrompida: " + freed));
            else if (done.Found < categories.Sum(c => c.Files.Count)) result.NotConfirmed.Add(new(CleanId, name, "Parte dos arquivos foi pulada: " + freed));
            else if (done.Removed == 0) result.NotConfirmed.Add(new(CleanId, name, "Os arquivos estão em uso ou mudaram; nenhum foi apagado."));
            else { ok = true; result.Confirmed.Add(new(CleanId, name, freed + Kept(done.Ignored))); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { result.NotConfirmed.Add(new(CleanId, name, ex.Message)); }
        progress?.Report(new(CleanId, ok ? AutoStepState.Done : AutoStepState.Failed));
    }

    /// <summary>O serviço conta junto o que está em uso, o que mudou ou tem menos de 48 h, links e pastas sem acesso.</summary>
    private static string Kept(int count) => count switch { <= 0 => "", 1 => "; 1 item em uso, recente ou protegido foi mantido", _ => $"; {count} itens em uso, recentes ou protegidos foram mantidos" };

    /// <summary>Estado final de um ajuste que acabou de mudar: a leitura do catálogo ("Já ligado") pareceria dizer que nada mudou.</summary>
    private static string ChangedNow(string id, string read) => id switch
    {
        "power.qrz" => "Plano ativo agora.",
        "game.mode" or "gpu.windowed" => "Ligado agora.",
        "cpu.priority" => "O programa em foco tem prioridade agora.",
        "sys.mmcss" => "Valores restaurados agora.",
        "net.deliveryopt" => "Envio pela internet bloqueado agora.",
        "privacy.suggestions" => "Desligados agora.",
        _ => read,
    };

    private async Task RunNvidiaAsync(AutoPlan plan, AutoResult result, IProgress<AutoProgress>? progress, CancellationToken token)
    {
        var wanted = NvidiaItems.Where(n => plan.Items.Any(i => i.Id == n.Id)).ToList();
        if (wanted.Count == 0) return;
        if (token.IsCancellationRequested) { foreach (var n in wanted) result.NotExecuted.Add(new(n.Id, NameOf(n.Id), CancelledText)); return; }
        foreach (var n in wanted) progress?.Report(new(n.Id, AutoStepState.Running));
        try
        {
            // Só o que ainda está no padrão do driver: um valor gravado depois da lista é escolha de alguém
            var before = await Task.Run(_system.ReadNvidia);
            foreach (var n in wanted.ToList())
            {
                if (NvidiaChoice(before, n.Setting) is not { } kept) continue;
                wanted.Remove(n);
                result.AlreadyRight.Add(new(n.Id, NameOf(n.Id), kept));
                progress?.Report(new(n.Id, AutoStepState.Done));
            }
            if (wanted.Count == 0) return;
            var ids = wanted.Select(n => n.Setting).ToList();
            var after = await Task.Run(() => { _system.ApplyNvidia(ids); return _system.ReadNvidia(); });
            foreach (var n in wanted)
            {
                var value = after.GetValueOrDefault(n.Setting);
                var ok = value == Setting(n.Setting).Value;
                (ok ? result.Confirmed : result.NotConfirmed).Add(new(n.Id, NameOf(n.Id), ok ? Setting(n.Setting).ValueLabel : "Estado continua: " + Setting(n.Setting).Describe(value)));
                progress?.Report(new(n.Id, ok ? AutoStepState.Done : AutoStepState.Failed));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            foreach (var n in wanted) { result.NotConfirmed.Add(new(n.Id, NameOf(n.Id), ex.Message)); progress?.Report(new(n.Id, AutoStepState.Failed)); }
        }
    }

    private async Task RunDisplayAsync(AutoPlan plan, AutoResult result, IProgress<AutoProgress>? progress, CancellationToken token)
    {
        if (plan.Items.All(i => i.Id != DisplayId) || plan.Reading.Display is not { } display) return;
        var name = NameOf(DisplayId);
        if (token.IsCancellationRequested) { result.NotExecuted.Add(new(DisplayId, name, CancelledText)); return; }
        if (_system.OnBattery()) { result.NotExecuted.Add(new(DisplayId, name, "O notebook está na bateria.")); return; }
        progress?.Report(new(DisplayId, AutoStepState.Running));
        RefreshRateResult change;
        try { change = await _system.ChangeRefreshRateAsync(display, token); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { change = new(RefreshRateOutcome.Failed, ex.Message); }
        (change.Outcome switch { RefreshRateOutcome.Kept => result.Confirmed, RefreshRateOutcome.Failed => result.NotConfirmed, _ => result.NotExecuted }).Add(new(DisplayId, name, change.Detail));
        progress?.Report(new(DisplayId, change.Outcome == RefreshRateOutcome.Kept ? AutoStepState.Done : AutoStepState.Failed));
    }

    private void Record(AutoResult result)
    {
        var tried = result.Confirmed.Concat(result.NotConfirmed).Select(o => o.Id).ToArray();
        if (tried.Length == 0) return;
        _system.Record(new SmartHistory.Run(DateTime.Now, OptimizationGoal.Custom, tried, result.Confirmed.Select(o => o.Id).ToArray(), result.NotConfirmed.Select(o => o.Id).ToArray())
            { Kind = "auto", FreedBytes = result.FreedBytes });
    }
}
