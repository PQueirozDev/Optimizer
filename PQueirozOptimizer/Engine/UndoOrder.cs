using Microsoft.Win32;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer.Engine;

/// <summary>Valor do registro que uma página (<paramref name="TweakId"/>) e o script podem guardar ao mesmo tempo.</summary>
public sealed record SharedValue(string TweakId, RegistryHive Hive, string Key, string Name)
{
    /// <summary>Única lista. O teste de chaves em comum falha se o script e as páginas dividirem algo que não esteja aqui.</summary>
    public static readonly IReadOnlyList<SharedValue> WithScript = new[]
    {
        new SharedValue(Win32PriorityService.TweakId, RegistryHive.LocalMachine, Win32PriorityService.Key, Win32PriorityService.Name),
    };

    public static string UnreadableId(string file) => "file-" + file;
    /// <summary>Esta fonte é a dona do valor, mesmo quando o arquivo dela não pode ser lido?</summary>
    public bool OwnedBy(string sourceId) => sourceId == TweakId || sourceId == UnreadableId(TweakId + ".json");
    /// <summary>O valor pode estar no backup, mas não se sabe com qual conteúdo: a ordem com qualquer outro fica sem prova.</summary>
    public SavedValue Unread => new(Hive, Key, Name, null, Array.Empty<RegistryData>());
}

/// <summary>
/// Ordem do "Desfazer tudo" quando mais de um backup guarda o mesmo valor do registro. Do mais novo para o mais antigo, para
/// o último a gravar ser o que tem o original. Sem prova da ordem, ninguém do grupo é mexido.
/// </summary>
internal sealed class UndoOrder
{
    public const string UnknownText = "Dois ajustes mudaram este mesmo valor e não dá para provar qual backup guarda o original. Nada foi mexido e os dois backups foram mantidos.";
    public const string WaitingText = "Não foi mexido porque outro ajuste do mesmo valor não voltou. O backup foi mantido.";

    public const string DoubtText = "Os backups deste valor não puderam ser lidos ou mudaram durante a reversão, e não dá para provar qual guarda o original. Este ajuste não foi mexido e o backup dele foi mantido.";

    /// <summary>Uma página (com <see cref="Source"/>) ou uma etapa do script.</summary>
    private sealed class Holder
    {
        public Holder(UndoSource? source, string step, IReadOnlyList<SavedValue> values) { Source = source; Step = step; Values = values; }
        public UndoSource? Source { get; }
        public string Step { get; }
        public IReadOnlyList<SavedValue> Values { get; }
        /// <summary>Conteúdo da etapa quando a ordem foi decidida.</summary>
        public string Raw { get; init; } = "";
        /// <summary>Backup que não foi lido ou que surgiu depois da lista confirmada.</summary>
        public bool Doubtful { get; init; }
        /// <summary>Fora da lista confirmada: só conta para a ordem.</summary>
        public bool Extra { get; init; }
    }

    private readonly List<Holder> _holders = new();
    private readonly Dictionary<Holder, List<Holder>> _groups = new();
    private readonly HashSet<Holder> _failed = new(), _unknown = new(), _doubt = new();
    private readonly HashSet<string> _doubtSteps = new();

    public List<UndoSource> BeforeScript { get; } = new();
    public List<UndoSource> AfterScript { get; } = new();
    public List<UndoSource> Held { get; } = new();

    /// <param name="sources">O que a pessoa confirmou.</param>
    /// <param name="now">As fontes lidas agora; null = não deu para ler.</param>
    public static UndoOrder Of(IReadOnlyList<UndoSource> sources, IReadOnlyList<UndoSource>? now, ScriptBackup script, IReadOnlyList<SharedValue> shared)
    {
        var order = new UndoOrder();
        foreach (var source in sources) order._holders.Add(Page(source, extra: false));
        foreach (var source in (now ?? Array.Empty<UndoSource>()).Where(n => sources.All(s => s.Id != n.Id))) order._holders.Add(Page(source, extra: true));
        var unread = shared.Select(s => s.Unread).ToList();
        if (now is null) order._holders.Add(new(new("", "", "", "", () => new(UndoState.Failed, "")), "", unread) { Doubtful = true, Extra = true });
        if (script.State == ScriptBackupState.Unreadable) order._holders.Add(new(null, UnreadStep, unread) { Doubtful = true });
        foreach (var step in script.Items.GroupBy(i => i.Step)) order._holders.Add(Script(step));
        foreach (var holder in order._holders) if (!order._groups.ContainsKey(holder)) order.Group(holder);
        foreach (var group in order._groups.Values.Distinct().ToList()) order.Sort(group);
        return order;

        Holder Page(UndoSource source, bool extra)
        {
            try { return new(source, "", source.Saved?.Invoke() ?? Array.Empty<SavedValue>()) { Doubtful = extra, Extra = extra }; }
            // Backup que não dá para ler: sem valor em comum, a própria restauração falha e explica
            catch (Exception ex) when (ex is not OutOfMemoryException) { return new(source, "", shared.Where(s => s.OwnedBy(source.Id)).Select(s => s.Unread).ToList()) { Doubtful = true, Extra = extra }; }
        }
    }

