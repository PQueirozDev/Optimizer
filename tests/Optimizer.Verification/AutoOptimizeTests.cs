using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

/// <summary>"Otimizar agora", "Desfazer tudo", taxa do monitor, gravação em segundo plano e paginação, sempre com um sistema falso.</summary>
internal static class AutoOptimizeTests
{
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    const RegistryHive User = RegistryHive.CurrentUser, Machine = RegistryHive.LocalMachine;
    const string Dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR", GameBar = @"Software\Microsoft\GameBar", Content = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    const string Multimedia = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    const long Gb = 1024L * 1024 * 1024;

    sealed class FakeState : ISystemState
    {
        public Dictionary<string, object> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
        public object? Registry(RegistryHive hive, string key, string name) => Values.TryGetValue($"{hive}\\{key}\\{name}", out var v) ? v : null;
        public IReadOnlyList<string> SubKeys(RegistryHive hive, string key) => Array.Empty<string>();
        public int? ServiceStart(string name) => null;
        public Guid? ActivePowerPlan { get; set; } = Balanced;
        public IReadOnlySet<string>? AppxPackages => null;
        public IReadOnlyDictionary<string, bool>? TaskEnabled => null;
        public bool OneDriveInstalled => false;
        public FakeState Set(RegistryHive hive, string key, string name, object value) { Values[$"{hive}\\{key}\\{name}"] = value; return this; }
    }

    internal static MachineSummary Pc(bool laptop = false, bool x3d = false, bool turbo = false, bool session = false, bool dev = false, string? disk = "SSD") =>
        new("CPU de exemplo", "GPU de exemplo", "1.0", 16, "500 GB", "Placa", "Windows 11", 26200, "Equilibrado", laptop, dev, dev, dev, dev, session, x3d) { SystemDiskType = disk, TurboActive = turbo };

    internal static CleanCategory Temp(string name, long bytes, bool extended = false, bool optIn = false) =>
        new(name, @"C:\Exemplo\Temp", new[] { new CleanFile(@"C:\Exemplo\Temp\a.tmp", bytes / 2, DateTime.UtcNow.AddDays(-9)), new CleanFile(@"C:\Exemplo\Temp\b.tmp", bytes - bytes / 2, DateTime.UtcNow.AddDays(-9)) }, 0, extended, optIn);

    /// <summary>PC inventado: o script "grava" em memória e cada chamada fica anotada, na ordem.</summary>
    sealed class FakePc : IAutoSystem
    {
        public FakeState State = new();
        public MachineSummary Summary = Pc();
        public List<string> Calls = new();
        public bool IsAdministrator { get; set; } = true;
        public string? Backup;
        public bool Energy, Battery;
        public string? RestoreFails, NvidiaFails;
        public Dictionary<uint, uint?>? Nvidia = new() { [AutoOptimizer.NvidiaLatency] = null, [AutoOptimizer.NvidiaShaderCache] = null };
        public DisplayRefresh? Display = new(@"\\.\DISPLAY1", 1920, 1080, 60, 144);
        public List<CleanCategory> Clean = new() { Temp("Temporários", 100 * 1024 * 1024) };
        public long Free = 200 * Gb;
        public int Startup = 4;
        public PagefileState Pagefile = PagefileState.SystemManaged;
        public HashSet<string> Missing = new(), FailingSteps = new(), SilentSteps = new();
        public string? ScriptCrash;
        public Action<string>? OnStep;
        public Action? OnRestore, OnClean, OnReread;
        public RefreshRateResult Rate = new(RefreshRateOutcome.Kept, "60 Hz → 144 Hz");
        public bool NvidiaIgnores, RereadFails, SkipsFolder;
        public int KeptFiles;
        public SmartHistory.Run? Recorded;

        TweakContext Context() => new() { System = State, IsDesktop = !Summary.IsLaptop, DualCcdX3d = Summary.DualCcdX3d, WindowsBuild = Summary.Build };
        public string? BackupProblem() => Backup;
        public Task<AutoReading> ReadAsync(CancellationToken token) => Task.FromResult(new AutoReading(Summary, Context())
            { OnBattery = Battery, SystemFreeBytes = Free, Nvidia = Nvidia is null ? null : new Dictionary<uint, uint?>(Nvidia), Display = Display, Clean = Clean, StartupItems = Startup, Pagefile = Pagefile, PriorityChosen = Chosen });
        public IReadOnlyCollection<string> Steps(string op) => TweakCatalog.All.Where(t => t.Operation == op && !Missing.Contains(t.Id)).Select(t => t.Step).ToHashSet();
        public bool EnergySessionActive() => Energy;
        public bool OnBattery() => Battery;
        public bool Chosen;
        public bool PriorityChosenInApp() => Chosen;
        public Task CreateRestorePointAsync() { Calls.Add("ponto"); OnRestore?.Invoke(); return RestoreFails is { } why ? Task.FromException(new InvalidOperationException(why)) : Task.CompletedTask; }

        public Task RunScriptAsync(string operation, IReadOnlyList<string> steps, IProgress<string> output, CancellationToken token)
        {
            Calls.Add("script:" + operation);
            if (ScriptCrash == operation) throw new InvalidOperationException("A execução terminou com falhas (código 1). Consulte o Histórico para alterações parciais.");
            var n = 0; var failed = false;
            foreach (var tweak in steps.Select(s => TweakCatalog.All.First(t => t.Operation == operation && t.Step == s)))
            {
                token.ThrowIfCancellationRequested();
                output.Report("[ETAPA] " + tweak.Step);
                OnStep?.Invoke(tweak.Id);
                if (FailingSteps.Contains(tweak.Id)) { failed = true; output.Report($"[FALHA] {tweak.Step}: Acesso negado."); }
                else { Calls.Add("etapa:" + tweak.Id); if (!SilentSteps.Contains(tweak.Id)) Apply(tweak.Id); }
                output.Report($"  [{++n}/{steps.Count}]    [OK] {tweak.Step}");
            }
            token.ThrowIfCancellationRequested();
            if (failed) throw new InvalidOperationException("A execução terminou com falhas (código 1). Consulte o Histórico para alterações parciais.");
            return Task.CompletedTask;
        }

        void Apply(string id)
        {
            switch (id)
            {
                case "power.qrz": State.ActivePowerPlan = PowerPlanService.QrzGuid; break;
                case "game.mode": State.Set(User, GameBar, "AutoGameModeEnabled", 1); break;
                case "gpu.windowed": State.Set(User, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=1;"); break;
                case "cpu.priority": State.Set(Machine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38); break;
                case "sys.mmcss": State.Set(Machine, Multimedia, "SystemResponsiveness", 20).Set(Machine, Multimedia, "NetworkThrottlingIndex", 10).Set(Machine, Multimedia + @"\Tasks\Games", "GPU Priority", 8); break;
                case "net.deliveryopt": State.Set(Machine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 1); break;
                case "privacy.suggestions": State.Set(User, Content, "SilentInstalledAppsEnabled", 0).Set(User, Content, "SystemPaneSuggestionsEnabled", 0); break;
                default: throw new Exception("Ajuste fora da lista chegou ao script: " + id);
            }
        }

        public Task<QuickCleanResult> CleanAsync(IReadOnlyList<CleanCategory> categories, CancellationToken token)
        {
            Calls.Add("limpeza:" + string.Join(",", categories.Select(c => c.Name)));
            OnClean?.Invoke();
            var files = categories.SelectMany(c => c.Files).ToList();
            return Task.FromResult(token.IsCancellationRequested || SkipsFolder ? new QuickCleanResult(1, 1, 0, files[0].Length) : new QuickCleanResult(files.Count, files.Count, KeptFiles, files.Sum(f => f.Length)));
        }
        public IReadOnlyDictionary<uint, uint?> ReadNvidia() => Nvidia!;
        public void ApplyNvidia(IReadOnlyCollection<uint> ids)
        {
            Calls.Add("nvidia:" + string.Join(",", ids.Select(i => i.ToString("X8"))));
            if (NvidiaFails is { } why) throw new InvalidOperationException(why);
            if (!NvidiaIgnores) foreach (var id in ids) Nvidia![id] = NvidiaProfileService.Settings.First(s => s.Id == id).Value;
        }
        public Task<RefreshRateResult> ChangeRefreshRateAsync(DisplayRefresh display, CancellationToken token) { Calls.Add("monitor"); return Task.FromResult(Rate); }
        public TweakContext Reread(AutoReading before) { Calls.Add("releitura"); OnReread?.Invoke(); return RereadFails && Calls.Count(c => c == "releitura") > 1 ? throw new IOException("registro ocupado") : Context(); }
        public void Record(SmartHistory.Run run) => Recorded = run;
    }

