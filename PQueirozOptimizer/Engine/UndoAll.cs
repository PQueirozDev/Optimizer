using Microsoft.Win32;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer.Engine;

public enum UndoState
{
    Restored,
    /// <summary>Não voltou por escolha da pessoa ou porque não existe mais; não é falha nem conta como restaurado.</summary>
    Informed,
    Failed,
}

public sealed record UndoAnswer(UndoState State, string Detail)
{
    /// <summary>Lê de novo, no fim de tudo, se o que voltou continua lá.</summary>
    public Func<bool>? StillBack { get; init; }
}

/// <summary>Algo com backup próprio que o app sabe restaurar (monitor, NVIDIA, ajustes das páginas).</summary>
public sealed record UndoSource(string Id, string Title, string Detail, string Page, Func<UndoAnswer> Restore)
{
    /// <summary>Valores do registro que este backup guarda, lidos na hora: é como se descobre outro backup do mesmo valor.</summary>
    public Func<IReadOnlyList<SavedValue>>? Saved { get; init; }
}

/// <summary>Algo que o app mudou e só volta pela página dele.</summary>
public sealed record UndoElsewhere(string Title, string Page, string Where);

public sealed record UndoRow(string Title, string Detail, string? Page = null);

public sealed record UndoPlan(ScriptBackup Script, IReadOnlyList<UndoSource> Sources, IReadOnlyList<UndoElsewhere> Elsewhere)
{
    /// <summary>Plano de energia para o qual o script volta; null = o Windows não o tem mais (ou não há plano no backup).</summary>
    public string? PreviousPlan { get; init; }
    public bool ReinstallsOneDrive => Script.Items.Any(i => i.IsOneDrive);
    /// <summary>Ajustes do script que podem voltar, um por etapa.</summary>
    public IReadOnlyList<UndoRow> ScriptRows => Script.Items.Where(i => !i.Irreversible).GroupBy(i => i.Step)
        .Select(g => new UndoRow(UndoAll.RowTitle(g), string.Join(" · ", g.Select(Promise).Distinct()))).ToList();
    private string Promise(ScriptBackupItem item) => item.Type switch
    {
        "OneDrive" => "Será reinstalado",
        "PlanoEnergia" => PreviousPlan is { } name ? "Volta ao plano " + name : "Volta ao plano anterior",
        _ => "Volta ao valor anterior",
    };
    public IReadOnlyList<string> Permanent => Script.Items.Where(i => i.Irreversible).Select(i => i.Label).Where(l => l.Length > 0).Distinct().ToList();
    public bool HasWork => Script.State == ScriptBackupState.Unreadable || Script.Items.Any(i => !i.Irreversible) || Sources.Count > 0;
}

public sealed class UndoResult
{
    public AutoBlock? Block { get; set; }
    public bool Cancelled { get; set; }
    public List<UndoRow> Restored { get; } = new();
    public List<UndoRow> NotRestored { get; } = new();
    public List<UndoRow> Informed { get; } = new();
    public IReadOnlyList<UndoElsewhere> Elsewhere { get; set; } = Array.Empty<UndoElsewhere>();
    public IReadOnlyList<string> Permanent { get; set; } = Array.Empty<string>();
    /// <summary>Só com tudo conferido e nada fora: é a única situação em que a tela diz "tudo voltou".</summary>
    public bool Everything => Block is null && !Cancelled && Restored.Count > 0 && NotRestored.Count == 0 && Informed.Count == 0 && Elsewhere.Count == 0 && Permanent.Count == 0;
}

