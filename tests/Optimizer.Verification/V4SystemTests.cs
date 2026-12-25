using System.IO;
using System.Text.Json;
using PQueirozOptimizer;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

/// <summary>Overlay (migração, limites, posição, métricas), Modo Turbo (proteção, diário, queda) e Raio-X. O Windows é sempre falso.</summary>
internal static partial class V4SystemTests
{
    private static int _count;
    private static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException("FALHOU: " + what); _count++; }

    public static void Run(string root)
    {
        _count = 0;
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        OverlayMigration(Path.Combine(root, "overlay")); OverlayLimits(); OverlayPosition(); OverlayValues(); Hotkeys(); Frames(); Matches(Path.Combine(root, "matches.json"));
        Guard(); TurboCycle(Path.Combine(root, "turbo")); TurboCrash(Path.Combine(root, "crash")); TurboClose(Path.Combine(root, "close")); GameWatch(); Xray(); Catalog();
        Console.WriteLine($"PASS Overlay e Modo Turbo: {_count} verificações com Windows falso");
    }

    // ================= Overlay =================
    private static void OverlayMigration(string dir)
    {
        Directory.CreateDirectory(dir);
        const string legacy = """{"Corner":"BottomRight","Scale":1.25,"ShowFrameTime":false,"ShowLow":true,"ShowCpu":true,"ShowGpu":false,"ShowRam":false,"ShowClock":true}""";
        File.WriteAllText(Path.Combine(dir, "overlay.json"), legacy);
        var store = new OverlayStore(dir);
        var s = store.Load().Default;
        Check(s.Anchor == "BottomRight" && s.Scale == 1.25, "overlay antigo: canto e escala preservados");
        Check(!s.IsVisible("frametime") && s.IsVisible("low1") && s.IsVisible("cpu") && s.IsVisible("cpuclock") && !s.IsVisible("gpu") && !s.IsVisible("gputemp") && !s.IsVisible("ram") && s.IsVisible("fps"), "overlay antigo: métricas preservadas");
        Check(!File.Exists(Path.Combine(dir, "overlay-v2.json")), "ler não grava nada");
        var doc = store.Load(); doc.Default.Scale = 2; doc.Games["cs2"] = OverlayPresets.Apply("minimal", doc.Default);
        Check(store.Save(doc) && File.ReadAllText(Path.Combine(dir, "overlay.json")) == legacy, "o arquivo antigo fica intacto");
        Check(store.Load() is { Default.Scale: 2 } again && again.For("CS2") == again.Games["cs2"] && again.For("outro") == again.Default && again.For(null) == again.Default, "configuração por jogo");
        doc.Default.Scale = 3; store.Save(doc);
        File.WriteAllText(Path.Combine(dir, "overlay-v2.json"), "{ quebrado");
        Check(store.Load().Default.Scale == 2 && store.LastWarning is not null && File.Exists(Path.Combine(dir, "overlay-v2.json.danificado")), "arquivo danificado: volta a gravação anterior e guarda cópia");
        store.Save(store.Load());
        using (File.Open(Path.Combine(dir, "overlay-v2.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var busy = new OverlayStore(dir);
            Check(busy.Load() is not null && busy.LastWarning is not null && !busy.Save(new()), "arquivo em uso não é tratado como danificado nem sobrescrito");
        }
        Check(File.ReadAllText(Path.Combine(dir, "overlay-v2.json.bak")).Contains("\"Scale\": 2"), "gravar por cima de um arquivo danificado não estraga a reserva");
        foreach (var bad in new[] { "", "null", "[]", "5", "{\"Scale\":\"x\"}", "{\"Corner\":7}", "{\"Scale\":1e999}" }) Check(OverlayStore.FromLegacy(bad).Metrics.Count == OverlayMetrics.All.Length, "overlay antigo ilegível não quebra: " + bad);
        var exported = OverlayStore.Export(OverlayPresets.Apply("streamer", new()));
        Check(OverlayStore.Import(exported) is { Scale: 1.5, Layout: "Horizontal" }, "exportar e importar");
        foreach (var bad in new[] { "{}", "nada", "{\"Format\":\"outro\"}", new string(' ', OverlayStore.MaxImportBytes + 1) }) Check(Throws<InvalidDataException>(() => OverlayStore.Import(bad)), "importação inválida é recusada");
    }

    private static void OverlayLimits()
    {
        var s = new OverlaySettings
        {
            Anchor = "Lua", Scale = 99, OffsetX = -5, OffsetY = double.NaN, MarginX = -1, MarginY = 9999, Monitor = "C:\\x", Layout = null!, Font = "Comic", Weight = "?", TextColor = "red", BadColor = "#12345", BackgroundOpacity = 7, TextOpacity = 0,
            CornerRadius = 900, FpsGood = -1, FpsWarn = 500, UsageWarn = 100, UsageBad = 0, TempWarn = 500, TempBad = 1, IntervalMs = 1, LowWindowSeconds = int.MaxValue,
            Metrics = new() { new() { Id = "fps" }, new() { Id = "FPS" }, new() { Id = "hack" }, null!, new() { Id = "cpu", Visible = false } },
        }.Sanitize();
        Check(s.Anchor == "TopLeft" && s.Scale == 3 && s.OffsetX == 0 && s.OffsetY == 0 && s.MarginX == 0 && s.MarginY == 400 && s.Monitor == "game" && s.Layout == "Compact" && s.Font == "Cascadia Mono", "valores fora do limite são corrigidos");
        Check(s.TextColor == "#FFFFFF" && s.BadColor == "#F87171" && s.BackgroundOpacity == 1 && s.TextOpacity == 0.3 && s.CornerRadius == 24 && s.IntervalMs == 250 && s.LowWindowSeconds == 60, "cores, opacidade e intervalos");
        Check(s.FpsWarn < s.FpsGood && s.UsageWarn < s.UsageBad && s.TempWarn < s.TempBad, "limites de cor nunca se cruzam");
        Check(s.Metrics.Count == OverlayMetrics.All.Length && s.Metrics[0].Id == "fps" && s.Metrics[1].Id == "cpu" && s.Metrics.Count(m => m.Visible) == 1, "métricas sem repetição, desconhecidas fora, novas desligadas");
        Check(new OverlaySettings { Monitor = @"\\.\DISPLAY2" }.Sanitize().Monitor == @"\\.\DISPLAY2", "monitor específico");
        var custom = new OverlaySettings { Anchor = "Custom", OffsetX = 0.4, OffsetY = 0.6, Monitor = "primary" }.Sanitize();
        foreach (var (id, _, _) in OverlayPresets.All) Check(OverlayPresets.Apply(id, custom) is { Anchor: "Custom", OffsetX: 0.4, Monitor: "primary" } p && p.IsVisible("fps"), "modelo mantém a posição: " + id);
        var doc = new OverlayDocument { ToggleHotkey = "Ctrl+Shift+F10", EditHotkey = "shift+ctrl+f10", Default = null!, Games = null! }.Sanitize();
        Check(doc.EditHotkey == "" && doc.Default is not null && doc.Games.Count == 0, "atalhos iguais não brigam; documento incompleto abre");
        Check(OverlayDocument.GameKey(@"C:\Jogos\CS2.EXE") == "cs2" && OverlayDocument.GameKey(null) == "", "chave do jogo");
    }

    private static void OverlayPosition()
    {
        var area = new OverlayPlacement.Area(1920, 0, 4480, 1440);
        (int, int) At(string anchor, int shift = 0) => OverlayPlacement.Compute(new OverlaySettings { Anchor = anchor, MarginX = 20, MarginY = 10, OffsetX = 0.5, OffsetY = 1 }, area, 200, 100, 1, shift);
        Check(At("TopLeft") == (1940, 10) && At("BottomRight") == (4260, 1330) && At("TopCenter") == (3100, 10) && At("MiddleLeft") == (1940, 670), "cantos no segundo monitor");
        Check(At("Custom") == (3100, 1340), "posição livre");
        Check(At("TopLeft", 5) == (1945, 15) && At("BottomRight", 5) == (4255, 1325), "proteção OLED anda para dentro");
        Check(OverlayPlacement.Compute(new OverlaySettings { Anchor = "BottomRight" }, new(0, 0, 100, 50), 300, 200) == (0, 0), "overlay maior que a tela não sai dela");
        var f = OverlayPlacement.ToFraction(3100, 1340, area, 200, 100);
        Check(Math.Abs(f.X - 0.5) < 0.001 && Math.Abs(f.Y - 1) < 0.001 && OverlayPlacement.ToFraction(-9999, 9999, area, 200, 100) == (0, 1), "arrastar vira fração");
    }

    private static void OverlayValues()
    {
        var s = new OverlaySettings().Sanitize();
        var empty = new OverlayReading(null, null, new DateTime(2026, 1, 1, 9, 5, 0));
        Check(OverlayMetrics.All.Where(m => m.Id is not ("clock" or "graph")).All(m => !OverlayMetrics.Read(m.Id, empty, s).HasValue) && OverlayMetrics.Read("clock", empty, s).Text == "09:05", "sem leitura mostra o traço, nunca zero");
        var partial = new OverlayReading(new FrameStats(1, "jogo", 45, 22.2, 20), new HardwareSample(97, 50, 8, 16, null, 0, 0, null), DateTime.Now);
        Check(OverlayMetrics.Read("fps", partial, s) is { Text: "45", Tone: OverlayTone.Warn } && OverlayMetrics.Read("cpu", partial, s).Tone == OverlayTone.Bad, "cores por limite");
        Check(OverlayMetrics.Read("gpu", partial with { Hardware = partial.Hardware! with { Gpu = 99 } }, s) is { Text: "99", Tone: OverlayTone.Neutral }, "GPU no máximo não é alerta");
        Check(!OverlayMetrics.Read("low1", partial, s).HasValue && !OverlayMetrics.Read("gpu", partial, s).HasValue && !OverlayMetrics.Read("gputemp", partial, s).HasValue && !OverlayMetrics.Read("ping", partial, s).HasValue, "sensor ausente ou amostra curta mostra o traço");
    }

    private static void Hotkeys()
    {
        Check(OverlayHotkey.Parse("shift + ctrl + f10") is { VirtualKey: 0x79 } k && k.ToString() == "Ctrl+Shift+F10" && (k.Modifiers & 7) == 6, "atalho lido e normalizado");
        foreach (var bad in new[] { null, "", "F10", "Shift+A", "Ctrl", "Ctrl+A+B", "Ctrl+F99", "Ctrl+Escape" }) Check(OverlayHotkey.Parse(bad) is null, "atalho recusado: " + bad);
    }

    private static void Frames()
    {
        var few = FrameMonitor.Compute(1, "j", Enumerable.Range(0, 50).Select(i => i * 10.0).ToArray());
        Check(few is { Low1: null, Low01: null }, "poucos quadros: sem lows");
        var times = new List<double> { 0 };
        for (var i = 1; i <= 3000; i++) times.Add(times[^1] + (i % 50 == 0 ? 40 : 10));
        var stats = FrameMonitor.Compute(1, "j", times)!;
        Check(Math.Abs(stats.Low1!.Value - 25) < 0.1 && Math.Abs(stats.Low01!.Value - 25) < 0.1 && Math.Abs(stats.AverageFps!.Value - 1000 / 10.6) < 0.2, "média, 1% e 0,1% low conferem com a conta");
        Check(stats.Recent.Count == 180 && stats.Recent.All(v => v is > 9.9 and < 40.1), "gráfico recebe os tempos reais");
    }

    private static void Matches(string path)
    {
        var r = new MatchRecorder();
        r.Begin(7, "cs2", DateTime.Now, true);
        var times = new List<double> { 1000 };
        for (var i = 1; i <= 20000; i++) times.Add(times[^1] + (i % 1000 == 0 ? 60 : 10));
        // As janelas se repetem entre leituras: cada quadro conta uma vez só
        for (var i = 0; i < times.Count; i += 500) r.Add(times.Skip(Math.Max(0, i - 700)).Take(1200).ToList(), true);
        r.Add(new[] { times[^1] + 5000 }, true);
        var report = r.End()!;
        Check(report.Frames == 20000 && Math.Abs(report.AverageFps - 1000 / 10.05) < 0.2 && report.Stutters == 20 && report.Turbo, "partida: quadros, média e engasgos");
        Check(r.End() is null, "partida encerrada uma vez só");
        r.Begin(7, "cs2", DateTime.Now, false); r.Add(times.Take(100).ToList(), false); Check(r.End() is null, "partida curta é descartada");
        r.Begin(7, "cs2", DateTime.Now, true); r.Add(times.Take(15000).ToList(), true); r.Pause(); r.Add(times.Skip(15000).Take(3000).ToList(), false); r.Add(times.Skip(18000).ToList(), false);
        var paused = r.End()!; Check(paused.Frames is > 16990 and < 17010 && !paused.Turbo, "Alt+Tab não conta; Turbo só vale do início ao fim");
        var store = new MatchStore(path);
        for (var i = 0; i < MatchStore.Max + 5; i++) store.Add(report with { Seconds = i });
        Check(store.List().Count == MatchStore.Max && store.List()[^1].Seconds == MatchStore.Max + 4, "guarda só as últimas partidas");
        File.WriteAllText(path, "lixo"); Check(store.List().Count == 0, "arquivo de partidas danificado");
        MatchReport M(bool turbo, double low) => report with { Turbo = turbo, Low1Fps = low };
        Check(MatchStore.Compare(new[] { M(true, 90), M(false, 80), M(false, 82) }).Count == 0, "não compara com uma partida só");
        Check(MatchStore.Compare(new[] { M(true, 90), M(true, 94), M(false, 80), M(false, 82) }) is [{ Low1With: 92, Low1Without: 81 }], "comparação com e sem Turbo");
    }

    // ================= Turbo =================
    private static TurboProcess P(int pid, string name, string? path = "", int parent = 0, int session = 1, string? title = null, double mb = 500, double cpu = 2, string? company = null) =>
        new(pid, parent, pid * 10, name, path == "" ? $@"D:\Apps\{name}\{name}.exe" : path, session, title, mb, cpu, company);

    private static void Guard()
    {
        var scene = new TurboScene(900, 1, 700, @"C:\Windows", new[] { @"D:\Games\CS" }, new[] { "valheim" });
        var list = new List<TurboProcess> { P(900, "Qrztweaks"), P(700, "navegador", title: "Vídeo"), P(701, "ajudante", parent: 700), P(702, "navegador", path: @"D:\Apps\navegador\navegador.exe") };
        TurboVerdict V(TurboProcess p) { var all = list.Append(p).GroupBy(x => x.Pid).ToDictionary(g => g.Key, g => g.Last()); return TurboGuard.Check(p, scene, all).Verdict; }
        foreach (var name in new[] { "csrss", "LSASS", "svchost", "dwm", "explorer", "audiodg", "MsMpEng", "vgc", "BEService", "EasyAntiCheat_EOS", "faceitclient", "GameMon64.des", "nvcontainer", "Discord", "obs64", "steam", "pwsh", "cmd", "node", "openvpn" })
            Check(V(P(10, name)) == TurboVerdict.Protected, "protegido: " + name);
        Check(V(P(11, "x", path: null)) == TurboVerdict.Protected, "sem caminho legível é protegido");
        Check(V(P(12, "x", session: 0)) == TurboVerdict.Protected && V(P(13, "x", session: 2)) == TurboVerdict.Protected, "serviço e outra conta são protegidos");
        Check(V(P(14, "x", path: @"C:\Windows\System32\x.exe")) == TurboVerdict.Protected && V(P(15, "x", path: @"C:\WindowsX\x.exe")) == TurboVerdict.Allowed, "pasta do Windows, sem confundir prefixo");
        Check(V(P(16, "x", path: @"D:\Games\CS\bin\x.exe")) == TurboVerdict.Protected && V(P(17, "Valheim")) == TurboVerdict.Protected, "jogos da biblioteca e dos perfis");
        Check(V(P(18, "x", company: "Kaspersky Lab")) == TurboVerdict.Protected && V(P(19, "x", company: "Logitech Inc.")) == TurboVerdict.Protected && V(P(20, "x", path: @"D:\J\BattlEye\x.exe")) == TurboVerdict.Protected, "fabricante de segurança, periférico e pasta de anti-cheat");
        Check(V(list[1]) == TurboVerdict.Protected && V(list[2]) == TurboVerdict.Protected && V(list[3]) == TurboVerdict.Protected, "programa na tela e a família dele");
        Check(V(list[0]) == TurboVerdict.Protected && V(P(899, "pai")) == TurboVerdict.Allowed, "o próprio app");
        foreach (var title in new[] { "*relatorio.txt", "● main.cs", "projeto* - Editor", "foto (não salvo)" }) Check(V(P(21, "x", title: title)) == TurboVerdict.Protected, "trabalho não salvo: " + title);
        Check(V(P(22, "WINWORD")) == TurboVerdict.NeverClose && V(P(23, "OneDrive")) == TurboVerdict.Allowed, "editor nunca é fechado; sincronizador pode");
        list.Add(P(600, "Discord")); Check(V(P(601, "msedgewebview2", parent: 600)) == TurboVerdict.Protected && V(P(602, "msedgewebview2")) == TurboVerdict.NeverClose, "componente de outro programa segue o dono e nunca é fechado");
        var full = scene with { Fullscreen = new[] { 650 } }; var game = P(650, "avulso"); var sibling = P(651, "avulso");
        Check(TurboGuard.Check(sibling, full, new[] { game, sibling }.ToDictionary(p => p.Pid)).Verdict == TurboVerdict.Protected && V(P(652, "RobloxPlayerBeta")) == TurboVerdict.Protected, "jogo avulso em tela cheia e jogo fora das lojas");
        foreach (var name in new[] { "WinDefend", "RpcSs", "Audiosrv", "vgc", "Dhcp", "wuauserv", "" }) Check(!TurboGuard.CanPause(name), "serviço fora da lista: " + name);
    }

    private sealed class FakeSystem : ITurboSystem
    {
        public List<TurboProcess> List = new();
        public Dictionary<int, TurboPriority> Priority = new();
        public Dictionary<string, bool> Running = new() { ["WSearch"] = true, ["SysMain"] = true };
        public HashSet<string> Dependents = new();
        public HashSet<int> Dead = new(), Windows = new(), Stubborn = new();
        public List<string> Log = new();
        public Guid Plan = Balanced; public int Pid = 900; public DateTime Boot = DateTime.UtcNow.AddHours(-1);
        public Action? BeforeChange; public string? FailStart; public string? CrashOn;
        public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e"), High = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

        private void Change(string what) { BeforeChange?.Invoke(); if (CrashOn == what) { BeforeChange = null; CrashOn = null; throw new InvalidProgramException("queda simulada"); } Log.Add(what); }
        public TurboScene Scene() => new(Pid, 1, null, @"C:\Windows", Array.Empty<string>(), Array.Empty<string>());
        public IReadOnlyList<TurboProcess> Processes() => List.Where(p => !Dead.Contains(p.Pid)).ToList();
        public TurboMeasure Measure() => new(10, 16, List.Count - Dead.Count, 20);
        public bool EcoDisabledBySystem => false;
        public int OwnPid => Pid;
        public long OwnStartTicks => Pid * 10;
        public DateTime BootTimeUtc => Boot;
        public bool IsAlive(int pid, long start) => List.Any(p => p.Pid == pid && p.StartTicks == start) && !Dead.Contains(pid);
        public TurboPriority? ReadPriority(int pid, long start) => IsAlive(pid, start) ? Priority.GetValueOrDefault(pid, new(0x20, 0, 0)) : null;
        public bool SetPriority(int pid, long start, TurboPriority value) { if (!IsAlive(pid, start)) return false; Change("eco:" + pid); Priority[pid] = value; return true; }
        public bool RequestClose(int pid, long start) { if (!Windows.Contains(pid)) return false; Change("pedir:" + pid); if (!Stubborn.Contains(pid)) { Dead.Add(pid); Windows.Remove(pid); } return true; }
        public bool WaitExit(int pid, long start, int ms) => Dead.Contains(pid);
        public bool HasVisibleWindow(int pid) => Windows.Contains(pid);
        public bool Terminate(int pid, long start) { if (!TermOk) return false; Change("matar:" + pid); Dead.Add(pid); return true; }
        public bool Relaunch(string path) { Log.Add("abrir:" + path); return true; }
        public bool IsPathRunning(string path) => Processes().Any(p => p.Path == path);
        public TurboServiceState Service(string name) => new(Running.ContainsKey(name), Running.GetValueOrDefault(name), Dependents.Contains(name));
        public void StopService(string name) { Change("parar:" + name); Running[name] = false; }
        public void StartService(string name) { if (FailStart == name) throw new InvalidOperationException("ocupado"); Log.Add("ligar:" + name); Running[name] = true; }
        public Guid? ActivePlan => Plan;
        public HashSet<Guid> Removed = new(); public bool TermOk = true;
        public bool PlanExists(Guid plan) => !Removed.Contains(plan);
        public void SetPlan(Guid plan) { if (Removed.Contains(plan)) throw new InvalidOperationException("plano inexistente"); Change("plano"); Plan = plan; if (PlanThrowsAfter) { PlanThrowsAfter = false; throw new InvalidOperationException("erro depois de ativar"); } }
        public bool PlanThrowsAfter;
        public (Guid? Target, string? Note) PlanTarget() => (High, null);
    }

    private static TurboService Service(FakeSystem system, string dir, Func<string?>? blocked = null) => new(system, Path.Combine(dir, "sessao.json"), protectDirectory: d => Directory.CreateDirectory(d), blocked: blocked);
    private static TurboChoice Choice(FakeSystem s, TurboAction action, string[]? services = null, bool force = false, bool reopen = true) =>
        new(s.List.ToDictionary(p => p.Path ?? "?" + p.Name, _ => action, StringComparer.OrdinalIgnoreCase), services ?? new[] { "WSearch", "WinDefend" }, true, force, reopen, true);

    private static void TurboCycle(string dir)
    {
        var fake = new FakeSystem { List = { P(1000, "OneDrive"), P(1001, "Teams", mb: 10, cpu: 0), P(1002, "vgc"), P(1003, "Lento") } };
        fake.Priority[1003] = new(TurboService.Idle, 0, 0);
        var turbo = Service(fake, dir);
        var analysis = turbo.Analyze();
        Check(fake.Log.Count == 0 && analysis.Items.Select(i => i.Name).OrderBy(n => n).SequenceEqual(new[] { "Lento", "OneDrive" }) && analysis.Protected.Any(p => p.Name == "vgc") && turbo.Load() is null, "analisar não muda nada e esconde o que é leve");
        // Antes de cada mudança, o diário em disco já precisa citá-la
        fake.BeforeChange = () => Check(turbo.Load() is { } j && j.Changes.Any(c => c.State == TurboChange.Pending), "o diário vem antes da mudança");
        turbo.Start(Choice(fake, TurboAction.Eco));
        fake.BeforeChange = null;
        Check(fake.Priority[1000] == new TurboPriority(TurboService.BelowNormal, 1, 1) && fake.Priority[1003].PriorityClass == TurboService.Idle && !fake.Log.Contains("eco:1002"), "economia aplicada; quem já era baixo não sobe; anti-cheat intocado mesmo pedido");
        Check(!fake.Running["WSearch"] && !fake.Log.Contains("parar:WinDefend") && fake.Plan == FakeSystem.High, "serviço e plano; fora da lista é ignorado");
        Check(Throws<InvalidOperationException>(() => turbo.Start(Choice(fake, TurboAction.Eco))), "não liga duas vezes");
        Check(turbo.Load() is { Before: not null, After: not null }, "antes e depois medidos");
        fake.FailStart = "WSearch";
        Check(turbo.Stop() is [{ Name: "WSearch" }] && turbo.Load()!.RecoveryPending, "falha ao devolver fica pendente");
        fake.FailStart = null;
        Check(turbo.Stop().Count == 0 && fake.Running["WSearch"] && fake.Plan == FakeSystem.Balanced && fake.Priority[1000] == new TurboPriority(0x20, 0, 0) && fake.Priority[1003] == new TurboPriority(TurboService.Idle, 0, 0) && turbo.Load() is null, "nova tentativa devolve tudo");

        // Só uma das duas coisas mudou no meio: a outra ainda volta
        Check(TurboService.Undo(new(0x20, 0, 0), new(0x4000, 1, 1), new(0x4000, 1, 0)) == new TurboPriority(0x20, 1, 0) && TurboService.Undo(new(0x20, 0, 0), new(0x4000, 1, 1), new(0x80, 1, 1)) == new TurboPriority(0x80, 0, 0), "prioridade e economia voltam em separado");
        Check(TurboService.Undo(new(0x20, 0, 0), new(0x4000, 0, 0), new(0x4000, 0, 0)) == new TurboPriority(0x20, 0, 0), "Windows que recusou a economia: a prioridade volta");
        var audio = Service(new FakeSystem { List = { P(1, "x") , P(1500, "chrome") with { UsingAudio = true } } }, dir + "-som").Analyze();
        Check(audio.Items.Single(i => i.Name == "chrome") is { UsingAudio: true, Suggested: false }, "programa com som não vem marcado");
        // O que o usuário mudar durante o Turbo é dele
        turbo.Start(Choice(fake, TurboAction.Eco)); fake.Plan = Guid.NewGuid(); var mine = fake.Plan; fake.Priority[1000] = new(0x80, 0, 0); fake.Running["WSearch"] = true; var before = fake.Log.Count;
        Check(turbo.Stop().Count == 0 && fake.Plan == mine && fake.Priority[1000].PriorityClass == 0x80 && !fake.Log.Skip(before).Contains("ligar:WSearch"), "não desfaz o que o usuário mudou no meio");
        Check(Throws<InvalidOperationException>(() => Service(fake, dir + "-b", () => "Modo Jogo").Start(Choice(fake, TurboAction.Eco))) && !File.Exists(Path.Combine(dir + "-b", "sessao.json")), "não liga junto com o Modo Jogo");
        fake.Dependents.Add("WSearch"); before = fake.Log.Count; turbo.Start(Choice(fake, TurboAction.None)); turbo.Stop();
        Check(!fake.Log.Skip(before).Any(l => l.StartsWith("parar")), "serviço com dependentes não é parado");
        // Cancelar no meio desfaz
        fake.Dependents.Clear(); fake.Plan = FakeSystem.Balanced;
        Check(Throws<OperationCanceledException>(() => turbo.Start(Choice(fake, TurboAction.Eco), token: new CancellationToken(true))) && turbo.Load() is null && fake.Plan == FakeSystem.Balanced, "cancelar devolve e limpa o diário");
    }

    private static void TurboCrash(string dir)
    {
        // Queda exatamente na troca do plano: o diário tem tudo como pendente ou aplicado
        FakeSystem Crashed(string sub, string on)
        {
            var f = new FakeSystem { List = { P(1000, "OneDrive") } };
            var t = Service(f, Path.Combine(dir, sub));
            var file = Path.Combine(dir, sub, "sessao.json"); byte[]? saved = null, reserve = null;
            f.BeforeChange = () => { saved = File.ReadAllBytes(file); reserve = File.ReadAllBytes(file + ".bak"); };
            f.CrashOn = on;
            try { t.Start(Choice(f, TurboAction.Eco)); } catch (InvalidProgramException) { }
            // O processo morto não teria desfeito nada: recria o estado do instante da queda
            File.WriteAllBytes(file, saved!); File.WriteAllBytes(file + ".bak", reserve!); f.BeforeChange = null; f.CrashOn = null;
            f.Priority[1000] = new(TurboService.BelowNormal, 1, 1); f.Running["WSearch"] = false; f.Plan = FakeSystem.High;
            return f;
        }
        var fake = Crashed("a", "plano");
        Check(Service(fake, Path.Combine(dir, "a")).Recover() is null, "a sessão do próprio processo não é 'recuperada'");
        fake.Pid = 901; // o app abriu de novo
        Check(Service(fake, Path.Combine(dir, "a")).Recover() is { Count: 0 } && fake.Running["WSearch"] && fake.Plan == FakeSystem.Balanced && fake.Priority[1000].PriorityClass == 0x20, "queda: tudo devolvido na próxima abertura");
        Check(Service(fake, Path.Combine(dir, "a")).Recover() is null, "recuperar de novo não faz nada");

        fake = Crashed("b", "plano"); fake.Pid = 901; fake.Boot = DateTime.UtcNow.AddMinutes(1); fake.List[0] = fake.List[0] with { StartTicks = 77 }; fake.Running["WSearch"] = true;
        fake.Log.Clear();
        Check(Service(fake, Path.Combine(dir, "b")).Recover() is { Count: 0 } && fake.Plan == FakeSystem.Balanced && fake.Log.All(l => l == "plano"), "depois de reiniciar, só o plano precisa voltar");

        // Outro processo reaproveitou o número: não é tocado
        fake = Crashed("c", "plano"); fake.Pid = 901; fake.List[0] = fake.List[0] with { StartTicks = 99 }; fake.Log.Clear();
        Service(fake, Path.Combine(dir, "c")).Recover(); Check(!fake.Log.Any(l => l.StartsWith("eco")), "número de processo reaproveitado não é alterado");

        // Diário principal cortado ao meio: vale a reserva; os dois ruins não travam o app
        fake = Crashed("d", "plano"); fake.Pid = 901; File.WriteAllText(Path.Combine(dir, "d", "sessao.json"), "{\"Changes\":[{");
        Check(Service(fake, Path.Combine(dir, "d")).Recover() is { Count: 0 } && fake.Running["WSearch"], "diário cortado: usa a reserva");
        fake = Crashed("e", "plano"); fake.Pid = 901; foreach (var n in new[] { "sessao.json", "sessao.json.bak" }) File.WriteAllText(Path.Combine(dir, "e", n), "x");
        Check(Service(fake, Path.Combine(dir, "e")).Recover() is { Count: 0 } && Service(fake, Path.Combine(dir, "e")).Load() is null, "diário ilegível não prende o Turbo ligado");

        // Diário adulterado: serviço fora da lista não é iniciado nem caminho estranho é aberto
        Directory.CreateDirectory(Path.Combine(dir, "f"));
        var evil = new TurboJournal { StartedAtUtc = DateTime.UtcNow, OwnerPid = 1, ReopenClosed = true, Changes = { new() { Kind = TurboChange.Service, Name = "Malware", State = TurboChange.Applied }, new() { Kind = TurboChange.Close, Name = "x", Path = @"\\servidor\x.exe", State = TurboChange.Applied }, new() { Kind = TurboChange.Close, Name = "y", Path = @"C:\x.bat", State = TurboChange.Applied } } };
        File.WriteAllText(Path.Combine(dir, "f", "sessao.json"), JsonSerializer.Serialize(evil)); fake.Log.Clear(); fake.Running["Malware"] = false;
        Service(fake, Path.Combine(dir, "f")).Recover(); Check(fake.Log.Count == 0, "diário adulterado não executa nada");
    }

    private static void TurboClose(string dir)
    {
        var fake = new FakeSystem { List = { P(1000, "Fecha"), P(1001, "Pergunta"), P(1002, "Oculto"), P(1003, "WINWORD") }, Windows = { 1000, 1001, 1003 }, Stubborn = { 1001 } };
        var turbo = Service(fake, dir);
        var journal = turbo.Start(Choice(fake, TurboAction.Close, Array.Empty<string>()));
        string State(string name) => journal.Changes.Single(c => c.Name == name && c.Kind == TurboChange.Close).State;
        Check(State("Fecha") == TurboChange.Applied && State("Pergunta") == TurboChange.Skipped && State("Oculto") == TurboChange.Skipped && !fake.Log.Any(l => l.StartsWith("matar")), "sem a opção, nada é encerrado à força");
        Check(journal.Changes.Single(c => c.Name == "WINWORD").Kind == TurboChange.Eco && !fake.Log.Contains("pedir:1003"), "editor marcado para fechar só entra em economia");
        turbo.Stop();
        Check(fake.Log.Count(l => l.StartsWith("abrir:")) == 1 && fake.Log.Any(l => l.EndsWith("Fecha.exe")), "reabre só o que fechou");
        fake.Log.Clear();
        journal = turbo.Start(Choice(fake, TurboAction.Close, Array.Empty<string>(), force: true, reopen: false)); turbo.Stop();
        Check(fake.Log.Contains("matar:1002") && !fake.Log.Contains("matar:1001") && !fake.Log.Any(l => l.StartsWith("abrir")), "com a opção, só o que não tem janela é encerrado");
        Check(!TurboService.CanReopen(@"C:\Program Files\WindowsApps\x\x.exe") && !TurboService.CanReopen(@"x.exe") && TurboService.CanReopen(@"C:\a\x.exe"), "o que pode ser reaberto");
    }

    private static void GameWatch()
    {
        var w = new TurboGameWatch();
        Check(!w.Poll(false) && !w.Poll(false) && !w.Poll(false), "sem jogo ainda: não encerra");
        Check(!w.Poll(true) && !w.Poll(false) && !w.Poll(true) && !w.Poll(false) && w.Poll(false), "encerra só na segunda ausência seguida");
        var games = LiveTurboSystem.GameDirectories(new[] { new LibraryGame("Steam", "1", "A", @"D:\Games\A\", null), new LibraryGame("Epic", "2", "B", @"C:\", null), new LibraryGame("X", "3", "C", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), null) });
        Check(games.SequenceEqual(new[] { @"D:\Games\A" }), "pastas genéricas não viram pasta de jogo");
    }

    private static void Xray()
    {
        var good = new XrayFacts(new("d", 2560, 1440, 165, 165), true, false, false, false, 12, 32, false, true, false);
        Check(GameXray.Evaluate(good).All(f => f.Tone == XrayTone.Good), "PC em ordem: nada para ver");
        var bad = GameXray.Evaluate(new(new("d", 2560, 1440, 60, 165), false, true, true, true, 1, 8, true, false, true));
        Check(bad.Count(f => f.Tone == XrayTone.Attention) == 6 && bad[0].Tone == XrayTone.Attention && bad.Single(f => f.Id == "hvci").Tone == XrayTone.Info, "problemas primeiro; segurança é só informação");
        Check(GameXray.Evaluate(new(null, null, null, false, false, null, null, false, null, null)).Count == 0, "sem leitura, nada é inventado");
        Check(bad.All(f => f.Link is null || f.Link.StartsWith("ms-settings:")), "links só para as Configurações do Windows");
    }

    private static void Catalog()
    {
        foreach (var id in new[] { "mm.responsiveness", "net.throttling" })
        {
            var tweak = TweakCatalog.All.Single(t => t.Id == id);
            Check(tweak.Goals == GoalSet.None, id + ": disponível, mas sem recomendação");
            Check(ProfileTemplates.All().All(p => !p.Tweaks.Contains(id)), id + ": fora dos perfis prontos");
        }
    }

    /// <summary>Sessão de exemplo para fotografar o cartão "ligado" (o Turbo real nunca é ligado nos testes).</summary>
    public static TurboJournal SampleJournal() => new()
    {
        StartedAtUtc = DateTime.UtcNow, EndWithGame = true, Before = new(11.2, 16, 254, 23), After = new(9.4, 16, 219, 9),
        Changes = { new() { Kind = TurboChange.Eco, Name = "chrome", State = TurboChange.Applied }, new() { Kind = TurboChange.Eco, Name = "OneDrive", State = TurboChange.Applied }, new() { Kind = TurboChange.Close, Name = "Teams", State = TurboChange.Applied },
            new() { Kind = TurboChange.Service, Name = "WSearch", State = TurboChange.Applied }, new() { Kind = TurboChange.Plan, Name = "Plano de energia", State = TurboChange.Applied } },
    };

    /// <summary>Análise de exemplo na página do Turbo, sem ler os programas deste PC.</summary>
    public static void FillSampleTurbo(MainWindow window)
    {
        var fake = new FakeSystem { List = { P(1000, "chrome", mb: 1840, cpu: 3.4), P(1001, "OneDrive", mb: 212, cpu: 0.6), P(1002, "Teams", mb: 640, cpu: 1.1), P(1003, "Spotify", mb: 318, cpu: 0.9), P(1004, "WINWORD", mb: 276, cpu: 0.4), P(1005, "Discord", mb: 402, cpu: 0.8) } };
        var analysis = Service(fake, Path.Combine(Path.GetTempPath(), "qrz-foto-" + Environment.ProcessId)).Analyze();
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var choices = (Dictionary<string, TurboAction>)typeof(MainWindow).GetField("_turboPrograms", flags)!.GetValue(window)!;
        foreach (var item in analysis.Items) choices[item.Key] = item.Suggested ? TurboAction.Eco : TurboAction.None;
        ((HashSet<string>)typeof(MainWindow).GetField("_turboServices", flags)!.GetValue(window)!).Add("WSearch");
        typeof(MainWindow).GetField("_turboAnalysis", flags)!.SetValue(window, analysis with { Measure = new(10.1, 16, 231, 14) });
    }

    private static bool Throws<T>(Action action) where T : Exception { try { action(); return false; } catch (T) { return true; } }
}