    static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();
    static AutoPlan Prepare(FakePc pc) => Wait(new AutoOptimizer(pc).PrepareAsync());
    static AutoResult RunAll(FakePc pc, CancellationToken token = default) { var auto = new AutoOptimizer(pc); return Wait(auto.RunAsync(Wait(auto.PrepareAsync()), null, token)); }
    static string[] Ids(AutoPlan plan) => plan.Items.Select(i => i.Id).ToArray();
    /// <summary>Todos os ajustes permitidos com algo a fazer.</summary>
    static FakePc Pending(FakePc? pc = null)
    {
        pc ??= new FakePc();
        pc.State.Set(User, GameBar, "AutoGameModeEnabled", 0).Set(Machine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 24);
        return pc;
    }

    public static void Run(string root)
    {
        Directory.CreateDirectory(root);
        Plan();
        Execution();
        Cancellation();
        Rate(root);
        RestorePoints(root);
        Undo(root);
        RegistryStore(root);
        SharedBackupTests.Run(root);
        Choices();
        Capture();
        Pagefile();
        History(root);
        CleanPartial(root);
    }

    static void Plan()
    {
        Check(AutoOptimizer.AllowedTweaks.SequenceEqual(new[] { "power.qrz", "game.mode", "gpu.windowed", "cpu.priority", "sys.mmcss", "net.deliveryopt", "privacy.suggestions" }), "Automático: a lista permitida é exatamente a combinada");
        Check(AutoOptimizer.AllowedTweaks.All(id => TweakCatalog.Find(id) is { OneOff: false }), "Automático: todo item permitido existe no catálogo e deixa estado para conferir");
        var forbidden = new[] { "power.hibernate", "boot.faststartup", "gpu.hags", "input.mouseaccel", "ui.visualfx", "app.bloat", "app.onedrive", "privacy.policies", "game.dvr" };
        var known = forbidden.Where(id => TweakCatalog.Find(id) != null).ToList();
        Check(known.Count == forbidden.Length && known.All(id => !AutoOptimizer.AllowedTweaks.Contains(id)), "Automático: hibernação, inicialização rápida, HAGS, mouse, apps, OneDrive, políticas e gravação ficam fora");
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Otimizador_de_PC.ps1"));
        foreach (var tweak in AutoOptimizer.AllowedTweaks.Select(id => TweakCatalog.Find(id)!))
        {
            var at = script.IndexOf("Nome = \"" + tweak.Step + "\"", StringComparison.Ordinal);
            var end = script.IndexOf("@{ Nome = ", at + 10, StringComparison.Ordinal);
            var code = script[at..(end < 0 ? at + 2000 : end)];
            Check(at > 0 && !PowerShellBridge.ChangesServices(code) && !System.Text.RegularExpressions.Regex.IsMatch(code, "Defender|WindowsUpdate|wuauserv|HypervisorEnforced|Remove-Appx|Lxss|docker|vmms|bcdedit", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                $"Automático: a etapa de {tweak.Id} não mexe em serviços, segurança, atualizações nem virtualização");
        }

        var desktop = Prepare(Pending());
        Check(Ids(desktop).SequenceEqual(AutoOptimizer.AllowedTweaks.Append(AutoOptimizer.CleanId).Append(AutoOptimizer.LatencyId).Append(AutoOptimizer.CacheId).Append(AutoOptimizer.DisplayId)), "Desktop comum: ajustes, limpeza, NVIDIA e monitor por último");
        Check(desktop.Items.First(i => i.Id == "power.qrz").Detail.Contains("mais energia"), "Desktop: a confirmação avisa que o plano gasta mais em repouso");

        var plugged = Pending(); plugged.Summary = Pc(laptop: true);
        Check(!Ids(Prepare(plugged)).Contains("power.qrz") && Ids(Prepare(plugged)).Contains(AutoOptimizer.DisplayId), "Notebook na tomada: sem plano Qrz, com a taxa do monitor");
        plugged.Battery = true;
        Check(!Ids(Prepare(plugged)).Contains(AutoOptimizer.DisplayId), "Notebook na bateria: a taxa do monitor não entra");
        var x3d = Pending(); x3d.Summary = Pc(x3d: true);
        Check(!Ids(Prepare(x3d)).Contains("power.qrz"), "X3D de dois CCDs: o plano Qrz nunca entra");
        foreach (var busy in new[] { Pc(turbo: true), Pc(session: true) }) { var pc = Pending(); pc.Summary = busy; Check(!Ids(Prepare(pc)).Contains("power.qrz"), "Turbo ou Modo Jogo ligado na leitura: o plano Qrz não entra"); }
        var active = Pending(); active.State.ActivePowerPlan = PowerPlanService.QrzGuid;
        Check(!Ids(Prepare(active)).Contains("power.qrz") && Prepare(active).AlreadyRight.Any(a => a.Id == "power.qrz"), "Qrz já ativo: conta como certo e não é aplicado de novo");
        var custom = Pending(); custom.State.ActivePowerPlan = Guid.NewGuid();
        Check(!Ids(Prepare(custom)).Contains("power.qrz"), "Plano de energia personalizado (precisa de revisão): fica como está");

        var noNvidia = Pending(); noNvidia.Nvidia = null;
        Check(!Ids(Prepare(noNvidia)).Any(i => i.StartsWith("nvidia", StringComparison.Ordinal)), "Sem NVIDIA: nenhum item da placa");
        var tuned = Pending(); tuned.Nvidia![AutoOptimizer.NvidiaLatency] = 1;
        Check(!Ids(Prepare(tuned)).Contains(AutoOptimizer.LatencyId) && Prepare(tuned).AlreadyRight.Any(a => a.Id == AutoOptimizer.LatencyId), "NVIDIA já no valor desejado: não é tocada");
        foreach (var (disk, free, name) in new[] { ("HDD", 200 * Gb, "HDD"), ((string?)null, 200 * Gb, "disco desconhecido"), ("SSD", 49 * Gb, "menos de 50 GB livres") })
        {
            var pc = Pending(); pc.Summary = Pc(disk: disk); pc.Free = free;
            Check(!Ids(Prepare(pc)).Contains(AutoOptimizer.CacheId) && Ids(Prepare(pc)).Contains(AutoOptimizer.LatencyId), $"Cache de sombreador fica fora com {name}");
        }
        var dev = Pending(); dev.Summary = Pc(dev: true);
        Check(Prepare(dev).Preserved.SequenceEqual(new[] { "WSL", "Docker", "Hyper-V" }), "WSL, Docker e Hyper-V: o resumo diz que foram preservados");
        var close = Pending(); close.Display = close.Display! with { CurrentHz = 60, MaxHz = 64 };
        Check(!Ids(Prepare(close)).Contains(AutoOptimizer.DisplayId), "Monitor: diferença menor que 5 Hz não vale a troca");
        var unavailable = Pending(); unavailable.Missing.Add("gpu.windowed");
        Check(!Ids(Prepare(unavailable)).Contains("gpu.windowed"), "Etapa que o script não oferece neste PC não entra");
        var extended = Pending(); extended.Clean = new() { Temp("Extra", 500 * 1024 * 1024, extended: true), Temp("Opcional", 500 * 1024 * 1024, optIn: true) };
        Check(!Ids(Prepare(extended)).Contains(AutoOptimizer.CleanId), "Limpeza: categorias extras e opcionais ficam fora");

        var hints = Pending(); hints.Startup = 30; hints.Pagefile = PagefileState.Off; hints.State.Set(User, Dvr, "HistoricalCaptureEnabled", 1);
        Check(Prepare(hints).Suggestions.Select(s => s.Id).SequenceEqual(new[] { "dvr", "startup", "pagefile" }) && !Ids(Prepare(hints)).Contains("game.dvr"), "Sugestões: gravação, inicialização e paginação aparecem sem serem alteradas");
        Check(desktop.Suggestions.Count == 0, "Sugestões: PC comum não recebe nenhuma");
    }

    /// <summary>Execuções inventadas para as telas do --render e do --i18n.</summary>
    internal static (AutoPlan Plan, AutoResult Good, AutoResult Partial, AutoPlan Nothing, AutoResult Blocked) SampleRuns()
    {
        FakePc New() { var pc = Pending(); pc.Summary = Pc(dev: true); pc.Startup = 23; pc.Pagefile = PagefileState.Off; pc.State.Set(User, Dvr, "HistoricalCaptureEnabled", 1); return pc; }
        var good = Pending();
        good.KeptFiles = 3;
        var partial = New(); partial.ScriptCrash = "padrao"; partial.FailingSteps.Add("cpu.priority"); partial.SilentSteps.Add("game.mode"); partial.SkipsFolder = true; partial.NvidiaIgnores = true;
        partial.Rate = new(RefreshRateOutcome.Reverted, "Sem confirmação: voltou para 60 Hz.");
        var blocked = New(); blocked.RestoreFails = "O Windows não criou um ponto de restauração novo. Confira se a Proteção do Sistema está ligada e se há espaço reservado para ela.";
        return (Prepare(New()), RunAll(good), RunAll(partial), Prepare(Done()), RunAll(blocked));
    }

    internal static (UndoPlan Plan, UndoResult Good, UndoPlan PartialPlan, UndoResult Partial) SampleUndo(string root)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "exemplo-backup.json");
        string Step(string id) => TweakCatalog.Find(id)!.Step;
        UndoAll New(bool full)
        {
            var items = new List<object> { new { Tipo = "PlanoEnergia", Etapa = Step("power.qrz"), GuidAnterior = Balanced.ToString() }, Reg(Step("game.mode"), "AutoGameModeEnabled"), Reg(Step("privacy.suggestions"), "SilentInstalledAppsEnabled"), new { Tipo = "OneDrive", Etapa = Step("app.onedrive"), Caminho = "x" } };
            if (!full) { items.Add(new { Tipo = "Irreversivel", Etapa = Step("app.bloat"), Descricao = "Clipchamp" }); }
            File.WriteAllText(path, Backup(items.ToArray()));
            var fake = new FakeUndo { Path = path, Script = _ => File.Delete(path) };
            fake.SourceList.Add(new("display", "Taxa de atualização do monitor", "144 Hz → 60 Hz", "history", () => full ? new(UndoState.Restored, "O monitor voltou para 60 Hz.") : new(UndoState.Informed, "Você mudou a tela depois (1920x1080, 120 Hz); a sua escolha foi mantida.")));
            fake.SourceList.Add(new("nvidia", "Configurações globais da NVIDIA", "Volta aos valores de antes do app.", "gaming", () => full ? new(UndoState.Restored, "Valores anteriores conferidos.") : new(UndoState.Failed, "O valor lido depois não é o anterior.")));
            if (!full) { fake.ElsewhereList.Add(new("DNS alterado", "network", "Rede")); fake.NotBack.Add("AutoGameModeEnabled"); }
            return new UndoAll(fake);
        }
        var good = New(true); var plan = good.Read(); var goodResult = Wait(good.RunAsync(plan));
        var partial = New(false); var partialPlan = partial.Read(); var partialResult = Wait(partial.RunAsync(partialPlan));
        File.Delete(path);
        return (plan, goodResult, partialPlan, partialResult);
    }