/// <summary>Acesso ao sistema do "Desfazer tudo". Os testes usam um falso.</summary>
public interface IUndoSystem
{
    bool IsAdministrator { get; }
    bool EnergySessionActive();
    ScriptBackup ReadScriptBackup();
    /// <summary>Reverte o backup do script: inteiro (null) ou só estas etapas. Lança se ele terminou com falhas.</summary>
    Task RunRevertAsync(IReadOnlyList<string>? steps, IProgress<string> output, CancellationToken token);
    /// <summary>O Windows, lido agora, está como antes deste item? Sem leitura, a resposta é não. Pode demorar.</summary>
    bool IsBack(ScriptBackupItem item);
    /// <summary>Valor do registro agora. Lança se não der para ler.</summary>
    RegistryData ReadValue(RegistryHive hive, string key, string name);
    /// <summary>Detalhe técnico que não vai para a tela.</summary>
    void Log(string text);
    /// <summary>Valores que uma página e o script podem guardar ao mesmo tempo.</summary>
    IReadOnlyList<SharedValue> SharedWithScript { get; }
    /// <summary>Nome de um plano de energia que o Windows ainda tem; null se não existe mais.</summary>
    string? PlanName(Guid plan);
    IReadOnlyList<UndoSource> Sources();
    IReadOnlyList<UndoElsewhere> Elsewhere();
}

/// <summary>
/// "Desfazer tudo": usa só os backups que já existem, um de cada vez, e confere cada um. O que não tem volta segura
/// aparece com o caminho da página dele, nunca como desfeito.
/// </summary>
public sealed class UndoAll
{
    private readonly IUndoSystem _system;
    private int _running;
    public UndoAll(IUndoSystem system) => _system = system;

    internal static string StepTitle(string step) =>
        step.Length == 0 ? "Ajustes de versões anteriores" : TweakCatalog.All.FirstOrDefault(t => t.Step == step)?.Name ?? step;

    internal static string RowTitle(IGrouping<string, ScriptBackupItem> group) => group.Any(i => i.IsOneDrive) ? "OneDrive" : StepTitle(group.Key);

    public UndoPlan Read()
    {
        var script = _system.ReadScriptBackup();
        var before = script.Items.FirstOrDefault(i => i.Type == "PlanoEnergia");
        return new(script, _system.Sources(), _system.Elsewhere())
            { PreviousPlan = before is not null && before.Raw.TryGetProperty("GuidAnterior", out var id) && Guid.TryParse(id.ToString(), out var plan) ? _system.PlanName(plan) : null };
    }

    public AutoBlock? Blocked()
    {
        if (!_system.IsAdministrator) return new("Abra como administrador", "O Windows só deixa devolver os valores com permissão de administrador. Nada foi alterado.", null);
        if (_system.EnergySessionActive()) return new("Desligue o Turbo ou o Modo Jogo antes", "Eles guardam o plano de energia e os serviços e trocariam tudo de novo ao terminar. Nada foi alterado.", "turbo");
        return null;
    }