    private const string UnreadStep = "\0ilegível";

    private static Holder Script(IGrouping<string, ScriptBackupItem> step) =>
        new(null, step.Key, step.Select(SavedValue.From).OfType<SavedValue>().ToList()) { Raw = string.Join("\n", step.Select(i => i.Raw.GetRawText())) };

    /// <summary>
    /// O script vai trabalhar com o arquivo de agora, não com o que decidiu a ordem. Etapa nova ou diferente que divide um
    /// valor com uma página (ou dividia) deixa a ordem sem prova.
    /// </summary>
    public void Recheck(ScriptBackup now)
    {
        foreach (var step in now.Items.GroupBy(i => i.Step).Select(Script))
        {
            var known = Of(step.Step);
            if (known?.Raw == step.Raw) continue;
            var touched = _holders.Where(h => h.Source is not null && (Share(h, step) || (known is not null && Share(h, known)))).ToList();
            if (touched.Count == 0) continue;
            _doubtSteps.Add(step.Step);
            foreach (var holder in touched.SelectMany(h => _groups[h]).Distinct().ToList()) { _unknown.Add(holder); _doubt.Add(holder); }
        }
    }

    private static bool Share(Holder a, Holder b) => a.Values.Any(v => b.Values.Any(v.SamePlace));

    /// <summary>Todos os ligados por algum valor em comum, direta ou indiretamente.</summary>
    private void Group(Holder first)
    {
        var group = new List<Holder> { first };
        for (var i = 0; i < group.Count; i++) group.AddRange(_holders.Where(h => !group.Contains(h) && Share(h, group[i])).ToList());
        foreach (var holder in group) _groups[holder] = group;
    }

    /// <summary><paramref name="a"/> é provadamente mais antigo que <paramref name="b"/> em todos os valores em comum?</summary>
    private static bool Older(Holder a, Holder b) =>
        a.Values.SelectMany(v => b.Values.Where(v.SamePlace).Select(w => SavedValue.Order(v, w))).ToList() is { Count: > 0 } all && all.All(o => o == BackupOrder.FirstIsOlder);

    private void Sort(List<Holder> group)
    {
        var steps = group.Where(h => h.Source is null).ToList();
        var left = group.Where(h => h.Source is not null).ToList();
        var before = new List<UndoSource>(); var after = new List<UndoSource>();
        var doubtful = group.Count > 1 && group.Any(h => h.Doubtful);
        if (group.Count == 1 && group[0].Extra) return;
        var proven = !doubtful && group.All(a => group.All(b => ReferenceEquals(a, b) || !Share(a, b) || Older(a, b) || Older(b, a)));
        while (proven && left.Count > 0)
        {
            // O mais novo primeiro: ninguém que falta é mais novo que ele
            if (left.FirstOrDefault(h => !left.Any(o => !ReferenceEquals(o, h) && Older(h, o))) is not { } next) { proven = false; break; }
            left.Remove(next);
            var older = steps.Any(s => Older(next, s));
            // O script roda uma vez só: quem precisa dele antes e depois, ou voltaria para antes dele, não tem ordem segura
            if ((older || after.Count > 0) && steps.Any(s => Older(s, next))) { proven = false; break; }
            (older || after.Count > 0 ? after : before).Add(next.Source!);
        }
        if (proven) { BeforeScript.AddRange(before); AfterScript.AddRange(after); return; }
        foreach (var holder in group)
        {
            _unknown.Add(holder);
            if (doubtful) _doubt.Add(holder);
            if (holder is { Source: { } source, Extra: false }) Held.Add(source);
        }
    }

    private Holder Of(UndoSource source) => _holders.First(h => ReferenceEquals(h.Source, source));
    private Holder? Of(string step) => _holders.FirstOrDefault(h => h.Source is null && h.Step == step);

    public IReadOnlyList<SavedValue> ValuesOf(UndoSource source) => Of(source).Values;
    public bool HasOlder(UndoSource source, SavedValue value) => Of(source) is var me && _groups[me].Any(h => !ReferenceEquals(h, me) && h.Values.Any(value.SamePlace) && Older(h, me));

    /// <summary>Este não voltou: os outros do grupo não podem gravar por baixo dele.</summary>
    public void Fail(UndoSource source) => _failed.Add(Of(source));
    public bool Failed(UndoSource source) => _groups[Of(source)].Any(_failed.Contains);
    /// <summary>Por que a ordem ficou sem prova; null = está provada.</summary>
    public string? Problem(UndoSource source) => Problem(Of(source));
    public string? Problem(string step) => _doubtSteps.Contains(step) ? DoubtText : Of(step) is { } holder ? Problem(holder) : null;
    private string? Problem(Holder holder) => _doubt.Contains(holder) ? DoubtText : _unknown.Contains(holder) ? UnknownText : null;
    /// <summary>A etapa do script não pode ser revertida agora.</summary>
    public bool Holds(string step) => Problem(step) is not null || (Of(step) is { } holder && _groups[holder].Any(_failed.Contains));
}
