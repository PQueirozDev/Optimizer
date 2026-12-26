using System.Diagnostics;
using System.IO;
using System.Text.Json;
using PQueirozOptimizer;
using PQueirozOptimizer.Services;

internal static partial class V4SystemTests
{
    private static int _ok, _bad;
    /// <summary>Espera a condição, com prazo folgado para PC ocupado. Quem chama confere o resultado depois.</summary>
    private static void Until(Func<bool> done, int seconds = 30)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(seconds) && !done();) Thread.Sleep(20);
    }

    private static void T(string what, Func<bool> test)
    {
        try { if (test()) { _ok++; } else { _bad++; Console.WriteLine("FALHOU " + what); } }
        catch (Exception ex) { _bad++; Console.WriteLine($"FALHOU {what} -> {ex.GetType().Name}: {ex.Message.Split('\n')[0]}"); }
    }

    public static void Regressions(string root)
    {
        root = Path.Combine(root, DateTime.Now.ToString("HHmmss")); Directory.CreateDirectory(root);
        string D(string s) => Path.Combine(root, s);
        string F(string s) => Path.Combine(root, s, "sessao.json");
        FakeSystem New() => new() { List = { P(1000, "OneDrive"), P(1001, "Editor") }, Windows = { 1001 } };
        TurboChoice Mixed(FakeSystem f) => new(new Dictionary<string, TurboAction>(StringComparer.OrdinalIgnoreCase) { [f.List[0].Path!] = TurboAction.Eco, [f.List[1].Path!] = TurboAction.Close }, new[] { "WSearch", "SysMain" }, true, false, true, true);
        bool Normal(FakeSystem f) => f.Plan == FakeSystem.Balanced && f.Running["WSearch"] && f.Running["SysMain"] && f.ReadPriority(1000, 10000) == new TurboPriority(0x20, 0, 0);

        Console.WriteLine("== Diário: ordem e queda em cada etapa");
        T("cada mudança está no diário (principal e reserva) antes de acontecer", () =>
        {
            var f = New(); var t = Service(f, D("ordem")); var good = true; var step = 0;
            f.BeforeChange = () =>
            {
                step++;
                var kind = step switch { 1 => TurboChange.Eco, 2 => TurboChange.Close, 3 or 4 => TurboChange.Service, _ => TurboChange.Plan };
                foreach (var file in new[] { F("ordem"), F("ordem") + ".bak" })
                    good &= JsonSerializer.Deserialize<TurboJournal>(File.ReadAllText(file))!.Changes.Any(c => c.Kind == kind && c.State == TurboChange.Pending);
            };
            t.Start(Mixed(f)); f.BeforeChange = null;
            return good && step == 5;
        });
        foreach (var stage in new[] { "eco:1000", "pedir:1001", "parar:WSearch", "parar:SysMain", "plano" })
            foreach (var after in new[] { false, true })
                T($"queda {(after ? "logo depois" : "logo antes")} de {stage}: próxima abertura devolve tudo", () =>
                {
                    var name = "q" + stage.Replace(':', '_') + after; var f = New(); var t = Service(f, D(name)); byte[]? disk = null; var frozen = false;
                    var snap = (Plan: f.Plan, Run: new Dictionary<string, bool>(f.Running), Pri: new Dictionary<int, TurboPriority>(f.Priority), Dead: new HashSet<int>(f.Dead));
                    var last = "";
                    f.BeforeChange = () =>
                    {
                        if (frozen) return;
                        // o estado de agora = depois da mudança anterior
                        if (after && last == stage) { frozen = true; return; }
                        disk = File.ReadAllBytes(F(name)); snap = (f.Plan, new(f.Running), new(f.Priority), new(f.Dead));
                        last = disk is null ? "" : new[] { "eco:1000", "pedir:1001", "parar:WSearch", "parar:SysMain", "plano" }[Math.Min(4, f.Log.Count(l => !l.StartsWith("abrir")))];
                        if (!after && last == stage) frozen = true;
                    };
                    t.Start(Mixed(f)); f.BeforeChange = null;
                    if (after) switch (stage) { case "eco:1000": snap.Pri[1000] = new(TurboService.BelowNormal, 1, 1); break; case "pedir:1001": snap.Dead.Add(1001); break; case "plano": snap.Plan = FakeSystem.High; break; default: snap.Run[stage[6..]] = false; break; }
                    File.WriteAllBytes(F(name), disk!); File.WriteAllBytes(F(name) + ".bak", disk!);
                    f.Plan = snap.Plan; f.Running = snap.Run; f.Priority = snap.Pri; f.Dead = snap.Dead; f.Pid = 901; f.Log.Clear();
                    var r = Service(f, D(name)).Recover();
                    var reopened = f.Log.Contains("abrir:" + f.List[1].Path);
                    return r is { Count: 0 } && Normal(f) && !File.Exists(F(name)) && reopened == snap.Dead.Contains(1001);
                });

        Console.WriteLine("== Diário danificado");
        foreach (var (label, text) in new[] { ("vazio", ""), ("null", "null"), ("{}", "{}"), ("Changes null", "{\"Changes\":null}"), ("[null]", "{\"Changes\":[null]}"), ("lista", "[]"), ("bytes nulos (queda de energia)", new string('\0', 400)) })
            T($"principal = {label}, reserva boa: devolve pela reserva", () =>
            {
                var n = "dan" + Math.Abs(label.GetHashCode()); var f = New(); Service(f, D(n)).Start(Mixed(f)); f.Pid = 901; File.WriteAllText(F(n), text);
                Service(f, D(n)).Recover(); return Normal(f) && !File.Exists(F(n));
            });
        foreach (var (label, text) in new[] { ("null", "null"), ("[null]", "{\"Changes\":[null]}"), ("bytes nulos", new string('\0', 400)) })
            T($"os dois = {label}: não trava, e dá para ligar de novo", () =>
            {
                var n = "dois" + Math.Abs(label.GetHashCode()); var f = New(); Service(f, D(n)).Start(Mixed(f)); f.Pid = 901; File.WriteAllText(F(n), text); File.WriteAllText(F(n) + ".bak", text);
                Service(f, D(n)).Recover(); Service(f, D(n)).Start(Mixed(f)); return true;
            });
        T("só a reserva existe: recupera", () => { var f = New(); Service(f, D("sores")).Start(Mixed(f)); f.Pid = 901; File.Delete(F("sores")); Service(f, D("sores")).Recover(); return Normal(f) && !File.Exists(F("sores") + ".bak"); });
        T("os dois danificados com o app aberto: Desligar avisa ou libera o Turbo", () =>
        {
            var f = New(); var t = Service(f, D("aberto")); t.Start(Mixed(f)); File.WriteAllText(F("aberto"), "x"); File.WriteAllText(F("aberto") + ".bak", "x");
            var stop = t.Stop(); // devolve lista vazia = "tudo certo"
            return stop.Count > 0 || !File.Exists(F("aberto"));
        });

        Console.WriteLine("== Ligar/devolver");
        T("dois ligar ao mesmo tempo: um só vale", () =>
        {
            var f = New(); var t = Service(f, D("par")); var okCount = 0; var refused = 0;
            Parallel.For(0, 6, _ => { try { t.Start(Mixed(f)); Interlocked.Increment(ref okCount); } catch (InvalidOperationException) { Interlocked.Increment(ref refused); } });
            t.Stop(); return okCount == 1 && refused == 5 && Normal(f);
        });
        T("devolver duas vezes não refaz nada", () => { var f = New(); var t = Service(f, D("duas")); t.Start(Mixed(f)); t.Stop(); var n = f.Log.Count; return t.Stop().Count == 0 && f.Log.Count == n && Normal(f); });
        T("processo que terminou no meio não vira pendência", () => { var f = New(); var t = Service(f, D("fim")); t.Start(Mixed(f)); f.Dead.Add(1000); return t.Stop().Count == 0; });
        T("PID reutilizado por outro processo não é alterado", () => { var f = New(); var t = Service(f, D("pid")); t.Start(Mixed(f)); f.List[0] = f.List[0] with { StartTicks = 5 }; f.Priority[1000] = new(TurboService.BelowNormal, 1, 1); f.Log.Clear(); return t.Stop().Count == 0 && !f.Log.Any(l => l.StartsWith("eco")); });
        T("serviço que já estava parado não é ligado ao devolver", () => { var f = New(); f.Running["SysMain"] = false; var t = Service(f, D("parado")); t.Start(Mixed(f)); t.Stop(); return !f.Running["SysMain"] && !f.Log.Contains("ligar:SysMain"); });
        T("serviço removido durante o Turbo não trava", () => { var f = New(); var t = Service(f, D("semserv")); t.Start(Mixed(f)); f.Running.Remove("SysMain"); return t.Stop().Count == 0; });
        T("plano anterior apagado durante o Turbo: dá para sair do Turbo", () =>
        {
            var f = New(); var old = Guid.NewGuid(); f.Plan = old; var t = Service(f, D("plano")); t.Start(Mixed(f)); f.Removed.Add(old);
            for (var i = 0; i < 5; i++) t.Stop();
            var stuck = File.Exists(F("plano")); if (stuck) Console.WriteLine("       depois de 5 devoluções: plano ativo ainda é o de desempenho=" + (f.Plan == FakeSystem.High) + "; ligar de novo recusado=" + Throws<InvalidOperationException>(() => t.Start(Mixed(f))));
            return !stuck;
        });
        T("plano ativado mas com erro no fim: volta ao anterior", () => { var f = New(); f.PlanThrowsAfter = true; var t = Service(f, D("meio")); t.Start(Mixed(f)); return f.Plan == FakeSystem.High && t.Stop().Count == 0 && Normal(f); });
        T("plano de destino recusado: resto segue e volta", () => { var f = New(); f.Removed.Add(FakeSystem.High); var t = Service(f, D("dest")); t.Start(Mixed(f)); return t.Stop().Count == 0 && Normal(f); });
        T("encerrar recusado pelo Windows não é relatado como fechado", () =>
        {
            var f = new FakeSystem { List = { P(1000, "Fundo") }, TermOk = false }; var t = Service(f, D("term"));
            var j = t.Start(Choice(f, TurboAction.Close, force: true)); t.Stop(); return j.Changes.Single(c => c.Kind == TurboChange.Close).State != TurboChange.Applied;
        });
        T("programa aberto por outro em economia: durante o jogo só solta outro programa; ao devolver, solta todos", () =>
        {
            var f = new FakeSystem { List = { P(1000, "Loja") } }; var t = Service(f, D("filhos"));
            t.Start(Choice(f, TurboAction.Eco));
            var later = DateTime.UtcNow.AddMinutes(1).Ticks; var low = new TurboPriority(TurboService.BelowNormal, 0, 0);
            f.List.Add(P(2000, "Jogo") with { ParentPid = 1000, StartTicks = later }); f.List.Add(P(2001, "Loja") with { ParentPid = 1000, StartTicks = later });
            f.List.Add(P(2002, "Neto") with { ParentPid = 2001, StartTicks = later + 1 }); f.List.Add(P(2003, "Outro") with { ParentPid = 77, StartTicks = later });
            foreach (var pid in new[] { 2000, 2001, 2002, 2003 }) f.Priority[pid] = low;
            var during = t.ReleaseChildren();
            var mid = f.Priority[2000].PriorityClass == 0x20 && f.Priority[2001] == low && f.Priority[2002].PriorityClass == 0x20;
            t.Stop();
            return during == 2 && mid && f.Priority[2001].PriorityClass == 0x20 && f.Priority[2003] == low;
        });

        Console.WriteLine("== Observador do jogo");
        T("3 leituras com erro passageiro, jogo aberto: continua observando e sem aviso falso", () =>
        {
            var f = New(); var t = Service(f, D("obs")); t.Start(Mixed(f)); var n = 0;
            TurboSession.Watch(t, () => { n++; if (n is 2 or 5 or 8) throw new InvalidOperationException("Process has exited"); return true; }, 30);
            Until(() => Volatile.Read(ref n) > 12); var polls = n; var notice = TurboSession.LastNotice; TurboSession.StopWatching();
            Console.WriteLine($"       leituras={polls} aviso={notice ?? "(nenhum)"} turbo ainda ligado={File.Exists(F("obs"))}");
            t.Stop(); return notice is null && polls > 12;
        });
        T("jogo fechou: devolve sozinho", () => { var f = New(); var t = Service(f, D("obs2")); t.Start(Mixed(f)); var n = 0; TurboSession.Watch(t, () => ++n < 4, 30); Until(() => !File.Exists(F("obs2")) && Normal(f)); TurboSession.StopWatching(); return Normal(f) && !File.Exists(F("obs2")); });
        T("SessionId/ProcessName de processo que terminou após GetProcesses não lança", () =>
        {
            using var mine = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
            var list = Process.GetProcesses(); var seen = list.First(p => p.Id == mine.Id); mine.WaitForExit();
            try { _ = seen.SessionId; _ = seen.ProcessName; return true; } finally { foreach (var p in list) p.Dispose(); }
        });

        Console.WriteLine("== Prioridade herdada (processos do próprio teste)");
        T("programa aberto por outro em economia não fica em prioridade baixa depois de devolver", () =>
        {
            var live = new LiveTurboSystem();
            using var parent = Process.Start(new ProcessStartInfo("cmd.exe", "/q") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })!;
            Process? child = null;
            try
            {
                var start = parent.StartTime.ToUniversalTime().Ticks; var before = live.ReadPriority(parent.Id, start)!;
                live.SetPriority(parent.Id, start, TurboService.EcoOf(before));
                parent.StandardInput.WriteLine("ping -n 8 127.0.0.1"); parent.StandardInput.Flush();
                Until(() => (child = Process.GetProcessesByName("PING").FirstOrDefault(p => live.Tree().Any(n => n.Pid == p.Id && n.ParentPid == parent.Id))) is not null);
                if (child is null) return false;
                live.SetPriority(parent.Id, start, before);
                // A árvore real do Windows liga o filho ao pai e o programa a cada processo
                if (!live.Tree().Any(p => p.Pid == child.Id && p.ParentPid == parent.Id) || live.ProgramOf(child.Id) is null) return false;
                // Confere a premissa: o filho herda a prioridade, e um ajuste só da classe resolve
                var childStart = child.StartTime.ToUniversalTime().Ticks; var inherited = live.ReadPriority(child.Id, childStart)!;
                if (inherited.PriorityClass != TurboService.BelowNormal) return false;
                live.SetPriority(child.Id, childStart, inherited with { PriorityClass = before.PriorityClass });
                var now = live.ReadPriority(child.Id, child.StartTime.ToUniversalTime().Ticks)!;
                Console.WriteLine($"       pai antes={before}; filho depois de devolver={now}");
                return now.PriorityClass == before.PriorityClass && now.StateMask == before.StateMask;
            }
            finally { child?.WaitForExit(9000); parent.StandardInput.WriteLine("exit"); parent.WaitForExit(3000); }
        });

        Console.WriteLine("== Proteção");
        var scene = new TurboScene(900, 1, null, @"C:\Windows", new[] { @"D:\SteamLibrary\steamapps\common" }, new[] { "meujogo" });
        TurboVerdict V(string name, string? path = "", int session = 1) { var p = P(5000, name, path, session: session); return TurboGuard.Check(p, scene, new Dictionary<int, TurboProcess> { [5000] = p }).Verdict; }
        void Group(string title, params string[] names) { var open = names.Where(n => V(n) != TurboVerdict.Protected).ToList(); T($"protegidos: {title}" + (open.Count > 0 ? " | DESPROTEGIDOS: " + string.Join(", ", open) : ""), () => open.Count == 0); }
        Group("Defender", "MsMpEng", "NisSrv", "MpDefenderCoreService", "SecurityHealthSystray", "SecurityHealthService", "smartscreen");
        Group("anti-cheats", "vgc", "vgtray", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "FACEITService", "faceitclient", "faceit", "ESEAClient", "PnkBstrA", "PnkBstrB", "EAAntiCheat.GameService", "GameGuard", "GameMon", "GameMon64", "mhyprot2", "ACE-Tray", "SGuard64", "SGuardSvc64", "xhunter1", "equ8", "nProtect", "wardenclient", "GamersClubAC", "gcac");
        Group("shell", "explorer", "dwm", "sihost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "TextInputHost", "ctfmon", "taskhostw", "RuntimeBroker", "ApplicationFrameHost", "SystemSettings", "Taskmgr", "conhost", "WindowsTerminal", "LockApp");
        Group("áudio", "audiodg", "voicemeeter", "voicemeeter8", "voicemeeterpro", "SteelSeriesSonar", "SteelSeriesGG", "NahimicSvc64", "RtkAudUService64", "WavesSvc64", "EqualizerAPO", "Dolby", "Voicemod", "VoicemodV3", "Krisp", "FxSound", "Peace");
        Group("drivers e periféricos", "nvcontainer", "NVDisplay.Container", "RadeonSoftware", "AMDRSServ", "igfxEM", "IntelGraphicsSoftware", "LGHUB", "lghub_agent", "Razer Synapse 3", "RazerAppEngine", "iCUE", "ArmouryCrate", "MSIAfterburner", "RTSS", "SignalRgb", "Wootility", "DS4Windows", "reWASD", "HyperXNGENUITY", "JoyToKey", "OpenRGB", "FanControl", "LosslessScaling");
        Group("voz e transmissão", "Discord", "DiscordPTB", "DiscordCanary", "TeamSpeak3", "ts3client_win64", "TeamSpeak", "mumble", "obs64", "Streamlabs OBS", "XSplit.Core", "Medal", "Vesktop", "Legcord", "Equibop");
        Group("VPN e rede de jogo", "ExitLag", "NoPing", "WTFast", "GearUPBooster", "LagoFast", "ProtonVPN", "NordVPN", "Hamachi", "RvRvpnGui", "zerotier-one_x64", "tailscale", "Mullvad VPN", "Surfshark", "warp-svc", "Cloudflare WARP");
        Group("lojas/inicializadores", "steam", "steamwebhelper", "EpicGamesLauncher", "RiotClientServices", "Battle.net", "GalaxyClient", "EADesktop", "UbisoftConnect", "upc", "XboxPcApp", "RockstarService", "SocialClubHelper", "Playnite.DesktopApp", "Heroic", "Overwolf", "CurseForge", "PrismLauncher", "MinecraftLauncher", "javaw");
        T("jogo por pasta, por nome de perfil, sessão 0 e pasta do Windows", () => V("qualquer", @"D:\SteamLibrary\steamapps\common\X\x.exe") == TurboVerdict.Protected && V("meujogo") == TurboVerdict.Protected && V("driverx", session: 0) == TurboVerdict.Protected && V("coisa", @"C:\Windows\System32\coisa.exe") == TurboVerdict.Protected);
        T("Launcher.exe só é protegido na pasta da Rockstar", () => V("Launcher", @"C:\Program Files\Rockstar Games\Launcher\Launcher.exe") == TurboVerdict.Protected && V("Launcher", @"C:\Outro\Launcher.exe") != TurboVerdict.Protected);
        T("pasta parecida com a do Windows/jogo não engana", () => V("x", @"C:\Windows.old\x.exe") != TurboVerdict.Protected && V("x", @"D:\SteamLibrary\steamapps\commonX\x.exe") != TurboVerdict.Protected);

        Console.WriteLine("== Overlay: arquivos");
        OverlayDocument LoadText(string n, string file, string text) { Directory.CreateDirectory(D(n)); File.WriteAllText(Path.Combine(D(n), file), text); return new OverlayStore(D(n)).Load(); }
        foreach (var (l, x) in new[] { ("vazio", ""), ("null", "null"), ("lista", "[]"), ("cortado", "{\"Corner\":\"Bot"), ("tipos trocados", "{\"Corner\":5,\"Scale\":\"abc\",\"ShowCpu\":\"sim\"}"), ("extremo", "{\"Scale\":1e308,\"Corner\":\"Nada\"}") })
        {
            T("overlay.json antigo " + l, () => LoadText("oa" + l, "overlay.json", x).Default is { Scale: >= 0.6 and <= 3, Metrics.Count: > 0 });
            T("overlay-v2.json " + l, () => LoadText("ov" + l, "overlay-v2.json", x).Default is { Scale: >= 0.6 and <= 3, Metrics.Count: > 0 });
        }
        T("Games com null, chaves repetidas e 5000 jogos", () => LoadText("og", "overlay-v2.json", "{\"Default\":null,\"Games\":{\"A.exe\":null,\"b.EXE\":{},\"B\":{}," + string.Join(",", Enumerable.Range(0, 5000).Select(i => $"\"j{i}\":{{}}")) + "}}").Games.Count <= 200);
        string Imp(string body) => "{\"Format\":\"qrztweaks-overlay\",\"Settings\":" + body + "}";
        OverlaySettings Extreme() => OverlayStore.Import(Imp("{\"Scale\":-1e300,\"MarginX\":2147483647,\"MarginY\":-2147483648,\"OffsetX\":9,\"FpsGood\":-5,\"FpsWarn\":2147483647,\"UsageBad\":-1,\"TempBad\":-2147483648,\"IntervalMs\":-2147483648,\"LowWindowSeconds\":2147483647,\"CornerRadius\":99999,\"TextOpacity\":0,\"Font\":\"\\\\\\\\servidor\\\\x#Fonte\",\"Monitor\":\"\\\\\\\\evil\\\\share\",\"TextColor\":\"javascript:1\",\"Metrics\":[null,{\"Id\":\"zzz\"},{\"Id\":\"ram\"},{\"Id\":\"RAM\"},{\"Id\":\"fps\"}]}"));
        T("importar extremos: tudo corrigido, fonte/monitor de fora recusados", () => { var s = Extreme(); return s.Scale == 0.6 && s.MarginX == 400 && s.MarginY == 0 && s.FpsWarn < s.FpsGood && s.Font == OverlaySettings.Fonts[0] && s.Monitor == "game" && s.TextColor == "#FFFFFF" && s.IntervalMs == 250; });
        T("ordem das métricas do arquivo é mantida, sem repetir", () => Extreme().Metrics.Where(m => m.Visible).Select(m => m.Id).SequenceEqual(new[] { "ram", "fps" }) && Extreme().Clone().Metrics.Select(m => m.Id).SequenceEqual(Extreme().Metrics.Select(m => m.Id)));
        T("ordem sobrevive a gravar e reler", () => { Directory.CreateDirectory(D("ord")); var d = new OverlayDocument { Default = Extreme() }; new OverlayStore(D("ord")).Save(d); return new OverlayStore(D("ord")).Load().Default.Metrics.Select(m => m.Id).SequenceEqual(d.Default.Metrics.Select(m => m.Id)); });
        foreach (var (l, x) in new[] { ("gigante", new string('a', 300_000)), ("aninhado", new string('[', 100_000)), ("outro formato", "{\"Format\":\"x\",\"Settings\":{}}"), ("sem Settings", "{\"Format\":\"qrztweaks-overlay\"}"), ("inteiro estourado", Imp("{\"MarginX\":99999999999999}")), ("vazio", ""), ("null", "null") })
            T("importar " + l + ": erro claro", () => Throws<InvalidDataException>(() => OverlayStore.Import(x)));

        Console.WriteLine("== Overlay: desenho fora da tela");
        global::Program.CreateTestApp();
        (double W, double H) Draw(OverlaySettings s) { var v = new OverlayView(s); v.Update(new OverlayReading(null, null, DateTime.Now)); v.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity)); if (v.Fit(1920)) v.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity)); v.Arrange(new System.Windows.Rect(v.DesiredSize)); v.UpdateLayout(); return (v.DesiredSize.Width, v.DesiredSize.Height); }
        T("cor com quebra de linha no fim (\"#FFFFFF\\n\") não derruba o desenho", () => Draw(OverlayStore.Import(Imp("{\"TextColor\":\"#FFFFFF\\n\"}"))).W > 0);
        T("monitor com quebra de linha é recusado", () => OverlayStore.Import(Imp("{\"Monitor\":\"\\\\\\\\.\\\\DISPLAY1\\n\"}")).Monitor == "game");
        foreach (var layout in OverlaySettings.Layouts)
            T($"{layout}: todas as métricas, escala 3, cabe em 1920x1080", () => { var s = new OverlaySettings { Layout = layout, Scale = 3 }; s.SetVisible(OverlayMetrics.All.Select(m => m.Id).ToArray()); var (w, h) = Draw(s); Console.WriteLine($"       {w:0}x{h:0}"); return w <= 1920 && h <= 1080; });
        foreach (var layout in OverlaySettings.Layouts)
            T($"{layout}: nenhuma métrica visível não quebra", () => { var s = new OverlaySettings { Layout = layout }.Sanitize(); foreach (var m in s.Metrics) m.Visible = false; var (w, h) = Draw(s); Console.WriteLine($"       {w:0}x{h:0}"); return w >= 0; });
        T("posição: 9 âncoras x 4 DPI x 3 monitores ficam dentro da tela", () =>
        {
            foreach (var a in OverlaySettings.Anchors) foreach (var dpi in new[] { 1, 1.25, 1.5, 3 })
                foreach (var m in new[] { new OverlayPlacement.Area(0, 0, 1920, 1080), new OverlayPlacement.Area(-2560, -300, 0, 1140), new OverlayPlacement.Area(1920, 0, 3000, 1920) })
                    foreach (var (w, h) in new[] { (200, 100), (5000, 3000) }) foreach (var sh in new[] { 0, 3 })
                    {
                        var s = new OverlaySettings { Anchor = a, OffsetX = 1, OffsetY = 1, MarginX = 400, MarginY = 400 }.Sanitize();
                        var (x, y) = OverlayPlacement.Compute(s, m, w, h, dpi, sh);
                        if (x < m.Left || y < m.Top || (w <= m.Width && x + w > m.Right) || (h <= m.Height && y + h > m.Bottom)) { Console.WriteLine($"       {a} {dpi} {m} {w} -> {x},{y}"); return false; }
                    }
            return true;
        });
        Console.WriteLine($"V4 regressões: {_ok} ok, {_bad} falhas");
        if (_bad > 0) throw new InvalidOperationException($"{_bad} regressões da v4 falharam");
    }
}