    public async Task<UndoResult> RunAsync(UndoPlan plan, IProgress<string>? progress = null, CancellationToken token = default)
    {
        var result = new UndoResult { Elsewhere = plan.Elsewhere, Permanent = plan.Permanent };
        if (Interlocked.Exchange(ref _running, 1) == 1) { result.Block = new("Já em andamento", "Aguarde a reversão que está rodando.", null); return result; }
        try
        {
            if (Blocked() is { } block) { result.Block = block; return result; }
            var order = await Task.Run(() =>
            {
                IReadOnlyList<UndoSource>? now = null;
                try { now = _system.Sources(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { _system.Log("Desfazer tudo: " + ex.Message); }
                return UndoOrder.Of(plan.Sources, now, _system.ReadScriptBackup(), _system.SharedWithScript);
            });
            var restored = new List<(UndoSource Source, UndoAnswer Answer)>();
            foreach (var source in order.Held) result.NotRestored.Add(new(source.Title, order.Problem(source) ?? UndoOrder.UnknownText, source.Page));
            foreach (var source in order.BeforeScript) await RestoreAsync(source);
            await RevertScriptAsync(plan, order, result, progress, token);
            if (order.AfterScript.Count > 0)
            {
                // O backup da página guarda o original: só é usado (e apagado) depois que o do script saiu do caminho
                var left = await Task.Run(_system.ReadScriptBackup);
                foreach (var source in order.AfterScript)
                    if (left.State == ScriptBackupState.Unreadable || left.Items.Select(SavedValue.From).OfType<SavedValue>().Any(v => order.ValuesOf(source).Any(v.SamePlace))) order.Fail(source);
                foreach (var source in order.AfterScript) await RestoreAsync(source);
            }
            await RecheckAsync(plan, order, restored, result);
            result.Cancelled = token.IsCancellationRequested;
            return result;

            async Task RestoreAsync(UndoSource source)
            {
                if (token.IsCancellationRequested) { order.Fail(source); result.NotRestored.Add(new(source.Title, "Cancelado antes de começar.", source.Page)); return; }
                if (order.Problem(source) is { } doubt) { result.NotRestored.Add(new(source.Title, doubt, source.Page)); return; }
                if (order.Failed(source)) { result.NotRestored.Add(new(source.Title, UndoOrder.WaitingText, source.Page)); return; }
                progress?.Report(source.Title);
                UndoAnswer answer;
                try { answer = await Task.Run(source.Restore); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { answer = new(UndoState.Failed, ex.Message); }
                if (answer.State == UndoState.Restored) restored.Add((source, answer)); else order.Fail(source);
                var row = new UndoRow(source.Title, answer.Detail, answer.State == UndoState.Restored ? null : source.Page);
                (answer.State switch { UndoState.Restored => result.Restored, UndoState.Informed => result.Informed, _ => result.NotRestored }).Add(row);
            }
        }
        finally { Volatile.Write(ref _running, 0); }
    }

    /// <summary>
    /// A lista confirmada foi lida antes: o que mudou até aqui (outra página, outro programa) também conta, senão a tela
    /// diria "tudo voltou" com um backup ainda pendente.
    /// </summary>
    private async Task RecheckAsync(UndoPlan plan, UndoOrder order, List<(UndoSource Source, UndoAnswer Answer)> restored, UndoResult result)
    {
        // O backup ter saído não prova nada: outro ajuste pode ter gravado por cima depois
        foreach (var (source, answer) in restored)
            if (!await Task.Run(() => StillBack(source, answer, order)) && result.Restored.RemoveAll(r => r.Title == source.Title) > 0)
                result.NotRestored.Add(new(source.Title, "O valor lido depois não é o anterior.", source.Page));
        try
        {
            var (sources, elsewhere) = await Task.Run(() => (_system.Sources(), _system.Elsewhere()));
            result.Elsewhere = elsewhere;
            foreach (var source in sources)
            {
                var known = plan.Sources.Any(s => s.Id == source.Id);
                if (!known) result.NotRestored.Add(new(source.Title, "Mudou depois da lista; abra o Desfazer tudo de novo.", source.Page));
                else if (result.Restored.RemoveAll(r => r.Title == source.Title) > 0) result.NotRestored.Add(new(source.Title, "Não voltou; continua no backup.", source.Page));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { result.NotRestored.Add(new("Conferência final", ex.Message, "history")); }
    }

    private bool StillBack(UndoSource source, UndoAnswer answer, UndoOrder order)
    {
        try
        {
            // Valor que um backup mais antigo também guarda: quem mostra o resultado é ele, com o original
            foreach (var value in order.ValuesOf(source).Where(v => !order.HasOlder(source, v)))
                if (value.Before is not { } before || !before.Same(_system.ReadValue(value.Hive, value.Key, value.Name)))
                {
                    _system.Log($"Desfazer tudo: {source.Title}: {value.Key} {value.Name} não está como antes");
                    return false;
                }
            return answer.StillBack?.Invoke() ?? true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _system.Log($"Desfazer tudo: {source.Title}: {ex.Message}"); return false; } // sem leitura, não está conferido
    }

    private async Task RevertScriptAsync(UndoPlan plan, UndoOrder order, UndoResult result, IProgress<string>? progress, CancellationToken token)
    {
        // Lido agora, não na confirmação: é com este arquivo que o script vai trabalhar
        var before = _system.ReadScriptBackup();
        if (before.State == ScriptBackupState.Unreadable)
        {
            result.NotRestored.Add(new("Backup das otimizações", "O backup não pôde ser lido e foi mantido: " + before.Problem, "history"));
            return;
        }
        order.Recheck(before);
        result.Permanent = result.Permanent.Concat(before.Items.Where(i => i.Irreversible && i.Label.Length > 0).Select(i => i.Label)).Distinct().ToList();
        // Item da lista confirmada que já saiu do backup: não há o que o script faça, mas ainda precisa ser conferido
        var pending = before.Items.Where(i => !i.Irreversible).ToList();
        var items = pending.Concat(plan.Script.Items.Where(i => !i.Irreversible && pending.All(p => !p.Key.Equals(i.Key, StringComparison.OrdinalIgnoreCase)))).ToList();
        if (items.Count == 0) return;
        if (token.IsCancellationRequested)
        {
            foreach (var g in items.GroupBy(i => i.Step)) result.NotRestored.Add(new(RowTitle(g), "Cancelado antes de começar.", "history"));
            return;
        }

        // Etapa com um valor em disputa: fica inteira no backup, porque o script reverte por etapa
        foreach (var g in items.Where(i => order.Holds(i.Step)).GroupBy(i => i.Step).ToList())
            result.NotRestored.Add(new(RowTitle(g), order.Problem(g.Key) ?? UndoOrder.WaitingText, "history"));
        IReadOnlyList<string>? steps = null;
        if (before.Items.Any(i => order.Holds(i.Step)))
        {
            steps = before.Items.Select(i => i.Step).Where(s => !order.Holds(s)).Distinct().ToList();
            pending = pending.Where(i => !order.Holds(i.Step)).ToList();
        }
        items = items.Where(i => !order.Holds(i.Step)).ToList();
        if (items.Count == 0) return;

        progress?.Report("Ajustes do Windows");
        const string ignoredMark = "[IGNORADO] Item de backup nao reconhecido ou fora da lista permitida: ";
        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? error = null;
        try
        {
            if (pending.Count > 0) await _system.RunRevertAsync(steps, new Lines(line =>
            {
                if (line.StartsWith(ignoredMark, StringComparison.Ordinal)) lock (ignored) ignored.Add(line[ignoredMark.Length..].TrimEnd());
            }), token);
        }
        catch (OperationCanceledException) { error = "A reversão foi interrompida; o backup continua guardado."; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { error = ex.Message; }

        // O código de saída não basta: vale o que restou no arquivo e o que o Windows mostra agora
        var after = _system.ReadScriptBackup();
        var back = await Task.Run(() => items.Where(Confirmed).ToHashSet());
        bool Confirmed(ScriptBackupItem item)
        {
            try { return _system.IsBack(item); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return false; } // sem leitura, não está conferido
        }
        var left = after.Items.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? Problem(ScriptBackupItem item)
        {
            if (ignored.Contains(item.Key)) return "Fora da lista que o app pode restaurar; uma cópia do backup foi guardada.";
            if (after.State == ScriptBackupState.Unreadable) return "O backup não pôde ser conferido depois: " + after.Problem;
            if (left.Contains(item.Key)) return error ?? "Não voltou; continua no backup.";
            return back.Contains(item) ? null : item.IsOneDrive ? "Não foi encontrado no Windows depois da reinstalação." : "O valor lido depois não é o anterior.";
        }
        foreach (var group in items.GroupBy(i => i.Step))
        {
            var problems = group.Select(i => (Item: i, Why: Problem(i))).Where(p => p.Why != null).ToList();
            if (problems.Count == 0) result.Restored.Add(new(RowTitle(group), string.Join(" · ", group.Select(i => i.IsOneDrive ? "Reinstalado e conferido" : "Valor anterior conferido").Distinct())));
            else
            {
                result.NotRestored.Add(new(RowTitle(group), string.Join("\n", problems.Select(p => p.Why).Distinct()), "history"));
                foreach (var p in problems) _system.Log($"Desfazer tudo: {RowTitle(group)}: {p.Item.Key}: {p.Why}");
            }
        }
    }

    private sealed class Lines : IProgress<string>
    {
        private readonly Action<string> _line;
        public Lines(Action<string> line) => _line = line;
        public void Report(string value) => _line(value);
    }
}