    static FakePc Done()
    {
        var pc = new FakePc { Clean = new(), Nvidia = null, Display = new(@"\\.\DISPLAY1", 1920, 1080, 144, 144) };
        pc.State.ActivePowerPlan = PowerPlanService.QrzGuid;
        pc.State.Set(User, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=1;")
            .Set(Machine, Multimedia, "SystemResponsiveness", 20).Set(Machine, Multimedia, "NetworkThrottlingIndex", 10).Set(Machine, Multimedia + @"\Tasks\Games", "GPU Priority", 8)
            .Set(Machine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 1).Set(User, Content, "SilentInstalledAppsEnabled", 0).Set(User, Content, "SystemPaneSuggestionsEnabled", 0);
        return pc;
    }

    static void Execution()
    {
        var ok = Pending();
        var result = RunAll(ok);
        Check(result.Clean && result.Confirmed.Count == 11 && result.FreedBytes == 100 * 1024 * 1024, "Execução: tudo aplicado e confirmado, com o espaço liberado");
        Check(ok.Calls[0] == "ponto" && ok.Calls.Count(c => c == "ponto") == 1 && ok.Calls[^1] == "monitor", "Execução: um único ponto, antes de tudo, e o monitor por último");
        Check(ok.Recorded is { Kind: "auto", NotVerified.Length: 0, Selected.Length: 11 }, "Execução: registrada no Histórico");

        var nothing = Done();
        result = RunAll(nothing);
        Check(result.Block is null && result.Confirmed.Count == 0 && result.AlreadyRight.Count > 0 && nothing.Calls.Count == 0 && nothing.Recorded is null, "Nada a fazer: nenhum ponto criado, nada executado nem registrado");

        var guest = Pending(); guest.IsAdministrator = false;
        Check(RunAll(guest).Block is { Page: null } && guest.Calls.Count == 0, "Sem administrador: explica e não começa");
        var broken = Pending(); broken.Backup = "JSON cortado";
        Check(RunAll(broken).Block is { Page: "history" } && broken.Calls.Count == 0, "Backup ilegível: para antes do ponto e leva ao Histórico");
        var noPoint = Pending(); noPoint.RestoreFails = "Proteção desligada";
        result = RunAll(noPoint);
        Check(result.Block is { Page: "restore" } b && b.Detail.Contains("Proteção desligada") && noPoint.Calls.SequenceEqual(new[] { "ponto" }) && result.Confirmed.Count == 0, "Ponto de restauração falhou: nada muda e a tela leva à página de pontos");

        var failing = Pending(); failing.FailingSteps.Add("cpu.priority");
        result = RunAll(failing);
        Check(!result.Clean && result.NotConfirmed.Single() is { Id: "cpu.priority" } n && n.Detail.Contains("Acesso negado") && result.Confirmed.Count == 10, "Falha no meio do script: só o item dela não é confirmado e os outros seguem");
        var crash = Pending(); crash.ScriptCrash = "padrao";
        result = RunAll(crash);
        Check(result.NotExecuted.Select(o => o.Id).OrderBy(i => i).SequenceEqual(new[] { "net.deliveryopt", "power.qrz", "privacy.suggestions" }) && result.NotExecuted.All(o => o.Detail.Contains("código 1")) && result.Confirmed.Any(c => c.Id == "game.mode"),
            "Operação inteira falhou: os itens dela não executam e a outra operação roda");
        var silent = Pending(); silent.SilentSteps.Add("game.mode");
        Check(RunAll(silent).NotConfirmed.Single() is { Id: "game.mode" } s && s.Detail.StartsWith("Estado continua", StringComparison.Ordinal), "O Windows não confirma: não conta como sucesso");
        var claims = Pending(); claims.FailingSteps.Add("game.mode"); claims.OnStep = id => { if (id == "game.mode") claims.State.Set(User, GameBar, "AutoGameModeEnabled", 1); };
        Check(RunAll(claims).NotConfirmed.Any(o => o.Id == "game.mode"), "Falha informada pelo script não vira sucesso, mesmo com a leitura parecendo certa");
        var blind = Pending(); blind.RereadFails = true;
        result = RunAll(blind);
        Check(result.NotConfirmed.Count(o => o.Detail.StartsWith("Não conferido", StringComparison.Ordinal)) == 7, "Conferência impossível: ajustes ficam como não confirmados");

        var turbo = Pending(); turbo.OnRestore = () => turbo.Energy = true;
        result = RunAll(turbo);
        Check(result.NotExecuted.Single().Id == "power.qrz" && !turbo.Calls.Contains("etapa:power.qrz") && turbo.State.ActivePowerPlan == Balanced, "Turbo ligado depois da confirmação: o Qrz é relido e não é aplicado");
        var switched = Pending(); switched.OnRestore = () => switched.State.ActivePowerPlan = PowerPlanService.QrzGuid;
        result = RunAll(switched);
        Check(result.AlreadyRight.Any(o => o.Id == "power.qrz") && !switched.Calls.Contains("etapa:power.qrz"), "Qrz ativado por fora antes da hora: não é aplicado de novo");

        foreach (var (count, text) in new[] { (0, "MB liberados"), (1, "1 item em uso, recente ou protegido foi mantido"), (3, "3 itens em uso, recentes ou protegidos foram mantidos") })
        {
            var kept = Pending(); kept.KeptFiles = count;
            Check(RunAll(kept) is { Clean: true } r && r.Confirmed.Single(c => c.Id == AutoOptimizer.CleanId).Detail.EndsWith(text, StringComparison.Ordinal), $"Limpeza com {count} mantidos: o detalhe diz quantos ficaram");
        }
        var changed = RunAll(Pending());
        Check(!changed.Confirmed.Any(c => c.Detail.StartsWith("Já", StringComparison.Ordinal) || c.Detail.Contains(" já ")) && RunAll(Done()).AlreadyRight.Any(c => c.Detail.Contains("Já ")), "Confirmados mostram o estado final; \"Já estava certo\" mantém o texto da leitura");
        var folder = Pending(); folder.SkipsFolder = true;
        result = RunAll(folder);
        Check(result is { Clean: false, Cancelled: false } && result.NotConfirmed.Single() is { Id: AutoOptimizer.CleanId } part && part.Detail.StartsWith("Parte dos arquivos foi pulada", StringComparison.Ordinal), "Limpeza que pulou uma pasta sem cancelamento: diz que pulou, não que foi interrompida");

        var gpu = Pending(); gpu.NvidiaIgnores = true;
        Check(RunAll(gpu).NotConfirmed.Count == 2, "NVIDIA que não gravou: não confirmada pela releitura");
        gpu = Pending(); gpu.NvidiaFails = "NVIDIA: código -137";
        result = RunAll(gpu);
        Check(result.NotConfirmed.Count == 2 && result.Confirmed.Any(c => c.Id == AutoOptimizer.DisplayId), "Falha na NVIDIA não impede o monitor");
        gpu = Pending(); gpu.OnRestore = () => gpu.Nvidia![AutoOptimizer.NvidiaLatency] = 1;
        RunAll(gpu);
        Check(gpu.Calls.Contains("nvidia:00AC8497"), "NVIDIA: só grava o que ainda está diferente");

        var ignored = Pending(); ignored.Rate = new(RefreshRateOutcome.Reverted, "Sem confirmação: voltou para 60 Hz.");
        result = RunAll(ignored);
        Check(result.NotExecuted.Single().Id == AutoOptimizer.DisplayId && !result.Clean, "Monitor sem confirmação: aparece como não executado");
        var unplugged = Pending(); unplugged.OnClean = () => unplugged.Battery = true;
        Check(RunAll(unplugged).NotExecuted.Single().Id == AutoOptimizer.DisplayId && !unplugged.Calls.Contains("monitor"), "Tomada desligada no meio: o monitor não é mexido");

        var twice = Pending(); var auto = new AutoOptimizer(twice); var plan = Wait(auto.PrepareAsync()); AutoResult? second = null;
        twice.OnRestore = () => second = Wait(auto.RunAsync(plan));
        Wait(auto.RunAsync(plan));
        Check(second?.Block is not null && twice.Calls.Count(c => c == "ponto") == 1, "Segundo clique durante a execução não inicia outra");
    }

    static void Cancellation()
    {
        AutoResult Cancel(Action<FakePc, CancellationTokenSource> arm, out FakePc pc)
        {
            pc = Pending(); using var cts = new CancellationTokenSource(); arm(pc, cts); return RunAll(pc, cts.Token);
        }
        var result = Cancel((_, cts) => cts.Cancel(), out var early);
        Check(result.Cancelled && early.Calls.Count == 0 && result.NotExecuted.Count == 11, "Cancelar antes de começar: nem o ponto é criado");
        result = Cancel((pc, cts) => pc.OnRestore = cts.Cancel, out var afterPoint);
        Check(result is { Cancelled: true, RestorePointCreated: true } && afterPoint.Calls.SequenceEqual(new[] { "ponto" }) && result.NotExecuted.Count == 11, "Cancelar durante o ponto: nada muda depois");
        result = Cancel((pc, cts) => pc.OnStep = id => { if (id == "game.mode") cts.Cancel(); }, out var midScript);
        Check(result.Confirmed.Any(c => c.Id == "game.mode") && result.Confirmed.Any(c => c.Id == "power.qrz") && result.NotExecuted.Any(o => o.Id == "gpu.windowed" || o.Id == "cpu.priority") && !midScript.Calls.Any(c => c.StartsWith("limpeza", StringComparison.Ordinal)),
            "Cancelar no script: a etapa atual termina, as próximas não começam e o que mudou aparece");
        Check(midScript.Recorded is not null, "Cancelar no script: o que mudou vai para o Histórico");
        result = Cancel((pc, cts) => pc.OnClean = cts.Cancel, out var midClean);
        Check(result.FreedBytes == 50 * 1024 * 1024 && result.NotConfirmed.Single().Detail.Contains("interrompida") && midClean.Calls.All(c => !c.StartsWith("nvidia", StringComparison.Ordinal)), "Cancelar na limpeza: mostra o que já foi liberado e diz que foi interrompida");
        result = Cancel((pc, cts) => pc.OnReread = () => { if (pc.Calls.Count(c => c == "releitura") == 2) cts.Cancel(); }, out _);
        Check(result.Confirmed.Count == 7 && result.NotExecuted.Count == 4, "Cancelar na conferência: ajustes conferidos e o resto não executado");
    }

    sealed class FakeDisplay : IDisplayDevice
    {
        public DisplayRefresh Now = new(@"\\.\DISPLAY1", 1920, 1080, 60, 144) { Monitor = "MON-A" };
        public int Saved = 60;
        public bool RefuseTest, IgnoreApply, FailSave;
        public List<string> Calls = new();
        public DisplayRefresh? Primary() => Now;
        public void Test(DisplayRefresh d, int hz) { Calls.Add("teste:" + hz); if (RefuseTest) throw new InvalidOperationException("O Windows recusou a troca."); }
        public void ApplyTemporarily(DisplayRefresh d, int hz) { Calls.Add("temp:" + hz); if (!IgnoreApply) Now = Now with { CurrentHz = hz }; }
        public void ApplyAndSave(DisplayRefresh d, int hz) { Calls.Add("grava:" + hz); if (FailSave && hz == 144) throw new InvalidOperationException("Falha ao gravar."); Now = Now with { CurrentHz = hz }; Saved = hz; }
    }

    static void Rate(string root)
    {
        var path = Path.Combine(root, "taxa", "monitor-taxa.json");
        if (File.Exists(path)) File.Delete(path);
        (FakeDisplay, RefreshRateChange) New() { var d = new FakeDisplay(); return (d, new RefreshRateChange(d, null, path)); }

        var (screen, change) = New(); var savedAtPrompt = 0; var backupAtPrompt = false;
        var kept = Wait(change.RunAsync(screen.Now, _ => { savedAtPrompt = screen.Saved; backupAtPrompt = change.HasBackup; return Task.FromResult(true); }));
        Check(kept.Outcome == RefreshRateOutcome.Kept && screen.Calls.SequenceEqual(new[] { "teste:144", "temp:144", "grava:144" }) && savedAtPrompt == 60 && backupAtPrompt, "Monitor: testa, aplica sem gravar, guarda a taxa anterior e só grava depois do Manter");
        Check(change.Backup() is { PreviousHz: 60, AppliedHz: 144 }, "Monitor: a taxa anterior fica guardada");
        screen.Now = screen.Now with { MaxHz = 165 };
        Wait(change.RunAsync(screen.Now, _ => Task.FromResult(true)));
        Check(change.Backup() is { PreviousHz: 60, AppliedHz: 165 }, "Monitor: uma segunda troca mantém a taxa original do usuário");
        Check(change.Undo().Outcome == RefreshRateUndo.Restored && screen.Now.CurrentHz == 60 && !change.HasBackup, "Monitor: desfazer volta à taxa original e confere");

        (screen, change) = New();
        var ignored = Wait(change.RunAsync(screen.Now, _ => Task.FromResult(false)));
        Check(ignored.Outcome == RefreshRateOutcome.Reverted && screen.Now.CurrentHz == 60 && !screen.Calls.Any(c => c.StartsWith("grava", StringComparison.Ordinal)) && !change.HasBackup, "Monitor sem resposta: volta sozinho, sem gravar nada no registro");
        (screen, change) = New(); using (var cts = new CancellationTokenSource())
            Check(Wait(change.RunAsync(screen.Now, _ => { cts.Cancel(); return Task.FromResult(true); }, cts.Token)).Outcome == RefreshRateOutcome.Reverted && screen.Now.CurrentHz == 60, "Monitor: cancelar na pergunta volta à taxa anterior");
        (screen, change) = New(); screen.RefuseTest = true;
        Check(Wait(change.RunAsync(screen.Now, _ => Task.FromResult(true))).Outcome == RefreshRateOutcome.NotChanged && screen.Calls.Count == 1 && !change.HasBackup, "Monitor: modo recusado no teste não chega a ser aplicado");
        (screen, change) = New(); screen.IgnoreApply = true; var asked = false;
        Check(Wait(change.RunAsync(screen.Now, _ => { asked = true; return Task.FromResult(true); })).Outcome == RefreshRateOutcome.Failed && !asked, "Monitor: se a releitura não confirma, nem pergunta");
        (screen, change) = New(); screen.FailSave = true;
        Check(Wait(change.RunAsync(screen.Now, _ => Task.FromResult(true))).Outcome == RefreshRateOutcome.Failed && screen.Now.CurrentHz == 60, "Monitor: falha ao gravar volta à taxa anterior");
        (screen, change) = New(); var old = screen.Now; screen.Now = old with { Width = 2560, Height = 1440 };
        Check(Wait(change.RunAsync(old, _ => Task.FromResult(true))).Outcome == RefreshRateOutcome.NotChanged && screen.Calls.Count == 0, "Monitor: resolução trocada depois da leitura → nada é feito");

        void Apply() { (screen, change) = New(); Wait(change.RunAsync(screen.Now, _ => Task.FromResult(true))); }
        Apply(); screen.Now = screen.Now with { CurrentHz = 120 };
        Check(change.Undo().Outcome == RefreshRateUndo.ChangedByUser && screen.Now.CurrentHz == 120, "Desfazer monitor: taxa escolhida depois pelo usuário é respeitada");
        Apply(); screen.Now = screen.Now with { Width = 1280, Height = 720 };
        Check(change.Undo().Outcome == RefreshRateUndo.ChangedByUser && screen.Now.CurrentHz == 144, "Desfazer monitor: resolução trocada é respeitada");
        Apply(); screen.Now = screen.Now with { Monitor = "MON-B" };
        Check(change.Undo().Outcome == RefreshRateUndo.ChangedByUser && change.HasBackup, "Desfazer monitor: outro monitor não é mexido e o backup continua");
        File.WriteAllText(path, "{ cortado");
        Check(change.Undo().Outcome == RefreshRateUndo.Failed && change.HasBackup, "Desfazer monitor: backup ilegível é falha e é mantido");
        (screen, _) = New();
        Check(Wait(change.RunAsync(screen.Now, _ => Task.FromResult(true))).Outcome == RefreshRateOutcome.NotChanged, "Monitor: backup ilegível impede nova troca");
        File.Delete(path);
    }

    static void RestorePoints(string root)
    {
        var log = new ActivityLog(Path.Combine(root, "pontos.log"));
        static RestorePoint Point(int n) => new(n, "ponto", DateTime.Now, Array.Empty<string>(), "Accent");
        Exception? Create(Func<int, IReadOnlyList<RestorePoint>> list, out bool created)
        {
            var reads = 0; var made = false;
            var service = new RestorePointService(log, () => Task.FromResult(list(reads++)), _ => { made = true; return Task.CompletedTask; });
            Exception? error = null;
            try { Wait(service.CreateAsync("teste", "", Array.Empty<string>(), "Accent")); } catch (Exception ex) { error = ex; }
            created = made; return error;
        }
        Check(Create(n => n == 0 ? new[] { Point(7) } : new[] { Point(7), Point(8) }, out _) is null, "Ponto: número maior depois confirma a criação");
        Check(Create(_ => new[] { Point(7) }, out _) is InvalidOperationException, "Ponto: sem número novo é erro, não sucesso");
        Check(Create(n => n == 0 ? Array.Empty<RestorePoint>() : new[] { Point(1) }, out _) is null, "Ponto: o primeiro do PC também é confirmado");
        Check(Create(_ => throw new InvalidOperationException("Acesso negado"), out var made) is InvalidOperationException && !made, "Ponto: falha ao listar não conta como lista vazia e nada é criado");
    }

    static string Backup(params object[] items) => JsonSerializer.Serialize(new { Nome = "Teste", Data = "01/01/2026 10:00:00", Itens = items });
    static object Reg(string step, string name, string path = @"HKCU:\Software\Exemplo") => new { Tipo = "Registro", Etapa = step, Caminho = path, Nome = name, Existia = false };

    sealed class FakeUndo : IUndoSystem
    {
        public string Path = "";
        public bool IsAdministrator { get; set; } = true;
        public bool Energy;
        public int Reverts;
        public Action<IProgress<string>>? Script;
        public HashSet<string> NotBack = new();
        public List<UndoSource> SourceList = new();
        public List<UndoElsewhere> ElsewhereList = new();
        public bool EnergySessionActive() => Energy;
        public ScriptBackup ReadScriptBackup() => ScriptBackup.Read(Path);
        public List<string> Logged = new();
        public void Log(string text) => Logged.Add(text);
        public IReadOnlyList<SharedValue> SharedWithScript => SharedValue.WithScript;
        public RegistryData ReadValue(RegistryHive hive, string key, string name) => RegistryData.Read(hive, key, name);
        public Task RunRevertAsync(IReadOnlyList<string>? steps, IProgress<string> output, CancellationToken token) { Reverts++; Script?.Invoke(output); return Task.CompletedTask; }
        public bool IsBack(ScriptBackupItem item) => Unreadable.Contains(item.Label) ? throw new IOException("sem leitura") : !NotBack.Contains(item.Label);
        /// <summary>Restaurado de verdade sai da lista, como o backup apagado no app.</summary>
        public IReadOnlyList<UndoSource> Sources() => SourceList.Select(s => s with { Restore = () => { var answer = s.Restore(); if (answer.State == UndoState.Restored && !Sticky.Contains(s.Id)) SourceList.RemoveAll(x => x.Id == s.Id); return answer; } }).ToList();
        public HashSet<string> Sticky = new();
        public Dictionary<Guid, string> Plans = new() { [Balanced] = "Equilibrado" };
        public HashSet<string> Unreadable = new();
        public string? PlanName(Guid plan) => Plans.GetValueOrDefault(plan);
        public IReadOnlyList<UndoElsewhere> Elsewhere() => ElsewhereList;
    }

    static void Undo(string root)
    {
        var path = Path.Combine(root, "ultima_otimizacao.json");
        FakeUndo New(string? json, Action<IProgress<string>>? script = null)
        {
            if (json is null) File.Delete(path); else File.WriteAllText(path, json);
            return new FakeUndo { Path = path, Script = script ?? (_ => File.Delete(path)) };
        }
        static UndoSource Source(string id, UndoState state) => new(id, id, "", "gaming", () => new(state, state.ToString()));
        static UndoResult Go(FakeUndo f, CancellationToken token = default) { var u = new UndoAll(f); return Wait(u.RunAsync(u.Read(), null, token)); }

        var full = New(Backup(Reg("Ajuste A", "a"), Reg("Ajuste A", "b"), Reg("Ajuste B", "c")));
        full.SourceList.Add(Source("Monitor", UndoState.Restored));
        var result = Go(full);
        Check(result.Everything && result.Restored.Count == 3, "Desfazer completo: tudo conferido");
        var drive = New(Backup(new { Tipo = "OneDrive", Etapa = "Ajuste D", Caminho = @"C:\Windows\System32\OneDriveSetup.exe", Nome = "OneDrive" }, new { Tipo = "TarefaAgendada", Etapa = "Ajuste D", Nome = @"\Exemplo\Tarefa" }));
        Check(new UndoAll(drive).Read() is { ReinstallsOneDrive: true } listed && listed.ScriptRows.Single() is { Title: "OneDrive" } line && line.Detail.Contains("Será reinstalado"), "Desfazer: a confirmação avisa que o OneDrive será reinstalado");
        string one = Backup(new { Tipo = "OneDrive", Etapa = "Ajuste D", Caminho = @"C:\Windows\System32\OneDriveSetup.exe" });
        result = Go(New(one));
        Check(result.Everything && result.Restored.Single() is { Title: "OneDrive", Detail: "Reinstalado e conferido" }, "Desfazer: OneDrive reinstalado aparece em Restaurados");
        var stays = New(one, _ => { });
        Check(Go(stays) is { Everything: false, NotRestored: [{ Title: "OneDrive" }] }, "Desfazer: OneDrive que continua no backup impede o \"tudo voltou\"");
        drive = New(one); drive.NotBack.Add("OneDrive");
        Check(Go(drive) is { Everything: false, NotRestored.Count: 1 }, "Desfazer: OneDrive ausente na releitura impede o \"tudo voltou\"");
        drive = New(one); drive.Unreadable.Add("OneDrive");
        Check(Go(drive) is { Everything: false, NotRestored.Count: 1 }, "Desfazer: OneDrive que não deu para conferir impede o \"tudo voltou\"");

        string power = Backup(new { Tipo = "PlanoEnergia", Etapa = "Ajuste P", GuidAnterior = Balanced.ToString() }, Reg("Ajuste A", "ValorTecnico"));
        var named = new UndoAll(New(power)).Read().ScriptRows;
        Check(named[0].Detail == "Volta ao plano Equilibrado" && named[1].Detail == "Volta ao valor anterior", "Desfazer: a lista diz o plano de destino e não mostra nome de valor do registro");
        var lost = New(power); lost.Plans.Clear();
        Check(new UndoAll(lost).Read().ScriptRows[0].Detail == "Volta ao plano anterior", "Desfazer: plano que o Windows não tem mais fica sem nome inventado");
        Check(Go(New(power)).Restored.All(r => r.Detail == "Valor anterior conferido"), "Desfazer: o resultado também não mostra nome técnico");

        // O estado muda entre a lista confirmada e o fim
        UndoResult Late(FakeUndo f, Action change) { var u = new UndoAll(f); var plan = u.Read(); change(); return Wait(u.RunAsync(plan)); }
        var late = New(Backup(Reg("Ajuste A", "a")));
        Check(!Late(late, () => late.ElsewhereList.Add(new("DNS alterado", "network", "Rede"))).Everything, "Desfazer: DNS alterado depois da lista impede o \"tudo voltou\"");
        late = New(Backup(Reg("Ajuste A", "a")));
        Check(!Late(late, () => late.SourceList.Add(Source("Novo", UndoState.Restored))).Everything, "Desfazer: backup criado depois da lista impede o \"tudo voltou\"");
        late = New(Backup(Reg("Ajuste A", "a")));
        Check(Late(late, () => File.WriteAllText(path, Backup(Reg("Ajuste A", "a"), new { Tipo = "Irreversivel", Etapa = "Ajuste A", Descricao = "App" }))) is { Everything: false, Permanent.Count: 1 }, "Desfazer: item sem volta que surgiu depois da lista é mostrado");
        late = New(Backup(Reg("Ajuste A", "a"))); late.NotBack.Add("a"); late.SourceList.Add(Source("Monitor", UndoState.Restored));
        Check(Late(late, () => File.Delete(path)) is { Everything: false, NotRestored.Count: 1 } && late.Reverts == 0, "Desfazer: item que sumiu do backup ainda é conferido");
        late = New(null); late.SourceList.Add(Source("Monitor", UndoState.Restored)); late.Sticky.Add("Monitor");
        Check(Go(late) is { Everything: false, Restored.Count: 0, NotRestored.Count: 1 }, "Desfazer: backup que continua lá depois de restaurar não conta");

        var gone = New(Backup(Reg("Ajuste A", "a"), new { Tipo = "Irreversivel", Etapa = "Ajuste A", Descricao = "Aplicativo removido" }));
        result = Go(gone);
        Check(!result.Everything && result.NotRestored.Count == 0 && result.Permanent.Single() == "Aplicativo removido", "Desfazer: o que não tem volta é listado e impede o \"tudo voltou\"");
        var elsewhere = New(Backup(Reg("Ajuste A", "a"))); elsewhere.ElsewhereList.Add(new("DNS alterado", "network", "Rede"));
        Check(!Go(elsewhere).Everything, "Desfazer: item que só volta na página dele não conta como desfeito");

        var partial = New(Backup(Reg("Ajuste A", "a"), Reg("Ajuste B", "b")), _ => { File.WriteAllText(path, Backup(Reg("Ajuste B", "b"))); throw new InvalidOperationException("código 1"); });
        partial.SourceList.Add(Source("Falha", UndoState.Failed)); partial.SourceList.Add(new("Explode", "Explode", "", "gaming", () => throw new InvalidOperationException("ocupado"))); partial.SourceList.Add(Source("Bom", UndoState.Restored));
        result = Go(partial);
        Check(result.Restored.Select(r => r.Title).SequenceEqual(new[] { "Bom", "Ajuste A" }) && result.NotRestored.Count == 3, "Desfazer parcial: uma falha não impede os outros");
        var skipped = New(Backup(Reg("Ajuste A", "a"), Reg("Ajuste X", "evil", @"HKLM:\SOFTWARE\Fora")), output =>
        {
            output.Report(@"[IGNORADO] Item de backup nao reconhecido ou fora da lista permitida: Registro HKLM:\SOFTWARE\Fora evil"); File.Delete(path);
        });
        result = Go(skipped);
        Check(!result.Everything && result.NotRestored.Single() is { Title: "Ajuste X" } x && x.Detail.Contains("cópia do backup"), "Desfazer: item que o script descartou (saída 0) aparece como não restaurado");
        var wrong = New(Backup(Reg("Ajuste A", "a"))); wrong.NotBack.Add("a");
        Check(Go(wrong).NotRestored.Count == 1, "Desfazer: valor que não voltou na releitura não conta");
        wrong = New(Backup(Reg("Ajuste A", "NomeTecnico"))); wrong.NotBack.Add("NomeTecnico");
        Check(Go(wrong).NotRestored.Single() is { Detail: "O valor lido depois não é o anterior." } && wrong.Logged.Single().Contains("NomeTecnico"), "Desfazer parcial: o nome técnico vai para o registro de atividade, não para a tela");
        var slipped = New(null); slipped.SourceList.Add(new("Monitor", "Monitor", "", "gaming", () => new(UndoState.Restored, "ok") { StillBack = () => false }));
        Check(Go(slipped) is { Everything: false, Restored.Count: 0, NotRestored.Count: 1 }, "Desfazer: a conferência final relê a fonte restaurada, mesmo com o backup já fora");
        var idle = New(Backup(Reg("Ajuste A", "a")), _ => { });
        Check(Go(idle).NotRestored.Count == 1, "Desfazer: script que termina bem sem reverter nada não conta como sucesso");

        foreach (var bad in new[] { "{ \"Itens\": [", "{ \"Nome\": \"x\" }", "" })
        {
            var broken = New(bad); broken.SourceList.Add(Source("Monitor", UndoState.Restored));
            result = Go(broken);
            Check(result.NotRestored.Count == 1 && result.Restored.Count == 1 && broken.Reverts == 0 && File.Exists(path), "Desfazer com backup ilegível: é falha, o arquivo fica e o resto volta");
        }
        var driver = New(null); driver.SourceList.Add(Source("NVIDIA: Jogo", UndoState.Informed));
        result = Go(driver);
        Check(!result.Everything && result.Restored.Count == 0 && result.Informed.Count == 1, "Desfazer: perfil que o driver não tem mais é informado, sem contar como restaurado");
        var session = New(Backup(Reg("Ajuste A", "a"))); session.Energy = true;
        Check(Go(session).Block is not null && session.Reverts == 0, "Desfazer com Turbo ou Modo Jogo ligado: não começa");
        var guest = New(Backup(Reg("Ajuste A", "a"))); guest.IsAdministrator = false;
        Check(Go(guest).Block is not null && guest.Reverts == 0, "Desfazer sem administrador: não começa");
        var cancelled = New(Backup(Reg("Ajuste A", "a"))); cancelled.SourceList.Add(Source("Monitor", UndoState.Restored));
        result = Go(cancelled, new CancellationToken(true));
        Check(result.Cancelled && result.NotRestored.Count == 2 && cancelled.Reverts == 0, "Desfazer cancelado: nada é dado como restaurado");
        Check(!new UndoAll(New(null)).Read().HasWork, "Sem backups: não há o que desfazer");
        File.Delete(path);
    }

    static void RegistryStore(string root)
    {
        var key = @"Software\PQO-Verificacao-Auto-" + Environment.ProcessId;
        var dir = Path.Combine(root, "tweaks");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var store = new RegistryTweakStore(dir);
        using var test = Registry.CurrentUser.CreateSubKey(key);
        try
        {
            test.SetValue("v", 1, RegistryValueKind.DWord);
            store.Apply("teste", "Teste", new[] { new RegistryWrite(User, key, "v", RegistryValueKind.DWord, 5) });
            var file = Path.Combine(dir, "teste.json");
            var good = File.ReadAllText(file);
            foreach (var (bad, name) in new[] { (good.Replace("\"Kind\": \"DWord\"", "\"Kind\": \"Nada\""), "tipo inválido"), (System.Text.RegularExpressions.Regex.Replace(good, "\"Data\": 1", "\"Data\": null"), "dado ausente") })
            {
                Check(bad != good, "Backup de teste alterado: " + name);
                File.WriteAllText(file, bad);
                var failed = false;
                try { store.Revert("teste", (_, _, _) => true); } catch (InvalidOperationException) { failed = true; }
                Check(failed && File.Exists(file) && test.GetValue("v") is 5, $"Reverter com {name}: falha, mantém o backup e não apaga o valor atual");
            }
            File.WriteAllText(file, good);
            Check(store.Revert("teste", (_, _, _) => true) == 1 && test.GetValue("v") is 1 && !File.Exists(file), "Reverter com backup bom continua funcionando");
            File.WriteAllText(file, "{ cortado");
            Check(store.ListUnreadable().Single() == "teste.json", "Backup cortado é listado como ilegível, não some");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(key, false); Directory.Delete(dir, true); }

        using var back = JsonDocument.Parse("""{"Caminho":"HKCU:\\Software\\PQO-Nao-Existe","Nome":"x","Existia":false}""");
        using var missing = JsonDocument.Parse("""{"Caminho":"HKCU:\\Software\\PQO-Nao-Existe","Nome":"x","Existia":true,"ValorAnterior":1}""");
        Check(ScriptTweakDrift.IsBack(back.RootElement) && !ScriptTweakDrift.IsBack(missing.RootElement), "Conferência do script: chave ausente vale como restaurada só se o valor não existia");
    }

    /// <summary>O automático não troca o que a pessoa escolheu, nem na lista nem na releitura.</summary>
    static void Choices()
    {
        const string priority = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
        FakePc With(int? value, bool chosen) { var pc = Pending(); pc.Chosen = chosen; if (value is { } v) pc.State.Set(Machine, priority, "Win32PrioritySeparation", v); else pc.State.Values.Remove($"{Machine}\\{priority}\\Win32PrioritySeparation"); return pc; }
        Check(!Ids(Prepare(With(null, false))).Contains("cpu.priority"), "Prioridade sem valor gravado: é o padrão do Windows, não entra");
        foreach (var level in Win32PriorityService.Levels)
        {
            var boosts = level.Value is 0x02 or 0x26 or 0x2A or 0x16;
            var free = With(level.Value, false); var plan = Prepare(free);
            Check(Ids(plan).Contains("cpu.priority") == !boosts && plan.AlreadyRight.Any(a => a.Id == "cpu.priority") == boosts, $"Prioridade 0x{level.Value:X2} sem escolha no app: {(boosts ? "já reforça o foco, não entra" : "não reforça o foco, entra")}");
            var smart = SmartOptimizer.Assess(TweakCatalog.Find("cpu.priority")!, free.Reread(plan.Reading), free.Steps("gamer"));
            Check(smart.State == (boosts ? TweakState.Applied : TweakState.Recommended) && !smart.Detail.Contains("serviços"), $"Prioridade 0x{level.Value:X2}: a Otimização inteligente segue a mesma regra, sem motivo falso");
            var kept = With(level.Value, true); plan = Prepare(kept); RunAll(kept);
            Check(!Ids(plan).Contains("cpu.priority") && plan.AlreadyRight.Single(a => a.Id == "cpu.priority").Detail == "Mantida a sua escolha no Modo Jogo."
                && !kept.Calls.Contains("etapa:cpu.priority") && kept.State.Registry(Machine, priority, "Win32PrioritySeparation") is int v && v == level.Value, $"Prioridade 0x{level.Value:X2} escolhida no app: fica como está");
        }
        var late = With(24, false); late.OnRestore = () => late.Chosen = true;
        var result = RunAll(late);
        Check(!late.Calls.Contains("etapa:cpu.priority") && result.AlreadyRight.Any(a => a.Id == "cpu.priority" && a.Detail.StartsWith("Mantida", StringComparison.Ordinal)), "Prioridade escolhida depois da lista: a releitura não deixa trocar");

        foreach (var (setting, id, value) in new[] { (AutoOptimizer.NvidiaLatency, AutoOptimizer.LatencyId, 0u), (AutoOptimizer.NvidiaLatency, AutoOptimizer.LatencyId, 2u), (AutoOptimizer.NvidiaShaderCache, AutoOptimizer.CacheId, 0u), (AutoOptimizer.NvidiaShaderCache, AutoOptimizer.CacheId, 10240u) })
        {
            var gpu = Pending(); gpu.Nvidia![setting] = value;
            result = RunAll(gpu);
            Check(!Ids(Prepare(gpu)).Contains(id) && gpu.Nvidia[setting] == value && result.AlreadyRight.Single(a => a.Id == id).Detail.StartsWith("Mantida a sua escolha: ", StringComparison.Ordinal), $"{id} com {value} escolhido no driver: não é trocado");
            var after = Pending(); after.OnRestore = () => after.Nvidia![setting] = value;
            result = RunAll(after);
            Check(after.Nvidia![setting] == value && result.AlreadyRight.Any(a => a.Id == id) && result.Confirmed.All(c => c.Id != id), $"{id} com {value} escolhido depois da lista: a releitura não deixa trocar");
        }

        var catalog = TweakCatalog.Find("cpu.priority")!;
        var texts = new[] { UndoOrder.UnknownText, UndoOrder.WaitingText, UndoOrder.DoubtText, "Parte dos valores não voltou; o backup foi mantido.", "Mantida a sua escolha no Modo Jogo.", "Mantida a sua escolha: Desligado", "Mantida a sua escolha: 2 quadros", "O programa em foco não recebe prioridade extra.", catalog.Verification, catalog.Evidence };
        Translator.IsEnglish = true;
        try { Check(texts.All(t => Translator.Tr(t) is var en && en != t && !en.Contains("quadros") && !en.Contains("Desligado")), "Textos novos das escolhas e dos backups em comum têm inglês"); }
        finally { Translator.IsEnglish = false; }
    }

    static void Capture()
    {
        TweakState Read(FakeState s, bool x3d = false) => TweakCatalog.Find("game.dvr")!.Read(new TweakContext { System = s, IsDesktop = true, DualCcdX3d = x3d, WindowsBuild = 26200 }).State;
        static bool Xray(FakeState s) => BackgroundCapture.IsOn((hive, key, name) => s.Registry(hive, key, name) as int?);
        void Same(FakeState s, bool on, string name) => Check(Read(s) == (on ? TweakState.Recommended : TweakState.Applied) && Xray(s) == on, "Gravação: " + name + ", igual nas duas telas");
        Same(new(), false, "Windows padrão está desligada");
        Same(new FakeState().Set(User, Dvr, "AppCaptureEnabled", 1), false, "captura manual ligada não é gravação contínua");
        Same(new FakeState().Set(User, Dvr, "HistoricalCaptureEnabled", 1), true, "ligada pelo usuário");
        Same(new FakeState().Set(User, Dvr, "HistoricalCaptureEnabled", 1).Set(User, Dvr, "AppCaptureEnabled", 0), false, "captura desligada vence");
        Same(new FakeState().Set(User, Dvr, "HistoricalCaptureEnabled", 1).Set(Machine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0), false, "política desligada vence");
        Same(new FakeState().Set(User, Dvr, "HistoricalCaptureEnabled", 0).Set(User, Dvr, "AppCaptureEnabled", 0).Set(User, @"System\GameConfigStore", "GameDVR_Enabled", 0), false, "depois do ajuste lê como aplicada");
        Check(Read(new FakeState().Set(User, Dvr, "HistoricalCaptureEnabled", 1), x3d: true) == TweakState.Incompatible, "Gravação: X3D de dois CCDs continua incompatível");
        Check(GamingService.PausableServices.First(s => s.Name == "SysMain") is { Default: false } sys && sys.Description == TurboGuard.Services.First(s => s.Name == "SysMain").Description, "SysMain: desmarcado por padrão e com o mesmo aviso do Turbo");
    }

    static void Pagefile()
    {
        Check(PagefileReading.Classify(new[] { @"?:\pagefile.sys" }) == PagefileState.SystemManaged && PagefileReading.Classify(new[] { @"C:\pagefile.sys 0 0" }) == PagefileState.SystemManaged, "Paginação: gerenciada pelo sistema");
        Check(PagefileReading.Classify(new[] { @"C:\pagefile.sys 4096 8192" }) == PagefileState.Configured, "Paginação: tamanho fixo");
        Check(PagefileReading.Classify(Array.Empty<string>()) == PagefileState.Off && PagefileReading.Classify(new[] { "" }) == PagefileState.Off, "Paginação: desligada");
        Check(PagefileReading.Classify(null) == PagefileState.Unknown && PagefileReading.Classify("texto") == PagefileState.Unknown, "Paginação: leitura vazia ou inesperada não prova nada");
        bool Warned(PagefileState state) => DiagnosticsEngine.Run(new DiagnosticInputs { Pagefile = state }).Findings.Any(f => f.Id == "memory.pagefile-off");
        Check(Warned(PagefileState.Off) && !Warned(PagefileState.Unknown) && !Warned(PagefileState.Configured) && !Warned(PagefileState.SystemManaged), "Diagnóstico: avisa só com a paginação confirmada como desligada");
    }

    static void History(string root)
    {
        var path = Path.Combine(root, "smart-history.json");
        File.WriteAllText(path, """{"Runs":[{"At":"2026-05-01T10:00:00","Goal":0,"Selected":["game.mode"],"Verified":["game.mode"],"NotVerified":[]}],"LastAnalysis":{"At":"2026-05-01T09:00:00","Goal":0,"Recommended":3,"Applied":9}}""");
        var history = new SmartHistory(path);
        Check(history.Runs.Single() is { Kind: null, FreedBytes: null, Verified.Length: 1 }, "Histórico antigo continua sendo lido");
        history.RecordRun(new SmartHistory.Run(DateTime.Now, OptimizationGoal.Custom, new[] { AutoOptimizer.CleanId }, new[] { AutoOptimizer.CleanId }, Array.Empty<string>()) { Kind = "auto", FreedBytes = 42 });
        Check(history.Runs.Count == 2 && history.Runs[0] is { Kind: "auto", FreedBytes: 42 } && history.Runs[1].Kind is null && history.LastAnalysis?.Recommended == 3, "Histórico: execução nova convive com o arquivo antigo");
    }

    static void CleanPartial(string root)
    {
        var dir = Path.Combine(root, "limpeza"); Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "velho.tmp"); File.WriteAllText(file, "conteudo"); File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-5));
        var info = new FileInfo(file);
        var category = new CleanCategory("Teste", dir, new[] { new CleanFile(file, info.Length, info.LastWriteTimeUtc) }, 0);
        var log = new ActivityLog(Path.Combine(root, "limpeza.log"));
        var lines = new List<string>(); log.EntryAdded += lines.Add;
        var cleaner = new QuickCleanService(log);
        var partial = Wait(cleaner.CleanAsync(new[] { category }, null, new CancellationToken(true), partialOnCancel: true));
        Check(partial is { Found: 0, Removed: 0 } && File.Exists(file), "Limpeza cancelada: devolve o parcial e não apaga mais nada");
        Check(lines.Count(l => l.Contains("WARN") && l.Contains("Limpeza interrompida")) == 1 && !lines.Any(l => l.Contains("SUCCESS")), "Limpeza cancelada: o registro sai como aviso, não como sucesso");
        Check(Wait(cleaner.CleanAsync(new[] { category }, partialOnCancel: true)) is { Removed: 1 } && !File.Exists(file) && lines.Any(l => l.Contains("SUCCESS")), "Limpeza sem cancelamento apaga normalmente");
    }
}
