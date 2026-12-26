using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

/// <summary>
/// O mesmo valor do registro guardado por dois backups (página e script). Usa o armazenamento de verdade e grava numa chave
/// de teste do usuário, única por processo; o "script" é um falso que guarda e devolve como o de verdade.
/// </summary>
internal static class SharedBackupTests
{
    const string Name = "Win32PrioritySeparation", Step = "Priorizando CPU para o jogo em foco";
    static readonly string Key = @"Software\PQO-Verificacao-Ordem-" + Environment.ProcessId;

    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    sealed class Pc : IUndoSystem
    {
        readonly string _dir, _json;
        public readonly RegistryTweakStore Store;
        public bool Stamps = true, ScriptFails;
        public int Reverts;
        public Action? AfterScript;
        public List<string> Logged = new();

        public Pc(string root, int? original)
        {
            _dir = Path.Combine(root, "ordem"); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); Directory.CreateDirectory(_dir);
            _json = Path.Combine(_dir, "script.json"); Store = new(Path.Combine(_dir, "tweaks"));
            Set(original);
        }

        public static int? Now { get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) as int?; } }
        public static void Set(int? value) { using var k = Registry.CurrentUser.CreateSubKey(Key); if (value is { } v) k.SetValue(Name, v, RegistryValueKind.DWord); else k.DeleteValue(Name, false); }
        public bool HasPage(string id = Win32PriorityService.TweakId) => File.Exists(PageFile(id));
        public bool HasScript => ReadScriptBackup().Items.Any(i => i.Label == Name);
        string PageFile(string id) => Path.Combine(_dir, "tweaks", id + ".json");

        public Pc Page(int value, string id = Win32PriorityService.TweakId) { Store.Apply(id, id, new[] { new RegistryWrite(RegistryHive.CurrentUser, Key, Name, RegistryValueKind.DWord, value) }); return this; }

        /// <summary>Backup como as versões 4.x gravavam: sem o momento da leitura e só com o último valor.</summary>
        public Pc OldPage()
        {
            var json = JsonNode.Parse(File.ReadAllText(PageFile(Win32PriorityService.TweakId)))!;
            foreach (var e in json["Entries"]!.AsArray()) foreach (var p in new[] { "CapturedAt", "Past", "PastComplete" }) e!.AsObject().Remove(p);
            File.WriteAllText(PageFile(Win32PriorityService.TweakId), json.ToJsonString());
            return this;
        }

        public Pc Script(int value = 38, bool finished = true, string step = Step)
        {
            var items = File.Exists(_json) ? JsonNode.Parse(File.ReadAllText(_json))!["Itens"]!.AsArray() : new JsonArray();
            if (items.FirstOrDefault(i => (string?)i!["Nome"] == Name) is not JsonObject item)
            {
                item = new JsonObject { ["Tipo"] = "Registro", ["Etapa"] = step, ["Caminho"] = @"HKCU:\" + Key, ["Nome"] = Name, ["Existia"] = Now is not null, ["ValorAnterior"] = Now, ["TipoAnterior"] = Now is null ? null : "DWord" };
                if (Stamps) item["CapturadoEm"] = DateTime.UtcNow.Ticks;
                items.Add(item);
            }
            foreach (var p in new[] { "AplicadoExiste", "ValorAplicado", "TipoAplicado" }) item.Remove(p);
            Set(value);
            if (finished) { item["AplicadoExiste"] = true; item["ValorAplicado"] = value; item["TipoAplicado"] = "DWord"; }
            Save(items);
            return this;
        }

        /// <summary>Outra etapa, sem nada em comum.</summary>
        public Pc Other() { var items = JsonNode.Parse(File.ReadAllText(_json))!["Itens"]!.AsArray(); items.Add(new JsonObject { ["Tipo"] = "Registro", ["Etapa"] = "Outra", ["Caminho"] = @"HKCU:\" + Key, ["Nome"] = "outro", ["Existia"] = false }); Save(items); return this; }

        void Save(JsonArray items) => File.WriteAllText(_json, new JsonObject { ["Nome"] = "Teste", ["Data"] = "x", ["Itens"] = items.DeepClone() }.ToJsonString());

        public bool IsAdministrator => true;
        public bool EnergySessionActive() => false;
        /// <summary>O que acontece em cada leitura do backup do script (1 = lista, 2 = ordem, 3 = logo antes do script).</summary>
        public Func<int, ScriptBackup?>? OnRead;
        public int Reads;
        public static readonly ScriptBackup Locked = new(ScriptBackupState.Unreadable, Array.Empty<ScriptBackupItem>(), "em uso");
        public ScriptBackup ReadScriptBackup() => OnRead?.Invoke(++Reads) ?? ScriptBackup.Read(_json);
        public IReadOnlyList<SharedValue> SharedWithScript { get; } = new[] { new SharedValue(Win32PriorityService.TweakId, RegistryHive.CurrentUser, Key, Name) };
        public string PagePath => PageFile(Win32PriorityService.TweakId);
        /// <summary>Um ajuste de página sem nada em comum com o script.</summary>
        public Pc Unrelated() { Store.Apply("svchost-split", "svchost", new[] { new RegistryWrite(RegistryHive.CurrentUser, Key, "avulso", RegistryValueKind.DWord, 1) }); return this; }
        public static bool UnrelatedBack { get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("avulso") is null; } }
        public bool IsBack(ScriptBackupItem item) => ScriptTweakDrift.IsBack(item.Raw);
        public RegistryData ReadValue(RegistryHive hive, string key, string name) => RegistryData.Read(hive, key, name);
        public void Log(string text) => Logged.Add(text);
        public string? PlanName(Guid plan) => null;
        public IReadOnlyList<UndoElsewhere> Elsewhere() => Array.Empty<UndoElsewhere>();
        public IReadOnlyList<UndoSource> Sources() => Store.ListUnreadable().Select(f => new UndoSource(SharedValue.UnreadableId(f), f, "", "history", () => new(UndoState.Failed, "ilegível")) { Saved = () => throw new InvalidDataException(f) }).Concat(Store.List("").Select(t =>
        {
            var source = LiveAutoSystem.RegistrySource(Store, t, () => Store.Revert(t.Id, (_, _, _) => true), (_, text) => Logged.Add(text));
            return source with { Saved = () => source.Saved!().Select(v => v with { Possible = Win32PriorityService.PossibleValues }).ToList() };
        })).ToList();

        public Task RunRevertAsync(IReadOnlyList<string>? steps, IProgress<string> output, CancellationToken token)
        {
            Reverts++;
            if (ScriptFails) throw new InvalidOperationException("A execução terminou com falhas (código 1). Consulte o Histórico para alterações parciais.");
            var keep = new JsonArray();
            foreach (var item in JsonNode.Parse(File.ReadAllText(_json))!["Itens"]!.AsArray())
            {
                if (steps is not null && !steps.Contains((string?)item!["Etapa"] ?? "")) { keep.Add(item!.DeepClone()); continue; }
                if ((string?)item!["Nome"] == Name) Set((bool)item["Existia"]! ? (int)item["ValorAnterior"]! : null);
            }
            if (keep.Count > 0) Save(keep); else File.Delete(_json);
            AfterScript?.Invoke();
            return Task.CompletedTask;
        }

        public UndoResult Undo(CancellationToken token = default) { var u = new UndoAll(this); return u.RunAsync(u.Read(), null, token).GetAwaiter().GetResult(); }
    }

    public static void Run(string root)
    {
        try
        {
            Orders(root);
            Interrupted(root);
            Unread(root);
            CommonKeys();
            Power(root);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            if (Directory.Exists(Path.Combine(root, "ordem"))) Directory.Delete(Path.Combine(root, "ordem"), true);
        }
        Check(Registry.CurrentUser.OpenSubKey(Key) is null, "Backups em comum: a chave de teste foi apagada");
    }

    static void Orders(string root)
    {
        void Back(Pc pc, int? original, string name)
        {
            var result = pc.Undo();
            Check(result.Everything && Pc.Now == original && !pc.HasPage() && !pc.HasScript, $"Desfazer, {name}: volta ao original ({original?.ToString() ?? "sem valor"}) e só então os backups saem");
        }
        void Kept(Pc pc, string name)
        {
            var now = Pc.Now;
            var result = pc.Undo();
            Check(!result.Everything && Pc.Now == now && pc.HasPage() && pc.HasScript, $"Desfazer, {name}: o valor não é tocado e os dois backups ficam");
            Check(result.NotRestored.Count == 2 && result.NotRestored.All(r => r.Detail.StartsWith("Dois ajustes mudaram este mesmo valor", StringComparison.Ordinal)) && result.NotRestored.Select(r => r.Page).OrderBy(p => p).SequenceEqual(new[] { "gaming", "history" }),
                $"Desfazer, {name}: aparece como não restaurado, com o motivo e o caminho");
        }
        Pc New(int? original) => new(root, original);

        Back(New(2).Page(0x2A).Script(), 2, "página antes do script");
        Back(New(24).Script().Page(0x2A), 24, "script antes da página");
        Back(New(null).Page(0x28).Script(), null, "página antes do script, sem valor original");
        Back(New(2).Page(0x2A).Script().Page(0x16), 2, "página, script e página de novo");
        Back(New(2).Page(0x28).Script().Page(0x2A).Script().Page(0x18).Page(0x16), 2, "várias trocas, com o script no meio");
        Back(New(24).Script().Page(0x2A).Script().Page(0x16), 24, "script antes, com mudanças repetidas");
        // Os valores são os mesmos nas duas ordens: só o momento da primeira leitura separa
        Back(New(38).Page(0x18).Script().Page(0x2A), 38, "valores que servem para as duas ordens, página antes");
        Back(New(0x18).Script().Page(0x18), 0x18, "valores que servem para as duas ordens, script antes");

        Pc Old(int? original) { var pc = New(original); pc.Stamps = false; return pc; }
        Back(Old(2).Page(0x2A).OldPage().Script(), 2, "backups antigos, página antes");
        Back(Old(26).Script().Page(0x2A).OldPage(), 26, "backups antigos, script antes");
        Back(Old(2).Page(0x2A).Script().Page(0x16), 2, "backup antigo do script e mudança repetida na página");
        Back(Old(2).Page(0x2A).OldPage().Script().Page(0x16), 2, "backup antigo da página, mudado de novo nesta versão");
        Kept(Old(2).Page(0x2A).Script().Page(0x16).OldPage(), "backups antigos com mudança repetida");
        Kept(Old(38).Page(0x18).Script().Page(0x2A).OldPage(), "backups antigos com valores que servem para as duas ordens");
        Kept(Old(2).Page(0x2A).Script(finished: false), "script interrompido antes de anotar o que gravou");

        var mixed = Old(2).Page(0x2A).Script().Page(0x16).OldPage().Other();
        var partial = mixed.Undo();
        Check(partial.Restored.Single().Title == "Outra" && partial.NotRestored.Count == 2 && Pc.Now == 0x16 && mixed.HasPage() && mixed.HasScript, "Desfazer com uma etapa em disputa: as outras etapas do script voltam");

        // Duas páginas com o mesmo valor (dois jogos com o mesmo nome de arquivo)
        var twins = New(null).Page(3, "jogo-a").Page(3, "jogo-b");
        Check(twins.Undo().Everything && Pc.Now is null, "Desfazer: dois perfis de jogo com o mesmo valor também voltam ao original");
        var moved = New(2).Page(0x2A); moved.Script().AfterScript = () => Pc.Set(7);
        Check(moved.Undo().NotRestored.Count == 1, "Desfazer: script que não devolveu o valor esperado aparece como não restaurado");
    }

    static void Interrupted(string root)
    {
        var pc = new Pc(root, 2).Page(0x2A).Script(); pc.ScriptFails = true;
        var result = pc.Undo();
        Check(!result.Everything && pc.HasPage() && pc.HasScript && Pc.Now == 38 && result.NotRestored.Count == 2, "Script falha no meio, página antes: o original continua guardado na página");
        pc.ScriptFails = false;
        Check(pc.Undo().Everything && Pc.Now == 2, "Script falha no meio, página antes: a segunda tentativa volta ao original");
        pc = new Pc(root, 24).Script().Page(0x2A); pc.ScriptFails = true;
        result = pc.Undo();
        Check(!result.Everything && pc.HasScript && !pc.HasPage(), "Script falha no meio, script antes: o original continua guardado no script");
        pc.ScriptFails = false;
        Check(pc.Undo().Everything && Pc.Now == 24, "Script falha no meio, script antes: a segunda tentativa volta ao original");
        pc = new Pc(root, 2).Page(0x2A).Script();
        Check(pc.Undo(new CancellationToken(true)).Cancelled && pc.HasPage() && pc.HasScript && Pc.Now == 38 && pc.Reverts == 0, "Desfazer cancelado com backups em comum: nada é mexido");
    }

    /// <summary>Backup que não dá para ler, ou que muda entre a leitura da ordem e a do script: a ordem fica sem prova.</summary>
    static void Unread(string root)
    {
        static bool Doubt(UndoResult r, int rows) => !r.Everything && r.NotRestored.Count(n => n.Detail == UndoOrder.DoubtText) == rows;
        Pc First() => new Pc(root, 2).Page(0x28).Script().Unrelated();

        foreach (var (locked, name) in new[] { (new[] { 1, 2, 3, 4, 5, 6 }, "sempre"), (new[] { 2 }, "só na leitura da ordem"), (new[] { 1, 2 }, "até a leitura da ordem") })
        {
            var pc = First(); pc.OnRead = n => locked.Contains(n) ? Pc.Locked : null;
            var result = pc.Undo();
            Check(!result.Everything && result.NotRestored.Any(r => r.Detail == UndoOrder.DoubtText && r.Page == "gaming") && Pc.Now == 38 && pc.HasPage(), $"Script ilegível ({name}): o valor em comum não é tocado e o backup da página fica, com o motivo");
            Check(result.Restored.Any(r => r.Title == "svchost") && Pc.UnrelatedBack, $"Script ilegível ({name}): os outros ajustes de página voltam");
            pc.OnRead = null;
            Check(pc.HasScript && pc.Undo().Everything && Pc.Now == 2, $"Script ilegível ({name}): a segunda tentativa volta ao original");
        }

        var late = First(); late.OnRead = n => n >= 3 ? Pc.Locked : null;
        var r = late.Undo();
        Check(!r.Everything && Pc.Now == 38 && late.HasPage() && late.Reverts == 0, "Script que fica ilegível depois da leitura da ordem: nada do valor em comum é tocado");
        late.OnRead = null;
        Check(late.Undo().Everything && Pc.Now == 2, "Script que fica ilegível depois da leitura da ordem: a segunda tentativa volta ao original");

        // O script passa a guardar o valor entre as duas leituras
        var fresh = new Pc(root, 2).Page(0x28); fresh.Script(step: "Outra"); var older = fresh.ReadScriptBackup();
        fresh.Script(value: 42, step: "Outra");
        fresh.OnRead = n => n <= 2 ? older : null;
        r = fresh.Undo();
        Check(Doubt(r, 2) && Pc.Now == 42 && fresh.HasPage() && fresh.HasScript && fresh.Reverts == 0, "Item do script que muda entre as duas leituras: ordem não provada, os dois backups ficam");
        fresh = new Pc(root, 24).Page(0x28).Script(); fresh.OnRead = n => n <= 2 ? new(ScriptBackupState.None, Array.Empty<ScriptBackupItem>()) : null;
        r = fresh.Undo();
        Check(!r.Everything && fresh.HasScript && fresh.Reverts == 0 && r.NotRestored.Any(n => n.Detail == UndoOrder.DoubtText), "Item do script que surge depois da leitura da ordem: não é revertido e aparece como não restaurado");

        // O contrário: o backup da página é que não pode ser lido, ou surge depois da lista
        var page = new Pc(root, 24).Script().Page(0x2A); var good = File.ReadAllText(page.PagePath); File.WriteAllText(page.PagePath, "{ cortado");
        Check(Doubt(page.Undo(), 2) && Pc.Now == 0x2A && page.HasScript && page.Reverts == 0, "Página ilegível: o script não reverte o valor em comum");
        File.WriteAllText(page.PagePath, good);
        Check(page.Undo().Everything && Pc.Now == 24, "Página ilegível: quando volta a ser lida, o resultado é o original");
        var added = new Pc(root, 24).Script(); var undo = new UndoAll(added); var plan = undo.Read(); added.Page(0x2A);
        r = undo.RunAsync(plan).GetAwaiter().GetResult();
        Check(Doubt(r, 1) && r.NotRestored.Count == 2 && Pc.Now == 0x2A && added.HasScript && added.HasPage(), "Página mudada depois da lista: o valor em comum não é tocado");
        Check(added.Undo().Everything && Pc.Now == 24, "Página mudada depois da lista: a nova tentativa volta ao original");
    }

    static string Repo(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Path.Combine(dir.FullName, relative) is var path && (File.Exists(path) || Directory.Exists(path))) return path;
        throw new FileNotFoundException(relative);
    }

    /// <summary>
    /// Falha quando surge um valor em comum entre o script e as páginas: confira se as duas ordens voltam ao original e só
    /// então acrescente em <see cref="SharedValue.WithScript"/>.
    /// </summary>
    static void CommonKeys()
    {
        const string exe = @"C:\Jogos\Exemplo\jogo.exe", nic = "{00000000-0000-0000-0000-000000000000}";
        var owners = new Dictionary<string, Func<RegistryHive, string, string, bool>>
        {
            ["Win32 Priority"] = Win32PriorityService.Owns, ["svchost"] = GamingService.OwnsSvchost, ["Rede"] = NetworkService.OwnsLatency,
            ["Aplicativos"] = AppOptimizerService.OwnsAnyPolicy, ["Perfil de jogo"] = (h, k, n) => GamingService.OwnsGameProfile(exe, h, k, n),
        };
        Check(owners["Rede"](RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + nic, "TCPNoDelay") && owners["Aplicativos"](RegistryHive.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled"), "Chaves em comum: os donos conferidos são os de verdade");
        // Quem grava pelo RegistryTweakStore: um serviço novo precisa entrar na lista acima
        var writers = Directory.EnumerateFiles(Repo("PQueirozOptimizer"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\b_?(tweaks|store|registryTweaks)\.Apply\(|RegistryTweakStore\([^)]*\)\.Apply\(").Select(_ => Path.GetFileName(f))).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Check(writers.SequenceEqual(new[] { "AppOptimizerService.cs", "GamingService.cs", "GamingService.cs", "NetworkService.cs", "Win32PriorityService.cs" }), "Chaves em comum: todo serviço que guarda valores do registro está na conferência (" + string.Join(", ", writers) + ")");

        // Todo caminho e todo nome que aparecem no script, combinados: inclui os que passam por variável ou função
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Otimizador_de_PC.ps1"));
        var allowed = Regex.Match(script, @"\$script:RegistroPermitido = @\((.*?)\n\)", RegexOptions.Singleline).Groups[1].Value;
        var paths = Regex.Matches(allowed, "\"(HK(?:LM|CU)):\\\\([^\"]+)\"").Select(m => (Hive: m.Groups[1].Value == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, Key: m.Groups[2].Value)).ToList();
        var names = Regex.Matches(script, "[\"']([A-Za-z][A-Za-z0-9 _-]{2,60})[\"']").Select(m => m.Groups[1].Value).Concat(Regex.Matches(script, @"(?m)^\s*([A-Za-z]\w{2,60})\s*=").Select(m => m.Groups[1].Value)).ToHashSet();
        Check(paths.Count > 40 && names.Contains(Name) && names.Contains("SystemResponsiveness"), "Chaves em comum: a lista permitida do script foi lida");
        var common = owners.SelectMany(o => paths.SelectMany(p => names.Where(n => o.Value(p.Hive, p.Key, n)).Select(n => $@"{p.Hive}\{p.Key} {n}"))).OrderBy(c => c, StringComparer.Ordinal).ToList();
        Check(common.Count > 0 && common.SequenceEqual(SharedValue.WithScript.Select(s => $@"{s.Hive}\{s.Key} {s.Name}").OrderBy(c => c, StringComparer.Ordinal)), "Chaves em comum entre o script e as páginas: exatamente as da lista usada pelo Desfazer tudo (" + string.Join("; ", common) + ")");
        // Os padrões com curinga do script (MSI, tarefas multimídia, ULPS) têm nomes que nenhuma página grava
        var patterns = Regex.Match(script, @"\$script:RegistroPermitidoPadroes = @\((.*?)\n\)", RegexOptions.Singleline).Groups[1].Value;
        var wild = Regex.Matches(patterns, @"Nomes = @\(([^)]*)\)").SelectMany(m => Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"")).Select(m => m.Groups[1].Value).ToList();
        Check(wild.Count > 5 && !wild.Intersect(new[] { Name, "SvcHostSplitThresholdInKB", "TcpAckFrequency", "TCPNoDelay", "BackgroundModeEnabled", "StartupBoostEnabled", "CpuPriorityClass" }).Any(), "Chaves em comum: os padrões com curinga do script não alcançam valores das páginas");
    }

    static void Power(string root)
    {
        var path = Path.Combine(root, "ordem", "plano.json");
        bool Leaves(string? guid) { File.WriteAllText(path, JsonSerializer.Serialize(new { Itens = guid is null ? Array.Empty<object>() : new object[] { new { Tipo = "PlanoEnergia", Etapa = "Plano", GuidAnterior = guid } } })); return LiveAutoSystem.LeavesQrz(ScriptBackup.Read(path)); }
        Check(Leaves("381b4222-f694-41f0-9685-ff5bb260df2e") && !Leaves(null), "Plano de energia: o script devolve o plano original quando ele veio antes");
        Check(!Leaves(PowerPlanService.QrzGuid.ToString()), "Plano de energia: se o Modo Jogo ativou o Qrz antes do script, o caminho é o Modo Jogo e não \"tudo voltou\"");
    }
}
