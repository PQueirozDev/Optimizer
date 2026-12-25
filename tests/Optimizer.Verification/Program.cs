using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PQueirozOptimizer;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

internal static class Program
{
    static void Assert(bool condition, string name) { if (!condition) throw new Exception(name); Console.WriteLine("PASS " + name); }

    // App com recursos e estilos, mas sem a inicialização real (idioma salvo, janela principal)
    internal static App CreateTestApp()
    {
        var app = (System.Windows.Application.Current as App) ?? new App(); app.InitializeComponent();
        var key = typeof(Application).GetField("EVENT_STARTUP", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var events = (System.ComponentModel.EventHandlerList)typeof(Application).GetProperty("Events", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
        events[key] = null;
        return app;
    }

    /// <summary>
    /// Interruptores e caixas de seleção numa janela de verdade: depois de cada sequência (criar já ligado,
    /// ligar, desligar e religar rápido, reverter dentro do evento), o desenho tem que bater com o estado.
    /// </summary>
    static int Switches()
    {
        var app = CreateTestApp();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var panel = new System.Windows.Controls.StackPanel();
        var window = new Window { Content = panel, Width = 400, Height = 600, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Show();
        void Wait(int ms) { var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); }
        System.Windows.Controls.CheckBox Make(bool isSwitch, bool initial)
        {
            var check = new System.Windows.Controls.CheckBox { IsChecked = initial, Content = "x" };
            if (isSwitch) check.SetResourceReference(FrameworkElement.StyleProperty, "SwitchCheckBox");
            panel.Children.Add(check);
            return check;
        }
        var failures = 0;
        void Check(string name, System.Windows.Controls.CheckBox check)
        {
            check.ApplyTemplate();
            var on = check.IsChecked == true;
            string drawn;
            if (check.Template.FindName("knob", check) is FrameworkElement knob)
            {
                var x = knob.TranslatePoint(new Point(0, 0), (UIElement)VisualTreeHelper.GetParent(knob)).X;
                var trackOn = ((UIElement)check.Template.FindName("trackOn", check)).Opacity;
                var knobOn = x > 12; var colorOn = trackOn > 0.5;
                drawn = $"bolinha x={x:0} cor={trackOn:0.##}";
                if (knobOn != on || colorOn != on) { failures++; Console.WriteLine($"FAIL {name}: estado={(on ? "ligado" : "desligado")} mas {drawn}"); return; }
            }
            else
            {
                var fill = ((UIElement)check.Template.FindName("fill", check)).Opacity;
                drawn = $"preenchimento={fill:0.##}";
                if ((fill > 0.5) != on) { failures++; Console.WriteLine($"FAIL {name}: estado={(on ? "marcado" : "desmarcado")} mas {drawn}"); return; }
            }
            Console.WriteLine($"PASS {name} ({(on ? "ligado" : "desligado")}, {drawn})");
        }
        foreach (var animations in new[] { true, false })
        foreach (var isSwitch in new[] { true, false })
        {
            PQueirozOptimizer.Services.AppearanceService.Apply(new PQueirozOptimizer.Models.AppearanceSettings { Animations = animations });
            var kind = (isSwitch ? "Interruptor" : "Caixa") + (animations ? "" : " sem animação");
            var a = Make(isSwitch, true); var b = Make(isSwitch, false); var c = Make(isSwitch, false);
            var d = Make(isSwitch, false); var e = Make(isSwitch, true); var f = Make(isSwitch, true);
            Wait(500);
            Check($"{kind} criado ligado", a);
            Check($"{kind} criado desligado", b);
            c.IsChecked = true; Wait(500); Check($"{kind} ligado depois", c);
            d.IsChecked = true; d.IsChecked = false; d.IsChecked = true; Wait(500); Check($"{kind} liga/desliga/liga no mesmo quadro", d);
            e.IsChecked = false; Wait(60); e.IsChecked = true; Wait(500); Check($"{kind} desliga e religa no meio da animação", e);
            // Página Serviços: a ação falhou e o evento volta o interruptor
            f.Unchecked += (_, _) => f.IsChecked = true;
            f.IsChecked = false; Wait(500); Check($"{kind} revertido dentro do evento", f);
            var h = Make(isSwitch, false); h.Checked += (_, _) => h.IsChecked = false;
            h.IsChecked = true; Wait(500); Check($"{kind} ligado e revertido para desligado", h);
            // Página redesenhada com o mesmo estado (troca de tema, voltar à página)
            var g = Make(isSwitch, true); Wait(30); panel.Children.Remove(g); panel.Children.Add(g); Wait(500); Check($"{kind} recolocado na tela", g);
        }
        // Serviços: a ação falha na hora (outra operação em andamento). Antes, a volta disparava a ação oposta,
        // que também falhava e voltava... até o app fechar com estouro de pilha.
        var main = new MainWindow();
        var bind = typeof(MainWindow).GetMethod("BindActionToggle", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var calls = 0;
        var failing = Make(true, false);
        bind.Invoke(main, new object?[] { failing, new Func<bool, Task<bool>>(_ => { calls++; return Task.FromResult(false); }), null });
        failing.IsChecked = true; Wait(400);
        if (failing.IsChecked != false || calls != 1) { failures++; Console.WriteLine($"FAIL Ação que falha na hora: estado={failing.IsChecked}, chamadas={calls}"); }
        else Console.WriteLine("PASS Ação que falha na hora roda uma vez e o interruptor volta, sem repetir");
        Check("Interruptor depois da falha", failing);
        var later = Make(true, true); var laterCalls = 0;
        bind.Invoke(main, new object?[] { later, new Func<bool, Task<bool>>(async _ => { laterCalls++; await Task.Delay(900); return false; }), null });
        later.IsChecked = false; Wait(100);
        var lockedWhileRunning = !later.IsEnabled;
        Wait(1200);
        if (later.IsChecked != true || laterCalls != 1 || !lockedWhileRunning || !later.IsEnabled) { failures++; Console.WriteLine($"FAIL Ação que falha depois: estado={later.IsChecked}, chamadas={laterCalls}, bloqueado durante={lockedWhileRunning}"); }
        else Console.WriteLine("PASS Ação demorada bloqueia o interruptor e, ao falhar, ele volta ligado");
        var success = Make(true, false); var okCalls = 0;
        bind.Invoke(main, new object?[] { success, new Func<bool, Task<bool>>(async _ => { okCalls++; await Task.Delay(50); return true; }), null });
        success.IsChecked = true; Wait(400);
        if (success.IsChecked != true || okCalls != 1) { failures++; Console.WriteLine($"FAIL Ação que dá certo: estado={success.IsChecked}, chamadas={okCalls}"); }
        else Console.WriteLine("PASS Ação que dá certo mantém o interruptor ligado");
        main.Close();

        // Tira de quadros da animação (interruptor e caixa ligando), para conferir o movimento
        PQueirozOptimizer.Services.AppearanceService.Apply(new PQueirozOptimizer.Models.AppearanceSettings());
        panel.Children.Clear();
        panel.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "BackgroundBrush");
        var sw = Make(true, false); sw.Width = 90; sw.HorizontalAlignment = HorizontalAlignment.Left; sw.Margin = new Thickness(10); var cb = Make(false, false); cb.Margin = new Thickness(10);
        Wait(300);
        var strip = new RenderTargetBitmap(110 * 9, 90, 96, 96, PixelFormats.Pbgra32);
        var frames = new DrawingVisual();
        sw.IsChecked = true; cb.IsChecked = true;
        using (var dc = frames.RenderOpen())
            for (var i = 0; i < 9; i++)
            {
                var shot = new RenderTargetBitmap(110, 90, 96, 96, PixelFormats.Pbgra32); shot.Render(panel);
                dc.DrawImage(shot, new Rect(i * 110, 0, 110, 90));
                Wait(40);
            }
        strip.Render(frames);
        var pngStrip = new PngBitmapEncoder(); pngStrip.Frames.Add(BitmapFrame.Create(strip));
        using (var fs = File.Create(Path.Combine(Path.GetTempPath(), "switch-frames.png"))) pngStrip.Save(fs);
        window.Close();
        Console.WriteLine(failures == 0 ? "SWITCHES ok" : $"SWITCHES {failures} falha(s)");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// VALORANT com os perfis Otimizado e Qrz, numa cópia da pasta de configuração (os arquivos reais deste PC
    /// quando existem; senão, arquivos de exemplo no mesmo formato). Nada é gravado na pasta do jogo.
    /// </summary>
    static void TestValorantProfiles(string root)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var rootProp = typeof(GameConfigService).GetProperty("ValorantConfigRoot", flags)!;
        var backupProp = typeof(GameConfigService).GetProperty("BackupRoot", flags)!;
        var realRoot = (string)rootProp.GetValue(null)!;
        var oldBackup = (string)backupProp.GetValue(null)!;
        var runningProp = typeof(GameConfigService).GetProperty("ProcessRunning", flags)!;
        var oldRunning = runningProp.GetValue(null)!;
        var fake = Path.Combine(root, "valorant-config");
        if (Directory.Exists(fake)) Directory.Delete(fake, true);
        var account = Path.Combine(fake, "0ee800ee-7997-595b-a5ce-fb77c3a6648e-br", "Windows");
        Directory.CreateDirectory(account); Directory.CreateDirectory(Path.Combine(fake, "WindowsClient"));
        var realGame = Path.Combine(realRoot, "WindowsClient", "GameUserSettings.ini");
        var gameFile = Path.Combine(fake, "WindowsClient", "GameUserSettings.ini");
        var accountFile = Path.Combine(account, "RiotUserSettings.ini");
        File.WriteAllText(Path.Combine(fake, "WindowsClient", "RiotLocalMachine.ini"), "[UserInfo]\r\nLastKnownUser=0ee800ee-7997-595b-a5ce-fb77c3a6648e\r\n");
        if (File.Exists(realGame)) File.Copy(realGame, gameFile);
        else File.WriteAllText(gameFile, "[/Script/ShooterGame.ShooterGameUserSettings]\r\nbUseVSync=True\r\nFrameRateLimit=144.000000\r\nPreferredFullscreenMode=1\r\n");
        var realAccount = Directory.Exists(realRoot) ? Directory.EnumerateFiles(realRoot, "RiotUserSettings.ini", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        if (realAccount != null) File.Copy(realAccount, accountFile);
        else File.WriteAllText(accountFile, "[Settings]\r\nEAresFloatSettingName::MouseSensitivity=0.4\r\nEAresIntSettingName::MaterialQuality=2\r\n");
        // Outra conta mais nova no disco: o arquivo certo é o da última conta que entrou (RiotLocalMachine.ini)
        var other = Path.Combine(fake, "1f43e3c8-2cb6-5ad9-97d7-bf7f8f056538-br", "Windows");
        Directory.CreateDirectory(other); File.WriteAllText(Path.Combine(other, "RiotUserSettings.ini"), "[Settings]\r\n");
        var originalGame = File.ReadAllBytes(gameFile); var originalAccount = File.ReadAllBytes(accountFile);
        var sensitivity = File.ReadAllLines(accountFile).FirstOrDefault(l => l.StartsWith("EAresFloatSettingName::MouseSensitivity="));
        try
        {
            rootProp.SetValue(null, fake);
            backupProp.SetValue(null, Path.Combine(root, "valorant-backup"));
            runningProp.SetValue(null, (Func<GamePreset, bool>)(_ => false));
            var valorant = GameConfigService.Presets.Single(p => p.Id == "valorant");
            Assert(GameConfigService.ConfigPath(valorant) == accountFile, "VALORANT: arquivo da última conta que entrou (RiotLocalMachine.ini)");
            var service = new GameConfigService(new ActivityLog(Path.Combine(root, "valorant.log")));
            service.Apply(valorant, "qrz");
            string Value(string file, string key) => File.ReadAllLines(file).FirstOrDefault(l => l.StartsWith(key + "="))?[(key.Length + 1)..] ?? "";
            Assert(Value(accountFile, "EAresIntSettingName::UIQuality") == "2" && Value(accountFile, "EAresIntSettingName::AnisotropicFiltering") == "16"
                && Value(accountFile, "EAresBoolSettingName::ShowBulletTracers") == "False" && Value(gameFile, "bUseVSync") == "False" && Value(gameFile, "PreferredFullscreenMode") == "0",
                "VALORANT: perfil Qrz grava a configuração do Qrz nos dois arquivos");
            Assert(GameConfigService.AppliedProfile(valorant) == "qrz", "VALORANT: perfil aplicado lembrado");
            Assert(sensitivity is null || File.ReadAllLines(accountFile).Contains(sensitivity), "VALORANT: sensibilidade do jogador não é alterada");
            service.Apply(valorant, "otimizado");
            Assert(Value(accountFile, "EAresIntSettingName::UIQuality") == "0" && Value(accountFile, "EAresIntSettingName::AnisotropicFiltering") == "4" && GameConfigService.AppliedProfile(valorant) == "otimizado",
                "VALORANT: troca para o perfil Otimizado");
            // Travar: os dois arquivos ficam somente leitura; reaplicar grava e mantém a trava
            service.SetLocked(valorant, true);
            Assert(GameConfigService.IsLocked(valorant) && File.GetAttributes(gameFile).HasFlag(FileAttributes.ReadOnly), "Travar deixa os arquivos do jogo como somente leitura");
            service.Apply(valorant, "qrz");
            Assert(GameConfigService.IsLocked(valorant) && Value(accountFile, "EAresIntSettingName::UIQuality") == "2", "Reaplicar num arquivo travado grava e mantém a trava");
            service.Restore(valorant);
            Assert(File.ReadAllBytes(gameFile).SequenceEqual(originalGame) && File.ReadAllBytes(accountFile).SequenceEqual(originalAccount) && GameConfigService.AppliedProfile(valorant) is null,
                "VALORANT: restaurar devolve os dois arquivos originais, byte a byte");
            Assert(!GameConfigService.IsLocked(valorant), "Restaurar destrava os arquivos");
            // Original já somente leitura (truque de guias): a cópia herda o atributo e o Restaurar ainda consegue apagá-la
            File.SetAttributes(gameFile, FileAttributes.ReadOnly);
            service.Apply(valorant, "qrz");
            service.Restore(valorant);
            Assert(!GameConfigService.HasBackup(valorant) && File.ReadAllBytes(gameFile).SequenceEqual(originalGame), "Restaurar funciona com o arquivo original somente leitura");
        }
        finally
        {
            rootProp.SetValue(null, realRoot);
            backupProp.SetValue(null, oldBackup);
            runningProp.SetValue(null, oldRunning);
        }
    }

    // Inicialização no estilo Autoruns: leitura real deste PC e liga/desliga de itens criados só para o teste
    static void TestStartupPage(ActivityLog log)
    {
        Assert(StartupService.ExecutablePath("rundll32.exe \"C:\\Program Files\\X\\x.dll\",Iniciar") == @"C:\Program Files\X\x.dll", "rundll32 aponta para a DLL que ele carrega");
        Assert(StartupService.ResolveImage("explorer.exe") is { } explorer && File.Exists(explorer), "Nome solto resolvido como o Windows faria");
        Assert(StartupService.ResolveImage("powershell.exe") is { } powershell && File.Exists(powershell), "Programa do PATH encontrado");
        Assert(string.Equals(AutorunsService.ServiceImage(@"%SystemRoot%\system32\svchost.exe -k netsvcs -p", @"%SystemRoot%\System32\wuaueng.dll"), Path.Combine(Environment.SystemDirectory, "wuaueng.dll"), StringComparison.OrdinalIgnoreCase), "Serviço do svchost representado pela DLL");
        Assert(AutorunsService.ServiceImage("\"C:\\Program Files\\X\\svc.exe\" -service", null) == @"C:\Program Files\X\svc.exe", "Serviço com argumentos");
        Assert(string.Equals(AutorunsService.ServiceImage(@"\SystemRoot\System32\x.exe", null), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\x.exe"), StringComparison.OrdinalIgnoreCase), "Caminho \\SystemRoot\\ resolvido");
        Assert(AutorunsService.IsWindowsSigner("Microsoft Windows") && AutorunsService.IsWindowsSigner("Microsoft Windows Publisher") && !AutorunsService.IsWindowsSigner("Microsoft Corporation") && !AutorunsService.IsWindowsSigner("Microsoft Windows Hardware Compatibility Publisher"), "Só o que é do Windows fica oculto (Edge, OneDrive e drivers de terceiros aparecem)");
        Assert(AutorunsService.TriggerLabel(9) == "Ao fazer logon" && AutorunsService.TriggerLabel(8) == "Ao iniciar o Windows", "Gatilhos das tarefas descritos");
        Assert(StartupService.IsDefaultWinlogon("Shell", "explorer.exe") && !StartupService.IsDefaultWinlogon("Shell", "explorer.exe, outro.exe"), "Shell do Winlogon alterado aparece");
        var scriptTask = new AutorunEntry { Category = AutorunCategory.Tasks, Name = "Atualizador", Location = "Agendador de Tarefas", Key = @"\Atualizador", ImagePath = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), Signature = SignatureStatus.Verified, Signer = "Microsoft Windows" };
        Assert(!AutorunsService.IsWindowsEntry(scriptTask), "Tarefa de terceiros que roda o PowerShell não fica oculta");

        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string approvedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        var testName = "PQO-Verificacao-" + Environment.ProcessId; // exclusivo: várias execuções podem rodar juntas
        var service = new AutorunsService(log);
        // cmd.exe existe em qualquer Windows (inclusive no servidor do CI) e, se o teste fosse interrompido, não abriria nada no logon
        using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(runKey)) run.SetValue(testName, "\"" + Path.Combine(Environment.SystemDirectory, "cmd.exe") + "\" /c exit");
        try
        {
            var entries = service.ScanAsync().GetAwaiter().GetResult();
            Assert(entries.Any(e => e.Category == AutorunCategory.Tasks) && entries.Any(e => e.Category == AutorunCategory.Services), "Tarefas agendadas e serviços lidos");
            Assert(entries.Any(e => e.Category == AutorunCategory.Services && e.Key == "EventLog" && e.ImagePath!.EndsWith("wevtsvc.dll", StringComparison.OrdinalIgnoreCase)), "Serviço do Log de Eventos encontrado pela DLL");
            var item = entries.Single(e => e.Category == AutorunCategory.Logon && e.Key == testName);
            Assert(item.Enabled && item.CanToggle && item.FileExists && item.Icon != null && item.Company.Contains("Microsoft"), "Item de logon lido com arquivo, ícone e fabricante");
            service.SetEnabledAsync(item, false).GetAwaiter().GetResult();
            using (var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(approvedKey))
                Assert(!StartupService.IsEnabled(approved?.GetValue(testName) as byte[]), "Desativar grava no mesmo lugar que o Gerenciador de Tarefas");
            Assert(!service.ScanAsync().GetAwaiter().GetResult().Single(e => e.Key == testName).Enabled, "Item desativado aparece desmarcado na leitura seguinte");
            service.SetEnabledAsync(item, true).GetAwaiter().GetResult();
            using (var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(approvedKey))
                Assert(StartupService.IsEnabled(approved?.GetValue(testName) as byte[]), "Reativar desfaz a desativação");
            var eventLog = entries.Where(e => e.Key == "EventLog").ToList();
            service.VerifySignaturesAsync(eventLog).GetAwaiter().GetResult();
            if (eventLog[0].Signature != SignatureStatus.Verified)
            {
                var diagnostic = "try { $s = Get-AuthenticodeSignature -LiteralPath $env:PQO_SIGNATURE_TEST -ErrorAction Stop; $s | Select-Object Status,StatusMessage | ConvertTo-Json -Compress } catch { $_.Exception.Message }";
                Console.WriteLine("Signature diagnostic: " + PowerShellBridge.RunScriptAsync(diagnostic,
                    new Dictionary<string, string> { ["PQO_SIGNATURE_TEST"] = eventLog[0].ImagePath! }).GetAwaiter().GetResult());
            }
            Assert(eventLog[0].Signature == SignatureStatus.Verified && eventLog[0].IsWindows, $"Assinatura de catálogo do Windows: {eventLog[0].ImagePath}, status={eventLog[0].Signature}, signer={eventLog[0].Signer}, Windows={eventLog[0].IsWindows}");
        }
        finally
        {
            using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(runKey, true)) run?.DeleteValue(testName, false);
            using (var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(approvedKey, true)) approved?.DeleteValue(testName, false);
        }
        TestScheduledTaskToggle(service);
        TestServiceToggle(service);
    }

    // Modo Jogo, Rede e plano Qrz: partes que não dependem de administrador nem alteram o sistema
    static void TestGamingFeatures(string root)
    {
        Assert(GamingService.DetectX3d("AMD Ryzen 9 7950X3D 16-Core Processor") is { DualCcd: true, Model: "7950X3D" }, "Ryzen 7950X3D reconhecido com dois CCDs");
        Assert(GamingService.DetectX3d("AMD Ryzen 7 9800X3D 8-Core Processor") is { DualCcd: false }, "Ryzen 9800X3D reconhecido com um CCD");
        Assert(GamingService.DetectX3d("AMD Ryzen 7 7700X 8-Core Processor") is null && GamingService.DetectX3d("Intel(R) Core(TM) i7-10700F CPU @ 2.90GHz") is null, "Processadores sem 3D V-Cache não são X3D");
        Assert(GamingService.GameProfileId(@"C:\Jogos\Jogo.exe") == GamingService.GameProfileId(@"c:\jogos\JOGO.EXE"), "Perfil de jogo não depende de maiúsculas no caminho");

        var planFile = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "PQueirozOptimizer", "Assets", "Qrz.powerplan.txt");
        using (var reader = new StreamReader(planFile))
        {
            var settings = PowerPlanService.LoadSettings(reader);
            Assert(settings.Count == 182 && settings.Any(s => s.Setting == new Guid("0cc5b647-c1df-4637-891a-dec35c318583") && s.Ac == 100), "Plano Qrz traz as 182 configurações, com estacionamento de núcleos desligado na tomada");
        }

        // Ajuste reversível: grava, guarda o original e a reversão só restaura o que o ajuste declarou
        var key = @"Software\PQueirozOptimizer-Verificacao-" + Environment.ProcessId;
        var store = new RegistryTweakStore(Path.Combine(root, "tweaks"));
        // Backup gravado por versões anteriores (sem "Status") continua valendo como aplicado após atualizar o app
        Directory.CreateDirectory(Path.Combine(root, "tweaks"));
        File.WriteAllText(Path.Combine(root, "tweaks", "legado.json"), """{"Id":"legado","Title":"Legado","Entries":[]}""");
        Assert(store.IsApplied("legado"), "Ajuste aplicado em versão anterior continua aparecendo como aplicado");
        Assert(StartupService.PackageFamily("OpenAI.ChatGPT-Desktop_1.2025.1.0_x64__2p2nqsd0c76g0") == "OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0" && StartupService.PackageFamily("invalido") is null, "Família do pacote calculada a partir do nome completo");
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key)) k.SetValue("Existente", 5, Microsoft.Win32.RegistryValueKind.DWord);
        try
        {
            store.Apply("teste", "Teste", new[]
            {
                new RegistryWrite(Microsoft.Win32.RegistryHive.CurrentUser, key, "Existente", Microsoft.Win32.RegistryValueKind.DWord, 9),
                new RegistryWrite(Microsoft.Win32.RegistryHive.CurrentUser, key, "Novo", Microsoft.Win32.RegistryValueKind.String, "x"),
            });
            store.Apply("teste", "Teste", new[] { new RegistryWrite(Microsoft.Win32.RegistryHive.CurrentUser, key, "Existente", Microsoft.Win32.RegistryValueKind.DWord, 11) });
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key)) Assert((int)k!.GetValue("Existente")! == 11 && (string)k.GetValue("Novo")! == "x" && store.IsApplied("teste"), "Ajuste aplicado e backup criado");
            Assert(store.ListReset().Count == 0, "Ajuste em vigor não aparece como desfeito");
            // O "Windows" troca o valor depois: o ajuste vira desfeito e pode ser reaplicado sem perder o original
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key, true)) k!.SetValue("Existente", 1, Microsoft.Win32.RegistryValueKind.DWord);
            Assert(store.ListReset().Select(t => t.Id).SequenceEqual(new[] { "teste" }) && !store.IsApplied("teste"), "Ajuste trocado por fora aparece como desfeito pelo Windows");
            var elevated = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            if (elevated)
            {
                Assert(store.Reapply("teste") == 1 && store.IsApplied("teste") && store.ListReset().Count == 0, "Reaplicar grava de novo só o valor desfeito");
            }
            else
            {
                // Sem elevação o backup pertence ao usuário comum: reaplicar como administrador seria gravar o que qualquer um plantou
                var refused = false;
                try { store.Reapply("teste"); } catch (UnauthorizedAccessException) { refused = true; }
                Assert(refused, "Reaplicar recusa backup que não pertence aos administradores");
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key, true)) k!.SetValue("Existente", 11, Microsoft.Win32.RegistryValueKind.DWord);
            }
            var partial = false;
            try { store.Revert("teste", (_, _, name) => name == "Existente"); } catch (InvalidOperationException) { partial = true; }
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key)) Assert(partial && (int)k!.GetValue("Existente")! == 5 && k.GetValue("Novo") is not null && !store.IsApplied("teste") && store.ListReset().Count == 0, "Reverter restaura o valor original e mantém no backup (com aviso) o item fora da lista permitida, sem reaplicá-lo depois");
            Assert(store.Revert("teste", (_, _, _) => true) == 1 && !store.List("teste").Any(), "O item guardado ainda pode ser revertido depois");
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key)) Assert(k!.GetValue("Novo") is null, "Valor criado pelo ajuste removido na segunda reversão");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, false); }

        // Contraste do design system em todos os temas e intensidades (WCAG AA): texto 4,5:1, texto apagado 4,5:1 sobre o
        // card, texto do botão principal 4,5:1 e marcas sobre os tons de estado 3:1 (elemento gráfico)
        static double Lum(System.Windows.Media.Color c)
        {
            static double Ch(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        static double Ratio(System.Windows.Media.Color a, System.Windows.Media.Color b) { var (x, y) = (Lum(a), Lum(b)); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        var contrastFailures = new List<string>();
        foreach (var theme in Enum.GetValues<PQueirozOptimizer.Models.ThemeMode>().Where(t => t != PQueirozOptimizer.Models.ThemeMode.Auto))
            foreach (var intensity in Enum.GetValues<PQueirozOptimizer.Models.AccentIntensity>())
            {
                var rd = new ResourceDictionary();
                ThemeService.Apply(rd, new PQueirozOptimizer.Models.AppearanceSettings { Theme = theme, Accent = intensity }, forceLight: ThemeService.IsLightTheme(theme));
                System.Windows.Media.Color Of(string key) => ((System.Windows.Media.SolidColorBrush)rd[key]).Color;
                void Need(string what, System.Windows.Media.Color fg, System.Windows.Media.Color bg, double min)
                {
                    var r = Ratio(fg, bg);
                    if (r < min) contrastFailures.Add($"{theme}/{intensity} {what} {r:0.00}:1 (mín. {min})");
                }
                Need("texto/fundo", Of("TextBrush"), Of("BackgroundBrush"), 4.5);
                // Cards e destaque reais são degradês: mede contra cada parada, não só a cor sólida
                foreach (var surfaceKey in new[] { "CardBgBrush", "HeroBrush" })
                    foreach (var stop in ((System.Windows.Media.GradientBrush)rd[surfaceKey]).GradientStops)
                    {
                        Need($"texto/{surfaceKey}", Of("TextBrush"), stop.Color, 4.5);
                        Need($"apagado/{surfaceKey}", Of("MutedBrush"), stop.Color, 4.5);
                    }
                Need("texto/card", Of("TextBrush"), Of("SurfaceBrush"), 4.5);
                Need("apagado/card", Of("MutedBrush"), Of("SurfaceBrush"), 4.5);
                // Botão principal em repouso, hover (7%) e pressionado (14%): o realce é a cor do texto por cima (Motion.cs)
                foreach (var overlay in new[] { 0.0, 0.07, 0.14 })
                {
                    var fill = Of("PrimaryFillBrush"); var text = Of("OnPrimaryBrush");
                    var mixed = System.Windows.Media.Color.FromRgb((byte)(fill.R + (text.R - fill.R) * overlay), (byte)(fill.G + (text.G - fill.G) * overlay), (byte)(fill.B + (text.B - fill.B) * overlay));
                    Need($"botão principal ({overlay:P0})", text, mixed, 4.5);
                }
                foreach (var tone in new[] { "Success", "Warning", "Danger", "Info" })
                    Need($"marca sobre {tone}", Of("On" + tone + "Brush"), Of(tone + "Brush"), 3);
                // Botões secundários, selos, perigo em contorno e texto de destaque
                static System.Windows.Media.Color AaOver(System.Windows.Media.Color top, System.Windows.Media.Color under, double alpha) => System.Windows.Media.Color.FromRgb(
                    (byte)(under.R + (top.R - under.R) * alpha), (byte)(under.G + (top.G - under.G) * alpha), (byte)(under.B + (top.B - under.B) * alpha));
                var aaCard = Of("SurfaceBrush") with { A = 255 };
                var aaInset = Of("CardInsetBrush") with { A = 255 };
                var aaVeil = Of("NavHoverBrush");
                foreach (var aaFill in new[] { "ButtonFillBrush", "SecondaryFillBrush" })
                    foreach (var aaKey in new[] { "TextBrush", "TextSecondaryBrush", "MutedBrush", "OnSecondaryBrush" })
                        Need($"{aaKey}/{aaFill}", Of(aaKey), Of(aaFill), 4.5);
                Need("perigo/ButtonFillBrush", Of("DangerBrush"), Of("ButtonFillBrush"), 4.5);
                foreach (var (aaName, aaBase) in new[] { ("card", aaCard), ("recuado", aaInset) })
                {
                    // O selo é um véu translúcido: mede contra o véu já misturado à superfície
                    var aaPill = AaOver(aaVeil, aaBase, aaVeil.A / 255.0);
                    foreach (var aaKey in new[] { "SuccessBrush", "WarningBrush", "DangerBrush", "TextSecondaryBrush", "MutedBrush" })
                        Need($"selo {aaKey}/{aaName}", Of(aaKey), aaPill, 4.5);
                }
                foreach (var aaStep in new[] { 0.0, 0.07, 0.14 })
                    Need($"botão de perigo ({aaStep:P0})", Of("DangerBrush"), AaOver(Of("DangerBrush"), aaCard, aaStep), 4.5);
                foreach (var (aaName, aaBase) in new[] { ("fundo", Of("BackgroundBrush") with { A = 255 }), ("card", aaCard), ("recuado", aaInset) })
                {
                    Need($"texto de destaque/{aaName}", Of("AccentTextBrush"), aaBase, 4.5);
                    Need($"destaque gráfico/{aaName}", Of("AccentBrush"), aaBase, 3);
                }
            }
        Assert(contrastFailures.Count == 0, "Contraste AA em todos os temas e intensidades" + (contrastFailures.Count > 0 ? ": " + string.Join("; ", contrastFailures.Take(12)) : ""));

        var monitor = DisplayService.Primary();
        Assert(monitor is null || (monitor.MaxHz >= monitor.CurrentHz && monitor.Width > 0 && monitor.BelowMax == (monitor.MaxHz > monitor.CurrentHz)), "Taxa do monitor principal lida (atual nunca acima da máxima)");
        if (monitor != null) Console.WriteLine($"  Monitor: {monitor.Width}x{monitor.Height} {monitor.CurrentHz} Hz (máx. {monitor.MaxHz} Hz)");

        // Presets Unreal novos: só grupos de qualidade e chaves da seção do próprio jogo, sem mexer no resto do arquivo
        var pubg = GameConfigService.Presets.Single(p => p.Id == "pubg");
        var (pubgText, pubgChanges) = GameConfigService.SetIniValues("[/Script/TslGame.TslGameUserSettings]\r\nbUseVSync=True\r\nMouseSensitivity=50\r\n\r\n[ScalabilityGroups]\r\nsg.ShadowQuality=3\r\nsg.TextureQuality=3\r\n", pubg.Values);
        Assert(pubgChanges == pubg.Values.Length && pubgText.Contains("bUseVSync=False") && pubgText.Contains("MouseSensitivity=50") && pubgText.Contains("sg.ShadowQuality=0") && pubgText.Contains("sg.TextureQuality=3"),
            "Preset do PUBG troca sombras e V-Sync e preserva texturas e sensibilidade");
        Assert(new[] { "pubg", "thefinals", "marvelrivals", "deadbydaylight", "overwatch", "rainbowsix", "dota2", "deadlock", "rust", "battlefield6" }.All(id => GameArtService.SteamAppId(id) is not null), "Jogos novos têm capa da Steam");
        Assert(GameConfigService.Presets.Select(p => p.Id).Distinct().Count() == GameConfigService.Presets.Length, "IDs dos presets são únicos");

        // Formatos novos: Overwatch (Chave = "valor"), Rust e Battlefield (chave valor) e Tarkov (JSON)
        var (owText, owChanges) = GameConfigService.SetIniValues("[Render.13]\r\nDirectionalShadowDetail = \"2\"\r\nFrameRateCap = \"300.000000\"\r\n", new ConfigValue[]
            { new("Render.13", "DirectionalShadowDetail", "0"), new("Render.13", "LightQuality", "0"), new("Cinematics.1", "ShowIntro", "0") }, quoted: true);
        Assert(owChanges == 3 && owText.Contains("DirectionalShadowDetail = \"0\"") && owText.Contains("FrameRateCap = \"300.000000\"") && owText.Contains("LightQuality = \"0\"") && owText.Contains("[Cinematics.1]\r\nShowIntro = \"0\""),
            "Overwatch: valores entre aspas trocados e acrescentados, o resto preservado");
        var (rustText, rustChanges) = GameConfigService.SetSpacedValues("graphics.vsync \"1\"\r\nfps.limit \"144\"\r\n", new ConfigValue[] { new("", "graphics.vsync", "0"), new("", "effects.ao", "False") });
        Assert(rustChanges == 2 && rustText.Contains("graphics.vsync \"0\"") && rustText.Contains("fps.limit \"144\"") && rustText.Contains("effects.ao \"False\""), "Rust: linhas chave \"valor\" mantêm as aspas");
        var (bfText, _) = GameConfigService.SetSpacedValues("GstRender.VSyncMode 1\r\nGstRender.Dx12Enabled 1\r\n", new ConfigValue[] { new("", "GstRender.VSyncMode", "0"), new("", "GstRender.FilmGrain", "0") });
        Assert(bfText.Contains("GstRender.VSyncMode 0") && bfText.Contains("GstRender.Dx12Enabled 1") && bfText.Contains("GstRender.FilmGrain 0") && !bfText.Contains('"'), "Battlefield: linhas chave valor sem aspas");
        var (tarkovText, tarkovChanges) = GameConfigService.SetJsonValues("{\"ZBlur\":true,\"ShadowsQuality\":2,\"Ssao\":\"High\",\"Other\":5}", new ConfigValue[]
            { new("", "ZBlur", "false"), new("", "ShadowsQuality", "0"), new("", "Ssao", "Off") });
        using (var tarkovJson = JsonDocument.Parse(tarkovText))
            Assert(tarkovChanges == 3 && tarkovJson.RootElement.GetProperty("ZBlur").ValueKind == JsonValueKind.False && tarkovJson.RootElement.GetProperty("ShadowsQuality").GetInt32() == 0
                && tarkovJson.RootElement.GetProperty("Ssao").GetString() == "Off" && tarkovJson.RootElement.GetProperty("Other").GetInt32() == 5, "Tarkov: JSON mantém os tipos (booleano, número, texto) e o resto");
        foreach (var preset in GameConfigService.Presets.Where(p => GameConfigService.ConfigPath(p) != null)) Console.WriteLine($"  Jogo encontrado neste PC: {preset.Name} → {GameConfigService.ConfigPath(preset)}");
        Console.WriteLine($"  Bibliotecas da Steam: {string.Join(" | ", GameConfigService.SteamLibraries())}");

        // Valores das otimizações do script: só o que tem valor aplicado e foi trocado depois conta como desfeito
        var driftKey = @"Software\PQueirozOptimizer-Deriva-" + Environment.ProcessId;
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(driftKey)) { k.SetValue("Igual", 5, Microsoft.Win32.RegistryValueKind.DWord); k.SetValue("Trocado", 1, Microsoft.Win32.RegistryValueKind.DWord); k.SetValue("Texto", "a"); k.SetValue("Grande", -1, Microsoft.Win32.RegistryValueKind.DWord); }
        try
        {
            var driftFile = Path.Combine(root, "deriva.json");
            string Item(string name, string applied) => $"{{\"Tipo\":\"Registro\",\"Etapa\":\"Etapa {name}\",\"Caminho\":\"HKCU:\\\\{driftKey.Replace("\\", "\\\\")}\",\"Nome\":\"{name}\",\"Existia\":false{applied}}}";
            File.WriteAllText(driftFile, "{\"Nome\":\"Teste\",\"Itens\":[" + string.Join(",",
                Item("Igual", ",\"AplicadoExiste\":true,\"ValorAplicado\":5,\"TipoAplicado\":\"DWord\""),
                Item("Trocado", ",\"AplicadoExiste\":true,\"ValorAplicado\":0,\"TipoAplicado\":\"DWord\""),
                Item("Texto", ",\"AplicadoExiste\":true,\"ValorAplicado\":\"a\",\"TipoAplicado\":\"String\""),
                Item("Grande", ",\"AplicadoExiste\":true,\"ValorAplicado\":4294967295,\"TipoAplicado\":\"DWord\""),
                Item("Apagado", ",\"AplicadoExiste\":false,\"ValorAplicado\":null,\"TipoAplicado\":null"),
                Item("SemValorAplicado", ""),
                Item("Recriado", ",\"AplicadoExiste\":false,\"ValorAplicado\":null,\"TipoAplicado\":null")) + "]}");
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(driftKey, true)) k!.SetValue("Recriado", 3, Microsoft.Win32.RegistryValueKind.DWord);
            var drifted = ScriptTweakDrift.Find(driftFile).Select(d => d.Name).OrderBy(n => n).ToList();
            Assert(drifted.SequenceEqual(new[] { "Recriado", "Trocado" }), $"Otimizações desfeitas: só valores trocados ou recriados depois (achados: {string.Join(", ", drifted)})");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(driftKey, false); }

        // BIOS (formato do SCEWIN): mover o "*" só altera o item escolhido e preserva o resto do bloco
        var nvram = "// AMISCE Utility. Ver 5.05\r\nHIICrc32= 8DE3D5A6\r\n\r\n" +
            "Setup Question\t= Above 4G Decoding\r\nHelp String\t= Enables 64bit decoding\r\nToken\t=17\t// Do NOT change this line\r\nOffset\t=4A\r\nWidth\t=01\r\nBIOS Default\t=[00]Disabled\r\n" +
            "Options\t=*[00]Disabled\t// Move \"*\" to the desired Option\r\n         [01]Enabled\r\n\r\n" +
            "Setup Question\t= CSM Support\r\nToken\t=18\t// Do NOT change this line\r\nOptions\t=*[00]Disabled\t// Move \"*\" to the desired Option\r\n         [01]Enabled\r\n\r\n" +
            "Setup Question\t= Re-Size BAR Support\r\nToken\t=19\t// Do NOT change this line\r\nOptions\t=[00]Disabled\t// Move \"*\" to the desired Option\r\n        *[01]Auto\r\n\r\n" +
            "Setup Question\t= PCIe Link Width\r\nToken\t=20\t// Do NOT change this line\r\nValue\t=<16>\r\n";
        var bios = BiosService.Parse(nvram, out var biosHeader);
        Assert(bios.Count == 4 && bios[0].Question == "Above 4G Decoding" && bios[0].Options.Count == 2 && bios[0].SelectedIndex == 0 && bios[2].SelectedLabel == "Auto" && bios[3].NumericValue == "16", "Arquivo do SCEWIN lido (opções, selecionada e valor numérico)");
        Assert(BiosService.ApplyRecommendations(bios) == 1 && bios[0].SelectedLabel == "Enabled" && !bios[2].Changed, "Recomendações de BIOS mudam só o necessário (ReBAR já em Auto fica)");
        var rendered = BiosService.RenderBlock(bios[0]);
        Assert(rendered.Contains("Options\t=[00]Disabled\t// Move \"*\" to the desired Option") && rendered.Contains("        *[01]Enabled") && rendered.Contains("Token\t=17\t// Do NOT change this line"), "Bloco da BIOS regravado com o * na opção nova");
        var written = BiosService.Serialize(biosHeader, bios.Where(s => s.Changed));
        Assert(written.Contains("Above 4G Decoding") && !written.Contains("CSM Support") && written.StartsWith("// AMISCE"), "Só os itens alterados vão para o arquivo de gravação");
        Assert(BiosService.Parse(written, out _).Single().SelectedLabel == "Enabled", "Arquivo gravado volta a ser lido com o valor novo");
        var csmOn = BiosService.Parse(nvram.Replace("Options\t=*[00]Disabled\t// Move \"*\" to the desired Option\r\n         [01]Enabled\r\n\r\nSetup Question\t= Re-Size", "Options\t=[00]Disabled\t// Move \"*\" to the desired Option\r\n        *[01]Enabled\r\n\r\nSetup Question\t= Re-Size").Replace("        *[01]Auto", "         [01]Auto").Replace("Options\t=[00]Disabled\t// Move \"*\" to the desired Option\r\n         [01]Auto", "Options\t=*[00]Disabled\t// Move \"*\" to the desired Option\r\n         [01]Auto"), out _);
        BiosService.ApplyRecommendations(csmOn);
        Assert(csmOn[1].SelectedLabel == "Enabled" && csmOn[2].SelectedLabel == "Disabled", "Resizable BAR não é ligado com CSM ativo (evita PC sem iniciar)");

        // Configurações de jogos
        var (ini, iniChanges) = GameConfigService.SetIniValues("[/Script/FortniteGame.FortGameUserSettings]\nbUseVSync=True\nFrameRateLimit=0.000000\n\n[ScalabilityGroups]\nsg.ShadowQuality=3\n", new[]
        {
            new ConfigValue("/Script/FortniteGame.FortGameUserSettings", "bUseVSync", "False"), new ConfigValue("ScalabilityGroups", "sg.ShadowQuality", "0"),
            new ConfigValue("ScalabilityGroups", "sg.EffectsQuality", "0"), new ConfigValue("Nova", "X", "1"),
        }, "\n");
        Assert(iniChanges == 4 && ini.Contains("bUseVSync=False\nFrameRateLimit") && ini.Contains("sg.ShadowQuality=0\nsg.EffectsQuality=0") && ini.EndsWith("[Nova]\nX=1"), "Arquivo .ini alterado por seção, com chaves novas no lugar certo");
        var (kv, kvChanges) = GameConfigService.SetQuotedValues("\"VideoConfig\"\n{\n\t\"setting.mat_vsync\"\t\t\"1\"\n\t\"setting.other\"\t\t\"5\"\n}\n", new[] { new ConfigValue("", "setting.mat_vsync", "0"), new ConfigValue("", "setting.r_low_latency", "1") }, "\n");
        Assert(kvChanges == 2 && kv.Contains("\t\"setting.mat_vsync\"\t\t\"0\"") && kv.Contains("\t\"setting.r_low_latency\"\t\t\"1\"\n}") && kv.Contains("\"setting.other\"\t\t\"5\""), "Arquivo \"chave\" \"valor\" alterado sem mexer no resto");
        TestValorantProfiles(root);

        // NVIDIA: só leitura (gravar exige administrador e mudaria o driver deste PC)
        if (NvidiaProfileService.IsAvailable())
        {
            var current = NvidiaProfileService.ReadCurrent();
            Assert(current.Count == NvidiaProfileService.Settings.Length, "Configurações NVIDIA lidas do driver");
            foreach (var s in NvidiaProfileService.Settings) Console.WriteLine($"  NVIDIA {s.Title}: {s.Describe(current[s.Id])}");
            // Perfil por jogo (só leitura): o driver traz perfil pronto para jogos conhecidos e não para um nome inventado
            var cs2Profile = NvidiaProfileService.ReadGame("cs2.exe");
            Assert(cs2Profile is { } p && p.Count == NvidiaProfileService.Settings.Length, "Perfil NVIDIA do jogo encontrado pelo executável (cs2.exe)");
            Assert(NvidiaProfileService.ReadGame("pqo-executavel-inexistente-123.exe") is null, "Executável sem perfil no driver é reconhecido como ausente");
            Console.WriteLine($"  NVIDIA perfil cs2.exe: {string.Join(", ", NvidiaProfileService.Settings.Select(s => $"{s.Title}={s.Describe(cs2Profile![s.Id])}"))}");
        }
        else Console.WriteLine("SKIP NVIDIA indisponível neste PC");
        // As máquinas do GitHub Actions não têm placa de vídeo
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && DriverCleanService.DetectGpus().Count == 0) Console.WriteLine("SKIP Sem placa de vídeo no servidor de testes");
        else Assert(DriverCleanService.DetectGpus().Count > 0, "Placa de vídeo detectada pelo registro");

        Assert(MainWindowRate(12_500_000 / 8) == "12.5 Mbps" || MainWindowRate(12_500_000 / 8) == "12,5 Mbps", "Velocidade de rede formatada em Mbps");

        // Visão geral: leitura nativa (antes era um PowerShell com WMI de ~3 s a cada abertura)
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var snap = new SystemInfoService().Read();
        watch.Stop();
        Console.WriteLine($"  Sistema: {snap.OperatingSystem} | {snap.Build} | {snap.Architecture} | {snap.Processor} | {snap.Graphics} | {snap.MemoryGb} GB | {snap.StorageGb}/{snap.FreeGb} GB | ligado desde {snap.BootTime:g} | {watch.ElapsedMilliseconds} ms");
        Assert(snap.OperatingSystem.StartsWith("Microsoft Windows") && snap.Build.All(char.IsDigit), "Nome e build do Windows lidos do registro");
        Assert(int.Parse(snap.Build) < 22000 || !snap.OperatingSystem.Contains("Windows 10"), "Windows 11 (e Server 2022+) não aparece como Windows 10");
        Assert(snap.Processor != "Não disponível" && snap.MemoryGb > 0 && snap.StorageGb > 0 && snap.FreeGb > 0 && snap.FreeGb <= snap.StorageGb, "Processador, memória e disco lidos sem WMI");
        Assert(snap.BootTime is { } boot && boot < DateTime.Now && boot > DateTime.Now.AddYears(-1), "Horário de inicialização coerente");
        Assert(watch.ElapsedMilliseconds < 500, "Leitura do sistema leva menos de meio segundo");
    }

    static string MainWindowRate(double bytesPerSecond) =>
        (string)typeof(MainWindow).GetMethod("FormatRate", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { bytesPerSecond })!;

    static void TestScheduledTaskToggle(AutorunsService service)
    {
        const string task = "PQO-Verificacao";
        // Roda o cmd: mesmo sendo um programa do Windows, tarefa de terceiros que usa interpretador fica visível
        var created = RunTool("schtasks.exe", "/Create", "/TN", task, "/TR", "cmd.exe /c exit", "/SC", "DAILY", "/ST", "23:59", "/F");
        if (created != 0) { Console.WriteLine($"SKIP Tarefa de teste não pôde ser criada (código {created})"); return; }
        try
        {
            AutorunEntry Find() => service.ScanAsync().GetAwaiter().GetResult().Single(e => e.Category == AutorunCategory.Tasks && e.Key == @"\" + task);
            var entry = Find();
            Assert(entry.Enabled && entry.Detail.Contains("Diariamente") && !entry.IsWindows, "Tarefa agendada lida com o gatilho e visível");
            service.SetEnabledAsync(entry, false).GetAwaiter().GetResult();
            Assert(!Find().Enabled, "Tarefa desativada no Agendador de Tarefas");
            service.SetEnabledAsync(entry, true).GetAwaiter().GetResult();
            Assert(Find().Enabled, "Tarefa reativada");
        }
        finally { RunTool("schtasks.exe", "/Delete", "/TN", task, "/F"); }
    }

    // Mexer em serviços exige administrador: roda no GitHub Actions, localmente só quando o terminal está elevado
    static void TestServiceToggle(AutorunsService service)
    {
        var principal = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
        if (!principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)) { Console.WriteLine("SKIP Serviço de teste exige administrador"); return; }
        const string name = "PQOVerificacao";
        RunTool("sc.exe", "delete", name);
        // O serviço só é configurado, nunca iniciado; o executável só precisa existir
        Assert(RunTool("sc.exe", "create", name, "binPath=", Path.Combine(Environment.SystemDirectory, "cmd.exe"), "start=", "delayed-auto") == 0, "Serviço de teste criado");
        try
        {
            AutorunEntry Find() => service.ScanAsync().GetAwaiter().GetResult().Single(e => e.Category == AutorunCategory.Services && e.Key == name);
            var entry = Find();
            Assert(entry.Enabled && entry.Detail.StartsWith("Automático (atraso"), "Serviço automático com início atrasado lido");
            service.SetEnabledAsync(entry, false).GetAwaiter().GetResult();
            var disabled = Find();
            Assert(!disabled.Enabled && disabled.Detail.StartsWith("Manual"), "Desativar passa o serviço para Manual e ele continua na lista");
            service.SetEnabledAsync(disabled, true).GetAwaiter().GetResult();
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name);
            Assert(key?.GetValue("Start") as int? == 2 && key.GetValue("DelayedAutostart") as int? == 1, "Reativar devolve o início automático atrasado original");
        }
        finally { RunTool("sc.exe", "delete", name); }
    }

    static void TestPowerMode()
    {
        // Resolve as funções nativas declaradas (DLL + nome) sem executá-las. As do modo de energia ficam de
        // fora: não são documentadas e podem faltar no Windows Server do CI (o app só esconde os modos).
        System.Runtime.InteropServices.Marshal.PrelinkAll(typeof(AutorunsService));
        foreach (var method in typeof(PowerModeService).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                     .Where(m => m.GetCustomAttribute<System.Runtime.InteropServices.DllImportAttribute>() != null && !m.Name.Contains("Overlay")))
            System.Runtime.InteropServices.Marshal.Prelink(method);
        Assert(true, "Funções nativas de energia, serviços e ícones existem neste Windows");
        Assert(PowerModeService.ModeFromOverlay(PowerModeService.OverlayFor(PowerMode.Efficiency)) == PowerMode.Efficiency
            && PowerModeService.ModeFromOverlay(PowerModeService.OverlayFor(PowerMode.Performance)) == PowerMode.Performance
            && PowerModeService.ModeFromOverlay(Guid.Empty) == PowerMode.Balanced, "Modos de energia mapeados para os valores do Windows");
        var plans = PowerModeService.GetPlans();
        Assert(PowerModeService.GetActivePlan() is { } active && plans.Any(p => p.Id == active && p.Name.Length > 0), "Planos de energia lidos com nome e plano ativo");
        Assert(PowerModeService.Describe(new PowerSource(true, false, 45, TimeSpan.FromMinutes(130), false)) == "Na bateria · 45% · cerca de 2h 10min restantes"
            && PowerModeService.Describe(new PowerSource(false, true, null, null, false)) == "Computador sem bateria (desktop)", "Estado da bateria descrito");
        var arguments = PowerModeService.ShortcutArguments(@"C:\Program Files\Qrztweaks\Qrztweaks.exe");
        Assert(arguments.Contains("__COMPAT_LAYER=RunAsInvoker") && arguments.EndsWith("\"C:\\Program Files\\Qrztweaks\\Qrztweaks.exe\" --power-mode"), "Atalho abre o seletor sem pedir administrador");
        Translator.IsEnglish = true;
        Assert(Translator.Tr("Na bateria · 45% · cerca de 2h 10min restantes") == "On battery · 45% · about 2h 10min left" && Translator.Tr("Ativado: Melhor desempenho") == "Activated: Best performance", "Seletor de energia traduzido");
        Assert(Translator.Tr("5 ativos · 0 desativados · 210 itens do Windows ocultos") == "5 enabled · 0 disabled · 210 Windows entries hidden", "Resumo da Inicialização traduzido");
        Translator.IsEnglish = false;
    }

    static int RunTool(string file, params string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(start)!;
        process.StandardOutput.ReadToEnd(); process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>Assistente de BIOS nas telas de teste: perfil fixo (TUF B460M-PLUS) e verificação de BIOS simulada, sem WMI nem internet.</summary>
    static void PrepareBiosAdvisor(MainWindow window)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var advisor = (PQueirozOptimizer.BiosAdvisor.BiosAdvisorService)typeof(MainWindow).GetProperty("Advisor", flags)!.GetValue(window)!;
        advisor.UseProfile(BiosAdvisorTests.TufB460());
        // Sem internet nas telas de teste: o banco usado é o embutido
        typeof(MainWindow).GetField("_advisorDatabaseChecked", flags)!.SetValue(window, true);
        typeof(MainWindow).GetField("_biosUpdateCheck", flags)!.SetValue(window, Task.FromResult(new PQueirozOptimizer.BiosAdvisor.Updates.BiosUpdateResult(
            PQueirozOptimizer.BiosAdvisor.Updates.BiosUpdateStatus.UpdateAvailable, "0708", "2003", new DateTime(2026, 3, 16), "https://www.asus.com/supportonly/tuf%20gaming%20b460m-plus/helpdesk_bios/", "asus.com")));
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var root = Path.GetFullPath(args.FirstOrDefault() ?? "artifacts/verification");
            Directory.CreateDirectory(root);
            // Os testes nunca escrevem no registro de atividade real do usuário
            PQueirozOptimizer.Services.ActivityLog.DefaultPath = Path.Combine(root, "teste.log");
            if (args.Contains("--branding")) { BrandingTests.Run(); return 0; }
            if (args.Contains("--recovery")) { RecoveryTests.Run(); return 0; }
            if (args.Contains("--safety")) { SafetyTests.Run(Path.Combine(root, "safety")); return 0; }
            if (args.Contains("--v2")) { V2Tests.Run(Path.Combine(root, "v2")); return 0; }
            if (args.Contains("--hardening")) { HardeningTests.Run(Path.Combine(root, "hardening")); return 0; }
            if (args.Contains("--notebook-energy")) { NotebookEnergyTests.Run(Path.Combine(root, "notebook-energy")); return 0; }
            if (args.Contains("--disklens")) { DiskLensTests.Run(Path.Combine(root, "disklens"), args.Contains("--render")); return 0; }
            if (args.Contains("--disklens-recycle")) { DiskLensTests.RecycleProbe(Path.Combine(root, "disklens-recycle")); return 0; }
            // Fotos e vídeo do site (não rodam os testes)
            if (args.Contains("--shots")) return Media.Shots(root);
            if (args.Contains("--disklens-shot")) return Media.DiskLensShot(root);
            if (args.Contains("--tour")) return Media.Tour(root);
            if (args.Contains("--switches")) return Switches();
            if (args.Contains("--videoshots")) return Media.VideoShots(root);
            if (args.Contains("--ui")) return UiShots.Run(root, args);
            if (args.Contains("--v4-system")) { V4SystemTests.Run(Path.Combine(root, "v4-system")); V4SystemTests.Regressions(Path.Combine(root, "v4-regressoes")); return 0; }
            RecoveryTests.Run();
            V4SystemTests.Run(Path.Combine(root, "v4-system"));
            V4SystemTests.Regressions(Path.Combine(root, "v4-regressoes"));
            SafetyTests.Run(Path.Combine(root, "safety"));
            V2Tests.Run(Path.Combine(root, "v2"));
            HardeningTests.Run(Path.Combine(root, "hardening"));
            NotebookEnergyTests.Run(Path.Combine(root, "notebook-energy"));
            DiskLensTests.Run(Path.Combine(root, "disklens"));
            var log = new ActivityLog(Path.Combine(root, "verification.log"));
            BiosAdvisorTests.Run();
            if (args.Contains("--bios-advisor-live")) return BiosAdvisorTests.Live(log);
            if (args.Contains("--bios-advisor")) return 0;
            var bridge = new PowerShellBridge(log);
            // Algumas etapas só aparecem quando se aplicam ao PC (desktop, GPU AMD, Windows 11 24H2...)
            int If(string requirement) => SystemConditions.Satisfies(requirement) ? 1 : 0;
            var standardSteps = bridge.GetSteps("padrao");
            var advancedSteps = bridge.GetSteps("gamer");
            Assert(standardSteps.Count == 6 + 2 * If("desktop"), $"Plano padrão: {standardSteps.Count} etapas (+ Qrz e hibernação em desktop)");
            Assert(advancedSteps.Count == 13 + If("win11") + 2 * If("desktop") + If("amd"), $"Plano avançado: {advancedSteps.Count} etapas (+ Qrz, Windows 11, Power Throttling e ULPS quando aplicáveis)");
            Assert(standardSteps.Any(s => s.Name == "Plano de energia Qrz") == SystemConditions.IsDesktop &&
                advancedSteps.Any(s => s.Name == "Plano de energia Qrz") == SystemConditions.IsDesktop,
                "Plano Qrz só aparece em desktops nos dois planos");
            Assert(PowerShellBridge.ClassifyRisk("@{ Nome = \"X\"; Risco = \"alto\"; Acao = {") == StepRisk.High && PowerShellBridge.ClassifyRisk("{\n    # risco: moderado\n") == StepRisk.Moderate && PowerShellBridge.ClassifyRisk("{ ipconfig /flushdns }") == StepRisk.Moderate, "Risco lido da tabela, do comentário ou moderado por padrão");
            Assert(!bridge.GetSteps("gamer").Any(s => s.Name.Contains("MSI")), "Modo MSI não é aplicado automaticamente");
            Assert(SystemConditions.Satisfies(null) && SystemConditions.Satisfies("desconhecida") && SystemConditions.Satisfies("win10") != SystemConditions.Satisfies("win11"), "Condições: vazia e desconhecida liberam; Windows 10 e 11 se excluem");
            var keepServices = bridge.GetSteps("gamerservicos");
            var gamerNames = bridge.GetSteps("gamer").Select(s => s.Name).ToHashSet();
            Console.WriteLine($"  Sem parar serviços: {keepServices.Count} de {gamerNames.Count} etapas (sem: {string.Join(", ", gamerNames.Except(keepServices.Select(s => s.Name)))})");
            Assert(keepServices.SequenceEqual(bridge.GetSteps("gamer")), "Plano sem parar serviços não muda etapas sem ações de serviço");
            Assert(UpdateService.ReleaseNotes("## Novidades\n\n- Um\n* Dois\nTexto solto\n**Full Changelog**: x\n- Full Changelog: y").SequenceEqual(new[] { "Um", "Dois" }), "Novidades da release lidas só dos itens de lista");
            Assert(!UpdateService.CanAutoInstall(new UpdateInfo(true, "1.0.0", "1.1.0", null, "https://github.com/PQueirozDev/Optimizer/releases/download/v1.1.0/Setup.exe", "Setup.exe", null)), "Atualização sem hash publicado não é instalada automaticamente");
            Assert(bridge.GetSteps("debloat").Count == 21 + If("win10") + 2 * If("win11") + 2 * If("win11-24h2") + If("win11-pre24h2"), "Plano debloat contém as etapas atuais e condições do Windows");
            // O aviso da tela de revisão vem do código da etapa, não de palavras do nome
            StepEffect Effect(string operation, string step) => bridge.GetSteps(operation).First(s => s.Name == step).Effect;
            Assert(Effect("debloat", "Pesquisa na web removida do menu Iniciar") == StepEffect.Backup, "Ajuste de registro com backup não é marcado como irreversível pelo nome");
            Assert(Effect("debloat", "Cortana removida") == StepEffect.Irreversible && Effect("debloat", "OneDrive removido") == StepEffect.Irreversible, "Remoção de apps marcada como não reversível");
            Assert(Effect("padrao", "Limpando cache DNS") == StepEffect.OneOff && Effect("gamer", "Otimizando unidades de disco") == StepEffect.OneOff, "Cache DNS e TRIM são ações pontuais");
            Assert(Effect("padrao", "Executando limpeza de disco (cleanmgr)") == StepEffect.Irreversible && (If("desktop") == 0 || Effect("padrao", "Plano de energia Qrz") == StepEffect.Backup), "Limpeza de disco não reversível e plano de energia com backup");
            Assert(If("desktop") == 0 || new[] { "padrao", "gamer", "inteligente" }.All(op => bridge.GetSteps(op).Any(s => s.Name == "Plano de energia Qrz")), "Otimizações usam o plano de energia Qrz");
            Assert(new[] { "padrao", "gamer", "gamerservicos", "inteligente" }.All(op => !bridge.GetSteps(op).Any(s => s.Name.Contains("Desempenho Maximo") || s.Name.Contains("Alto Desempenho"))), "Nenhuma otimização ativa Desempenho Máximo ou Alto Desempenho");
            Assert(bridge.GetSteps("gamer").Count(s => s.Effect == StepEffect.Irreversible) == 0, "Versão Avançada não tem etapa irreversível");
            var configPath = Path.Combine(root, "config-test.json");
            File.WriteAllText(configPath, """{"activeProfile":"Modo Gamer","profiles":[{"name":"Modo Gamer","enabledOptimizations":null}]}""");
            var config = new ConfigService(configPath);
            Assert(config.Config.ActiveProfile == "Modo Gamer", "Perfil gamer preservado na carga");
            Assert(config.GetActiveProfile().EnabledOptimizations.Count > 0, "Lista nula de ajustes recuperada");
            config.Save();
            Assert(new ConfigService(configPath).Config.ActiveProfile == "Modo Gamer", "Perfil persiste após salvar");
            // Regravar a cada abertura disputava o arquivo com outra instância ("config.json.tmp em uso")
            File.SetLastWriteTimeUtc(configPath, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            _ = new ConfigService(configPath);
            Assert(File.GetLastWriteTimeUtc(configPath).Year == 2020, "Abrir sem mudanças não regrava as preferências");
            Assert(ConfigService.ShowsEverything("Padrão") && !ConfigService.ShowsEverything("Modo Avançado"), "Modos que sempre exibem tudo identificados");
            var driver = new DriverService();
            SystemSnapshot Snapshot(string gpu) => new("Windows", "1", "x64", "CPU", gpu, 16, 100, 50, DateTime.Now.AddHours(-1), false);

            // Painel: números não passam mais por texto formatado ("1.863,0 GB" era lido como 0 GB)
            var bigDisk = new SystemSnapshot("Windows", "1", "x64", "CPU", "GPU", 16, 1863, 1000, DateTime.Now.AddHours(-5), true);
            Assert(Math.Abs(bigDisk.FreePercent - 53.68) < 0.1, "Disco de 2 TB calcula o espaço livre (antes aparecia 0% livre)");
            Assert(bigDisk.Storage.EndsWith(" TB") && bigDisk.Uptime.TotalHours is > 4.9 and < 5.1 && bigDisk.UptimeText == "5h 0m", "Tamanho em TB e tempo ligado pela hora do boot");
            var health = ((int Score, string Headline, string Tone))typeof(MainWindow).GetMethod("HealthScore", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { bigDisk })!;
            Assert(health.Score == 100 && health.Tone == "Success", "Disco grande e saudável mantém a nota máxima");
            var fullDisk = bigDisk with { FreeGb = 90 };
            Assert(((int Score, string, string))typeof(MainWindow).GetMethod("HealthScore", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { fullDisk })! is { Score: 65 }, "Disco quase cheio reduz a nota");
            Assert(!driver.GetAllDrivers(Snapshot("AMD Radeon")).First(d => d.Id == "nvcleanstall").IsRecommendedForCurrentHardware, "NVIDIA não recomendado para AMD");
            Assert(driver.GetAllDrivers(Snapshot("AMD Radeon"))[0] is { Vendor: "AMD", IsRecommendedForCurrentHardware: true } amd && amd.OfficialDownloadUrl!.Contains("amd.com"), "Placa AMD abre a página oficial da AMD");
            Assert(driver.GetAllDrivers(Snapshot("NVIDIA GeForce")).First(d => d.Id == "nvcleanstall").IsRecommendedForCurrentHardware, "NVIDIA recomendado para GPU compatível");

            var cleanRoot = Path.Combine(root, "clean-fixtures");
            Directory.CreateDirectory(cleanRoot);
            var old = Path.Combine(cleanRoot, "old.tmp");
            var recent = Path.Combine(cleanRoot, "recent.tmp");
            var changed = Path.Combine(cleanRoot, "changed.tmp");
            var outside = Path.Combine(root, "outside.tmp");
            foreach (var file in new[] { old, recent, changed, outside }) File.WriteAllText(file, "fixture");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
            File.SetLastWriteTimeUtc(changed, DateTime.UtcNow.AddDays(-3));
            CleanFile Entry(string path) { var info = new FileInfo(path); return new(path, info.Length, info.LastWriteTimeUtc); }
            var entries = new[] { Entry(old), Entry(recent), Entry(changed), Entry(outside) };
            File.AppendAllText(changed, "changed");
            var result = new QuickCleanService(log).CleanAsync(new[] { new CleanCategory("Teste", cleanRoot, entries, 0) }).GetAwaiter().GetResult();
            Assert(result.Removed == 1 && !File.Exists(old), "Limpeza remove somente arquivo antigo aprovado");
            Assert(File.Exists(recent) && File.Exists(changed) && File.Exists(outside), "Limpeza preserva recente, alterado e fora da raiz");

            // Tradução da saída do script e das classificações do console ao vivo
            Translator.IsEnglish = true;
            Assert(Translator.Tr("Limpando cache DNS") == "Clearing DNS cache", "Nome de etapa traduzido");
            Assert(Translator.Tr("Resumo: 5 aplicado(s), 0 falha(s)") == "Summary: 5 applied, 0 failed", "Resumo do script traduzido");
            Assert(MainWindow.ClassifyLine("  [3/16]    [OK] Limpando cache DNS") is { Tone: "Success", Text: "Limpando cache DNS" }, "Linha de sucesso classificada");
            Assert(MainWindow.ClassifyLine("[FALHA] Cortana removida: acesso negado") is { Tone: "Danger" }, "Linha de falha classificada");
            Assert(MainWindow.ClassifyLine("======================") is null, "Moldura decorativa ignorada");
            Assert(Translator.Tr("Cortana removida: acesso negado").StartsWith("Cortana removed: "), "Rótulo antes de dois-pontos traduzido");
            Assert(Translator.Tr("  ● Disponível para download oficial") == "  ● Available for official download", "Símbolo e espaços preservados");
            Assert(Translator.Tr("Tarefa \\Microsoft\\Windows\\Autochk\\Proxy nao existe neste Windows; nada a fazer.").StartsWith("Task \\Microsoft"), "Tarefa ausente traduzida");
            Assert(Translator.Tr("Otimização — cancelado. O que já foi aplicado aparece no Histórico.") == "Optimization — cancelled. What was already applied shows up in History.", "Cancelamento traduzido");
            Assert(Translator.Tr("CPU em uso agora: 12%") == "CPU in use now: 12%", "Uso de CPU do benchmark traduzido");
            Assert(MainWindow.ClassifyLine("[AVISO] Pouco espaco livre em disco") is { Tone: "Warning" } && MainWindow.ClassifyLine("[OK] TRIM: Ativo") is { Tone: "Success" }, "Linhas do diagnóstico coloridas pela marcação");
            Assert(MainWindow.ParseLiveMarker("[PLANO] {\"Etapas\":[\"A\",\"B\"],\"Atividade\":\"Otimizacao Padrao\"}") is { Kind: "plan", Activity: "Otimizacao Padrao", Steps: ["A", "B"] }, "Plano de etapas lido");
            Assert(MainWindow.ParseLiveMarker("[PLANO] {\"Etapas\":\"Só uma\",\"Atividade\":\"X\"}") is { Steps: ["Só uma"] }, "Plano com uma etapa (PowerShell desembrulha a lista)");
            Assert(MainWindow.ParseLiveMarker("[ETAPA] Limpando cache DNS") is { Kind: "step", Steps: ["Limpando cache DNS"] }, "Início de etapa lido");
            Assert(MainWindow.ParseLiveMarker("[OK] Limpando cache DNS") is null && MainWindow.ParseLiveMarker("[PLANO] {quebrado") is null, "Linhas comuns e plano inválido ignorados");
            Assert(Translator.Tr("3 de 12 etapas · faltam 9") == "3 of 12 steps · 9 left", "Progresso das etapas traduzido");
            Translator.IsEnglish = false;
            Assert(Translator.Tr("Limpando cache DNS") == "Limpando cache DNS", "Português permanece sem alteração");

            // Inicialização: formato das chaves StartupApproved (mesmo do Gerenciador de Tarefas)
            Assert(StartupService.IsEnabled(null) && StartupService.IsEnabled(new byte[] { 2, 0, 0, 0 }) && !StartupService.IsEnabled(new byte[] { 3, 0, 0, 0 }), "Estado de inicialização lido corretamente");
            Assert(StartupService.BuildApprovedValue(false, DateTime.UtcNow) is { Length: 12 } off && off[0] == 3 && BitConverter.ToInt64(off, 4) > 0, "Desativar grava 03 + data");
            Assert(StartupService.BuildApprovedValue(true, DateTime.UtcNow) is { Length: 12 } on && on[0] == 2, "Ativar grava 02");
            Assert(StartupService.ExecutablePath("\"C:\\Program Files\\App\\a.exe\" --min") == @"C:\Program Files\App\a.exe", "Caminho entre aspas extraído");
            Assert(StartupService.ExecutablePath(@"C:\Tools\b.exe -silent") == @"C:\Tools\b.exe", "Caminho sem aspas extraído");

            // Código aberto: não existe mais tela de ativação, licença nem plano que bloqueie uma página
            var appTypes = typeof(MainWindow).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
            Assert(!new[] { "ActivationWindow", "LicenseService", "LicenseInfo", "PlanAccess", "RevocationService" }.Any(appTypes.Contains), "Sem chave: nenhum tipo de licença ou plano no aplicativo");
            CustomizeTests.Run();
            Assert(ProjectLinks.Repository == "https://github.com/PQueirozDev/Optimizer" && ProjectLinks.Site.StartsWith("https://qrztwk.pqueirozdev.com.br", StringComparison.Ordinal), "Links do projeto apontam para o repositório e o site atuais");
            TestStartupPage(log);
            TestPowerMode();
            TestGamingFeatures(root);

            if (args.Contains("--i18n"))
            {
                var app = CreateTestApp();
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                Translator.Attach();
                Translator.IsEnglish = true;
                var window = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
                typeof(MainWindow).GetField("_loc", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!.GetType().GetMethod("SetLanguage")!.Invoke(typeof(MainWindow).GetField("_loc", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window), new object[] { "en" });
                window.Show();
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                void Wait(int ms) { var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); }
                var portuguese = new System.Text.RegularExpressions.Regex(@"[áàâãéêíóôõúçÁÉÍÓÚÇÃÕ]|\b(de|do|da|dos|das|para|com|seu|sua|você|não|nao|um|uma|os|pelo|pela|ou|está|são|ativo|ativa|ativar|desativado|pronto|salvar|excluir|abrir|revisar|baixar|voltar|copiar|sair|limpar|todos|todas|nenhum|nenhuma|\w+ando|\w+endo|\w+cao|\w+coes)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var ignore = new System.Text.RegularExpressions.Regex(@"Pedro Queiroz|PQueiroz|pqueiroz|\\|NVIDIA|Intel|AMD|Microsoft Windows|GeForce|Ryzen|Radeon|Click To Do|\bCOM (ports|PORTS)\b|https?://|\.exe|\.lnk");
                var found = new SortedSet<string>();
                void Collect(DependencyObject node)
                {
                    // Textos marcados como dados do sistema (nomes e descrições de programas) não são do app
                    if (node is System.Windows.Controls.TextBlock tb && tb.Tag as string != Translator.SystemDataTag && !string.IsNullOrWhiteSpace(tb.Text) && portuguese.IsMatch(tb.Text) && !ignore.IsMatch(tb.Text)) found.Add(tb.Text.Replace("\n", " ⏎ "));

                    for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Collect(VisualTreeHelper.GetChild(node, i));
                }
                void Snap(string name) { var visual = (FrameworkElement)window.Content; var bmp = new RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32); bmp.Render(visual); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using var fs = File.Create(Path.Combine(root, name + ".png")); png.Save(fs); }
                Wait(4000);
                // O App do teste dispara a inicialização real (idioma salvo + outra janela); desfaz isso
                if (Application.Current != null) { Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown; Application.Current.MainWindow = window; }
                foreach (Window extra in (Application.Current?.Windows.Cast<Window>() ?? Enumerable.Empty<Window>()).Where(w => w != window).ToList()) extra.Close();
                Translator.IsEnglish = true;
                // Tutoriais: cada passo desenhado de verdade (o destaque mede o alvo na tela) e traduzido.
                // Encerra sem chamar EndTutorial, que gravaria o progresso nas preferências deste PC.
                var tutorialLayer = (System.Windows.Controls.Grid)typeof(MainWindow).GetField("TutorialLayer", flags)!.GetValue(window)!;
                void WalkTutorial(string id, string? page, System.Collections.IList steps)
                {
                    if (page != null) { typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { page }); Wait(900); }
                    // O tutorial automático da página pode já ter aberto: recomeça do zero
                    typeof(MainWindow).GetField("_tutorialSteps", flags)!.SetValue(window, null);
                    var visible = (System.Collections.IList)Activator.CreateInstance(steps.GetType())!;
                    foreach (var s in steps)
                        if (page is null || s!.GetType().GetProperty("Target")!.GetValue(s) is Func<FrameworkElement?> t && t() != null) visible.Add(s);
                    typeof(MainWindow).GetMethod("StartTutorial", flags)!.Invoke(window, new object[] { id, visible, 0 });
                    Wait(700);
                    var missingTargets = new List<string>();
                    for (var i = 0; i < visible.Count; i++)
                    {
                        typeof(MainWindow).GetField("_tutorialIndex", flags)!.SetValue(window, i);
                        // O tour de boas-vindas passeia pelas páginas: abre a do passo como o app faz
                        var stepPage = visible[i]!.GetType().GetProperty("Page")!.GetValue(visible[i]) as string;
                        if (stepPage != null && (string?)typeof(MainWindow).GetField("_currentPage", flags)!.GetValue(window) != stepPage)
                        { typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { stepPage }); Wait(900); }
                        var target = ((Func<FrameworkElement?>)visible[i]!.GetType().GetProperty("Target")!.GetValue(visible[i])!)();
                        var title = (string)visible[i]!.GetType().GetProperty("Title")!.GetValue(visible[i])!;
                        if (target is null && i > 0 && i < visible.Count - 1) missingTargets.Add(title);
                        typeof(MainWindow).GetMethod("ShowTutorialStep", flags)!.Invoke(window, new object[] { false });
                        Wait(120); Collect(tutorialLayer);
                        if (page is null && i == 3) Snap("en-tutorial-step");
                    }
                    typeof(MainWindow).GetField("_tutorialSteps", flags)!.SetValue(window, null);
                    tutorialLayer.Visibility = Visibility.Collapsed; tutorialLayer.Children.Clear();
                    Assert(missingTargets.Count == 0, $"Tutorial {id}: todos os passos encontram o elemento destacado" + (missingTargets.Count > 0 ? " (faltando: " + string.Join(", ", missingTargets) + ")" : ""));
                    Console.WriteLine($"PASS Tutorial {id}: {visible.Count} passos desenhados sem erro");
                }
                WalkTutorial("inicio", null, (System.Collections.IList)typeof(MainWindow).GetMethod("WelcomeTour", flags)!.Invoke(window, null)!);
                foreach (var page in new[] { "resources", "gaming", "network", "services", "bios" })
                    if (typeof(MainWindow).GetMethod("PageTutorial", flags)!.Invoke(window, new object[] { page }) is System.Collections.IList pageSteps) WalkTutorial("pagina-" + page, page, pageSteps);
                PrepareBiosAdvisor(window);
                foreach (var page in new[] { "dashboard", "mypc", "optimization", "startup", "drivers", "tools", "gaming", "network", "restore", "resources", "fixes", "services", "apps", "history", "settings", "about", "patchnotes", "bios", "biosadvisor", "smart", "perflab", "profiles", "diagnostics", "health", "devices", "stress", "library", "overlay", "turbo" })
                {
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { page });
                    Wait(page is "dashboard" or "mypc" or "turbo" ? 7000 : page == "startup" ? 8000 : 600);
                    Collect(window); Snap("en-" + page);
                }
                foreach (var tab in Enumerable.Range(0, 6))
                {
                    typeof(MainWindow).GetField("_overlayTab", flags)!.SetValue(window, tab);
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "overlay" });
                    Wait(300); Collect(window); Snap("en-overlay-" + tab);
                }
                // 2.0: análise real da Otimização inteligente (lê o PC, não aplica nada) e as abas do Laboratório de desempenho
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "smart" });
                typeof(MainWindow).GetMethod("RunSmartAnalysisAsync", flags)!.Invoke(window, new object[] { true });
                Wait(25000);
                typeof(MainWindow).GetField("_smartShowAll", flags)!.SetValue(window, true);
                typeof(MainWindow).GetMethod("ShowSmartOptimize", flags)!.Invoke(window, null);
                Wait(800); Collect(window); Snap("en-smart-analysis");
                // Um resultado de captura (FPS real e sem FPS) para o cartão de resultado
                var conditions = new PQueirozOptimizer.Engine.CaptureConditions("CPU", "GPU", "1.0", "Windows 11", 26200, "Equilibrado", "1920x1080", 144, "2.0.0");
                var sampleResult = PQueirozOptimizer.Engine.PerfMetrics.Build(new PQueirozOptimizer.Engine.PerfResult { Label = "Test", Process = "game.exe", Source = "PresentMon", Conditions = conditions },
                    Enumerable.Repeat(8.0, 1200).ToList(), Enumerable.Range(0, 30).Select(i => new PQueirozOptimizer.Engine.PerfSample(i, 120, 8, 40, 95, 60, 70, 1800, 200, 4000, 0)).ToList(), new[] { "Limite de energia (power cap)" });
                foreach (var tab in new[] { "capture", "history", "compare", "lab" })
                {
                    typeof(MainWindow).GetField("_lastPerfResult", flags)!.SetValue(window, tab == "capture" ? sampleResult : null);
                    typeof(MainWindow).GetField("_perfTab", flags)!.SetValue(window, tab);
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "perflab" });
                    Wait(600); Collect(window); Snap("en-perflab-" + tab);
                }
                typeof(MainWindow).GetField("_lastPerfResult", flags)!.SetValue(window, sampleResult with { AverageFps = null, Source = "Só sensores" });
                typeof(MainWindow).GetField("_perfTab", flags)!.SetValue(window, "capture");
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "perflab" });
                Wait(600); Collect(window);
                typeof(MainWindow).GetField("_lastPerfResult", flags)!.SetValue(window, null);
                // Diagnóstico com dados que disparam as regras (texto de cada achado traduzido)
                var heavy = sampleResult with { DurationSeconds = 90, GpuAvg = 98, CpuAvg = 50, LimitedSeconds = 50 };
                var inputs = new PQueirozOptimizer.Engine.DiagnosticInputs
                {
                    LastCapture = heavy, RamTotalGb = 8, SystemDriveFreeGb = 5, SystemDriveTotalGb = 250,
                    MonitorHistory = Enumerable.Range(0, 30).Select(_ => new HardwareSample(30, 94, 7.5, 8, 50, 0, 0, 20)).ToList(),
                    Disks = new[] { new PQueirozOptimizer.Engine.DiskReading("Disk", "HDD", "Warning", true) }, ProblemDevices = new[] { "Device" },
                    GpuDriverDate = DateTime.Now.AddYears(-2), GpuName = "GPU", ProcessCount = 400, StartupItems = 30, PowerPlan = "Economia de energia",
                    TopProcesses = new[] { new PQueirozOptimizer.Engine.ProcessLoad("app", 30) }, CpuPerformanceLimitNow = 20, Uptime = TimeSpan.FromDays(30), PagefileUsedPercent = 80,
                };
                typeof(MainWindow).GetField("_lastDiagnosis", flags)!.SetValue(window, PQueirozOptimizer.Engine.DiagnosticsEngine.Run(inputs));
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "diagnostics" });
                Wait(800); Collect(window); Snap("en-diagnostics-smart");
                typeof(MainWindow).GetField("_lastDiagnosis", flags)!.SetValue(window, PQueirozOptimizer.Engine.DiagnosticsEngine.Run(new PQueirozOptimizer.Engine.DiagnosticInputs { LastCapture = heavy with { GpuAvg = 60, AverageFps = 97 } }));
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "diagnostics" });
                Wait(600); Collect(window);
                typeof(MainWindow).GetField("_lastDiagnosis", flags)!.SetValue(window, null);
                // Editor de perfil
                typeof(MainWindow).GetField("_editingProfile", flags)!.SetValue(window, PQueirozOptimizer.Engine.ProfileTemplates.All().First());
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "profiles" });
                Wait(600); Collect(window); Snap("en-profile-editor");
                typeof(MainWindow).GetField("_editingProfile", flags)!.SetValue(window, null);
                typeof(MainWindow).GetField("_servicesTab", flags)!.SetValue(window, 1);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "services" });
                Wait(800); Collect(window); Snap("en-services-status");
                typeof(MainWindow).GetField("_servicesTab", flags)!.SetValue(window, 0);
                foreach (var tab in new[] { 1, 2, 3 })
                {
                    typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, tab);
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "gaming" });
                    Wait(tab == 3 ? 6000 : 800); Collect(window); Snap($"en-gaming-tab{tab}");
                }
                typeof(MainWindow).GetMethod("ShowIsos", flags)!.Invoke(window, null);
                Wait(600); Collect(window); Snap("en-isos");
                var picker = new PowerModeWindow(log, closeAfterChoice: false) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
                picker.Show(); Wait(800); Collect(picker); picker.Close();
                foreach (var op in new[] { "padrao", "gamer", "debloat", "quickclean" })
                {
                    ((Task)typeof(MainWindow).GetMethod("PrepareOperationAsync", flags)!.Invoke(window, new object[] { op })!).ContinueWith(_ => { });
                    Wait(op == "quickclean" ? 6000 : 600);
                    Collect(window); Snap("en-review-" + op);
                }
                // Execução ao vivo com as falas do script, sem chamá-lo: a de verdade gravava erros no log do usuário
                if (typeof(MainWindow).GetField("_liveSource", flags) is { } liveSource)
                {
                    async Task Simulate(string operation, IReadOnlyList<string>? selected, IProgress<string> output, CancellationToken token)
                    {
                        foreach (var line in new[]
                        {
                            "  Coletando informacoes...", "  Medindo latencia DPC e interrupcoes (5 s)...", "  PROBLEMAS ENCONTRADOS",
                            "[AVISO] 1,2 GB de arquivos temporarios acumulados", "[AVISO] 7 programas iniciando junto com o Windows",
                            "[AVISO] Windows Search ativo (pode consumir recursos em HDs mais lentos)", "[AVISO] Ha uma reinicializacao pendente", "[AVISO] Pouco espaco livre em disco",
                            "[OK] TRIM: Ativo", "[OK] Modo de Jogo: Ativo", "  RECOMENDACOES", "[INFO] Use a Limpeza rapida para liberar 1,2 GB", "[OK] Nenhuma acao recomendada no momento",
                            // O que a execução real sem administrador mostrava
                            "[ERRO] Abra o aplicativo como administrador.", "[ERRO] A execução terminou com falhas (código 1). Consulte o Histórico para alterações parciais.",
                        }) output.Report(line);
                        await Task.Delay(1500, token);
                    }
                    liveSource.SetValue(window, (Func<string, IReadOnlyList<string>?, IProgress<string>, CancellationToken, Task>)Simulate);
                    ((Task)typeof(MainWindow).GetMethod("RunLiveAsync", flags)!.Invoke(window, new object?[] { "analisar", null })!).ContinueWith(_ => { });
                    Wait(900); Collect(window); // em execução
                    Wait(2600); Collect(window); Snap("en-live-analisar"); // resultado
                    liveSource.SetValue(window, null);
                }
                else Console.WriteLine("SKIP en-live-analisar: falta o campo _liveSource em MainWindow.LiveRunView.cs");
                Console.WriteLine($"I18N {found.Count} textos possivelmente em português:");
                foreach (var text in found) Console.WriteLine("  " + text);
                window.Close();
            }

            if (args.Contains("--site-shots"))
            {
                // Fotos para o site (qrztwk.pqueirozdev.com.br): mesmas telas, na proporção 1.6 e em 2x (nítidas). Aparência de
                // fábrica, opaca. Os PNGs saem em 2700x1688 e são reduzidos para 2160x1350 JPG fora daqui (ffmpeg).
                var app = CreateTestApp();
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var window = new MainWindow();
                PQueirozOptimizer.Services.AppearanceService.Apply(PQueirozOptimizer.Services.AppearanceService.Defaults());
                PrepareBiosAdvisor(window);
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                const int W = 1350, H = 844; // 1.5995 ≈ 1.6
                void Pump(Task task)
                {
                    var frame = new DispatcherFrame();
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                    timer.Tick += (_, _) => { if (task.IsCompleted) frame.Continue = false; };
                    timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
                    task.GetAwaiter().GetResult();
                }
                void Shot(string name)
                {
                    var visual = (FrameworkElement)window.Content;
                    visual.Measure(new Size(W, H)); visual.Arrange(new Rect(0, 0, W, H)); visual.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(W * 2, H * 2, 192, 192, PixelFormats.Pbgra32); bitmap.Render(visual);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(root, name + ".png")); png.Save(stream);
                    Console.WriteLine("SHOT " + name);
                }
                void Nav(string page) => typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { page });
                void GamingTab(int tab) { typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, tab); Nav("gaming"); }
                // Visão geral com um minuto de leituras sintéticas (como o usuário vê o monitor ao vivo)
                Pump((Task)typeof(MainWindow).GetMethod("RenderDashboardAsync", flags)!.Invoke(window, null)!);
                // Enche o histórico longo (de onde o gráfico de carga lê) com 5 min de leituras sintéticas
                var monitor = HardwareMonitorService.Shared;
                var longHistory = (System.Collections.Generic.Queue<HardwareSample>)typeof(HardwareMonitorService).GetField("_longHistory", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(monitor)!;
                longHistory.Clear();
                for (var i = 0; i < 300; i++)
                {
                    var t = i / 9.0;
                    var cpu = 26 + 16 * Math.Abs(Math.Sin(t)) + 6 * Math.Sin(t * 2.3);
                    var gpu = 40 + 30 * Math.Abs(Math.Sin(t / 1.7 + 1)) + 5 * Math.Sin(t * 3.1);
                    longHistory.Enqueue(new HardwareSample(cpu, 54, 8.6, 16, gpu, 2_400_000, 310_000, 14 + (i % 5), CpuMhz: 4650, GpuTempC: 56));
                }
                var homeLive = (List<Action<HardwareSample>>)typeof(MainWindow).GetField("_homeLive", flags)!.GetValue(window)!;
                for (var i = 0; i < 60; i++)
                {
                    var wave = Math.Sin(i / 6.0);
                    var sample = new HardwareSample(22 + 9 * wave + (i % 7), 54 + 3 * Math.Sin(i / 11.0), 8.6, 16, 31 + 14 * Math.Sin(i / 4.0), 2_400_000 + 900_000 * Math.Abs(wave), 310_000, 14 + (i % 5), CpuMhz: 4650, GpuTempC: 56);
                    foreach (var update in homeLive.ToList()) update(sample);
                    typeof(MainWindow).GetMethod("UpdateSidebarMeters", flags)!.Invoke(window, new object[] { sample });
                }
                Shot("visao-geral");
                GamingTab(0); Shot("modo-jogo");
                GamingTab(1); Shot("jogos");
                GamingTab(2); Shot("nvidia");
                GamingTab(3); Shot("sistema"); // Plano Qrz e Windows Defender
                typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, 0);
                Nav("network"); Shot("rede");
                Nav("drivers"); Shot("drivers");
                Nav("bios"); Shot("bios");
                Nav("optimization"); Shot("otimizacoes");
                // Páginas novas da 2.4 (leem WMI/log/lojas em segundo plano; espera a leitura)
                Nav("health"); Pump(Task.Delay(6000)); Shot("saude");
                Nav("devices"); Pump(Task.Delay(6000)); Shot("dispositivos");
                Nav("stress"); Pump(Task.Delay(400)); Shot("stress");
                // Tema claro
                PQueirozOptimizer.Services.AppearanceService.Apply(new PQueirozOptimizer.Models.AppearanceSettings { Theme = PQueirozOptimizer.Models.ThemeMode.Light });
                typeof(MainWindow).GetMethod("ApplyTheme", flags)!.Invoke(window, new object[] { false, false });
                Nav("dashboard"); Pump((Task)typeof(MainWindow).GetMethod("RenderDashboardAsync", flags)!.Invoke(window, null)!);
                Shot("visao-geral-claro");
                return 0;
            }
            if (args.Contains("--render"))
            {
                var app = CreateTestApp();
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher)); var window = new MainWindow();
                // A janela aplica a aparência salva deste PC (com translucidez, sem papel de parede atrás a captura sai
                // cinza): as telas partem da aparência de fábrica, opaca, que é a que um usuário novo vê
                PQueirozOptimizer.Services.AppearanceService.Apply(PQueirozOptimizer.Services.AppearanceService.Defaults());
                PrepareBiosAdvisor(window);
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                void Pump(Task task)
                {
                    var frame = new DispatcherFrame();
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                    timer.Tick += (_, _) => { if (task.IsCompleted) frame.Continue = false; };
                    timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
                    task.GetAwaiter().GetResult();
                }
                Pump((Task)typeof(MainWindow).GetMethod("RenderDashboardAsync", flags)!.Invoke(window, null)!);
                Render("dashboard-empty", 1320, 860);
                // O teste não tem monitor ao vivo: um minuto de leituras sintéticas mostra o Início como o usuário o vê
                var homeLive = (List<Action<HardwareSample>>)typeof(MainWindow).GetField("_homeLive", flags)!.GetValue(window)!;
                for (var i = 0; i < 60; i++)
                {
                    var wave = Math.Sin(i / 6.0);
                    var sample = new HardwareSample(22 + 9 * wave + (i % 7), 54 + 3 * Math.Sin(i / 11.0), 8.6, 16, 31 + 14 * Math.Sin(i / 4.0), 2_400_000 + 900_000 * Math.Abs(wave), 310_000, 14 + (i % 5),
                        CpuMhz: 4650, GpuTempC: 56);
                    foreach (var update in homeLive.ToList()) update(sample);
                }
                Render("dashboard-live", 1320, 860);
                void Render(string name, int width, int height)
                {
                    var visual = (FrameworkElement)window.Content;
                    visual.Measure(new Size(width, height)); visual.Arrange(new Rect(0, 0, width, height)); visual.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(root, name + ".png")); png.Save(stream);
                    Console.WriteLine("RENDER " + name);
                }
                // Tela de abertura (montada aqui na thread do teste, sem exibir)
                void RenderSplash(string name)
                {
                    var palette = StartupSplash.CurrentPalette() with { Animations = false };
                    var splash = (Window)typeof(StartupSplash).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { palette, "1.8.1", "Montando a interface..." })!;
                    typeof(StartupSplash).GetMethod("SetRing", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { 0.6 });
                    var content = (FrameworkElement)splash.Content;
                    var host = new System.Windows.Controls.Grid { Width = 540, Height = 360 };
                    splash.Content = null; host.Children.Add(content);
                    host.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "BackgroundBrush");
                    host.Measure(new Size(540, 360)); host.Arrange(new Rect(0, 0, 540, 360)); host.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(540, 360, 96, 96, PixelFormats.Pbgra32); bitmap.Render(host);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(root, name + ".png")); png.Save(stream);
                    Console.WriteLine("RENDER " + name);
                }
                RenderSplash("splash-dark");
                Render("dashboard-dark", 1320, 860);
                // Janela de atualização com uma versão simulada (notas iguais às da release)
                var fakeUpdate = new UpdateInfo(true, "1.8.2", "1.8.3", "https://github.com/PQueirozDev/Optimizer/releases", "https://x/setup.exe", "setup.exe", "https://x/SHA256SUMS.txt",
                    UpdateService.ReleaseNotes("## Novidades\n\n- Corrigido o fechamento do app ao ligar grupos em Serviços.\n- Nova aba Estado dos serviços.\n- 4 temas novos e cores personalizadas.\n\n**Full Changelog**: x"));
                typeof(MainWindow).GetMethod("ShowUpdateDialog", flags)!.Invoke(window, new object[] { fakeUpdate });
                Render("update-dialog-dark", 1320, 860);
                typeof(MainWindow).GetMethod("CloseUpdateDialog", flags)!.Invoke(window, null);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "optimization" });
                Render("optimizations-dark", 1060, 700);
                Pump((Task)typeof(MainWindow).GetMethod("PrepareOperationAsync", flags)!.Invoke(window, new object[] { "gamer" })!);
                Render("review-dark", 1060, 700);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "history" });
                Render("history-dark", 1320, 860);
                foreach (var page in new[] { "mypc", "smart", "perflab", "profiles", "diagnostics", "drivers", "startup", "tools", "gaming", "network", "restore", "resources", "fixes", "services", "apps", "settings", "about", "patchnotes", "bios", "biosadvisor" })
                {
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { page });
                    Render(page + "-dark", 1320, 860);
                }
                // Páginas de hardware: leem WMI, log e lojas em segundo plano; espera a leitura terminar antes da captura
                foreach (var page in new[] { "health", "devices", "stress", "library", "overlay", "turbo" })
                {
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { page });
                    Pump(Task.Delay(page is "health" or "devices" or "library" or "turbo" ? 6000 : 400));
                    Render(page + "-dark", 1320, page == "turbo" ? 2400 : 860);
                }
                foreach (var tab in Enumerable.Range(0, 6))
                {
                    typeof(MainWindow).GetField("_overlayTab", flags)!.SetValue(window, tab);
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "overlay" });
                    Pump(Task.Delay(300));
                    Render($"overlay-{tab}-dark", 1320, tab is 1 or 2 ? 1900 : 1300);
                }
                // Cartão do Turbo ligado, com uma sessão de exemplo
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "turbo" });
                Pump(Task.Delay(400));
                ((System.Windows.Controls.Panel)window.FindName("ContentHost")).Children.Clear();
                ((System.Windows.Controls.Panel)window.FindName("ContentHost")).Children.Add((UIElement)typeof(MainWindow).GetMethod("TurboActiveCard", flags)!.Invoke(window, new object[] { V4SystemTests.SampleJournal() })!);
                Render("turbo-exemplo-ligado-dark", 1320, 860);
                typeof(MainWindow).GetField("_servicesTab", flags)!.SetValue(window, 1);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "services" });
                Render("services-status-dark", 1320, 860);
                typeof(MainWindow).GetField("_servicesTab", flags)!.SetValue(window, 0);
                foreach (var tab in new[] { 1, 2, 3 })
                {
                    typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, tab);
                    typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "gaming" });
                    Render($"gaming-tab{tab}-dark", 1320, 860);
                }
                typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, 1);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "gaming" });
                Render("gaming-games-tall", 1320, 2000);
                // Perfil NVIDIA inteiro, com a seção "Só para um jogo" no fim
                typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, 2);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "gaming" });
                Render("gaming-nvidia-tall", 1320, 1500);
                typeof(MainWindow).GetField("_gamingTab", flags)!.SetValue(window, 0);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "settings" });
                Render("settings-tall", 1320, 4000);
                // Início inteiro, com a linha Este PC / Otimizações no fim
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "dashboard" });
                Pump((Task)typeof(MainWindow).GetMethod("RenderDashboardAsync", flags)!.Invoke(window, null)!);
                Pump(Task.Delay(1500)); // a linha Este PC / Otimizações lê discos e histórico em segundo plano
                Render("dashboard-tall", 1320, 1500);
                // BIOS Advisor inteiro e o guia "Ver como configurar" (perfil fixo de teste)
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "biosadvisor" });
                Render("biosadvisor-tall", 1320, 4600);
                var advisorReport = typeof(MainWindow).GetField("_advisorReport", flags)!.GetValue(window)!;
                var memProfile = ((PQueirozOptimizer.BiosAdvisor.AdvisorReport)advisorReport).Recommendations.First(r => r.Id == "mem-profile");
                typeof(MainWindow).GetMethod("ShowAdvisorGuide", flags)!.Invoke(window, new object[] { advisorReport, memProfile, false });
                Render("biosadvisor-guide", 1320, 860);
                typeof(MainWindow).GetMethod("CloseAdvisorGuide", flags)!.Invoke(window, null);
                // Efeitos visuais (fim de Personalizar Windows)
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "customize" });
                Render("customize-tall", 1320, 3600);
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "isos" });
                Render("isos-dark", 1320, 860);
                // ---- Busca, alertas, avisos, menus e tutorial: nenhum popup é aberto. O conteúdo é desenhado à parte e
                // colado sobre a tela; a posição repete a do XAML e é calculada aqui, não pelo WPF
                object? Private(string method, params object?[] arguments) => typeof(MainWindow).GetMethod(method, flags)!.Invoke(window, arguments);
                void SetPrivate(string field, object? value) => typeof(MainWindow).GetField(field, flags)!.SetValue(window, value);
                T Named<T>(string name) where T : class => (T)window.FindName(name);
                void Arrange(int width, int height)
                {
                    var visual = (FrameworkElement)window.Content;
                    visual.Measure(new Size(width, height)); visual.Arrange(new Rect(0, 0, width, height)); visual.UpdateLayout();
                }
                void RenderPopup(string name, int width, int height, string popupName, FrameworkElement anchor)
                {
                    Arrange(width, height);
                    var visual = (FrameworkElement)window.Content;
                    var popup = Named<System.Windows.Controls.Primitives.Popup>(popupName);
                    var child = (FrameworkElement)popup.Child;
                    child.Measure(new Size(double.IsNaN(popup.Width) ? double.PositiveInfinity : popup.Width, double.PositiveInfinity));
                    var size = new Size(double.IsNaN(popup.Width) ? child.DesiredSize.Width : popup.Width, child.DesiredSize.Height);
                    child.Arrange(new Rect(size)); child.UpdateLayout();
                    var panel = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32); panel.Render(child);
                    var at = anchor.TransformToAncestor(visual).TransformBounds(new Rect(anchor.RenderSize));
                    var (x, y) = popup.Placement switch
                    {
                        System.Windows.Controls.Primitives.PlacementMode.Right => (at.Right, at.Top),
                        System.Windows.Controls.Primitives.PlacementMode.Top => (at.Left, at.Top - size.Height),
                        _ => (at.Left, at.Bottom),
                    };
                    x = Math.Clamp(Math.Round(x + popup.HorizontalOffset), 0, Math.Max(0, width - size.Width));
                    y = Math.Clamp(Math.Round(y + popup.VerticalOffset), 0, Math.Max(0, height - size.Height));
                    var layer = new DrawingVisual();
                    using (var dc = layer.RenderOpen()) dc.DrawImage(panel, new Rect(x, y, panel.PixelWidth, panel.PixelHeight));
                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual); bitmap.Render(layer);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(root, name + ".png")); png.Save(stream);
                    Console.WriteLine("RENDER " + name);
                }
                // Sem animações, para a captura não pegar um aviso no meio da entrada (só na memória)
                PQueirozOptimizer.Services.AppearanceService.Apply(new PQueirozOptimizer.Models.AppearanceSettings { Animations = false });
                Private("NavigateTo", "dashboard");
                Pump((Task)Private("RenderDashboardAsync")!);
                var search = Named<System.Windows.Controls.TextBox>("SearchBox");
                foreach (var (name, query) in new[] { ("search-results-dark", "jogo"), ("search-empty-dark", "zzqx") })
                {
                    search.Text = query; // TextChanged monta a lista; sem foco, o popup continua fechado
                    RenderPopup(name, 1320, 860, "SearchPopup", Named<FrameworkElement>("SearchBorder"));
                }
                search.Text = "";
                Private("ShowAlertRows", new object?[] { new[]
                {
                    (FrameworkElement)Private("AlertRow", Glyphs.Error, "Restauração do Modo Jogo pendente", "Danger", "gaming")!,
                    (FrameworkElement)Private("AlertRow", Glyphs.Warning, "Pouco espaço livre no disco (8%)", "Warning", "tools")!,
                    (FrameworkElement)Private("AlertRow", Glyphs.Info, "Atualização disponível: 9.9.9", "Info", "updates")!,
                } });
                RenderPopup("alerts-dark", 1320, 860, "AlertsPopup", Named<FrameworkElement>("AlertsButton"));
                Private("ShowAlertRows", new object?[] { new[] { (FrameworkElement)Private("AlertRow", Glyphs.CheckCircle, "Nenhum alerta. Tudo certo por aqui.", "Success", null)! } });
                RenderPopup("alerts-empty-dark", 1320, 860, "AlertsPopup", Named<FrameworkElement>("AlertsButton"));
                Private("FillAvatarMenu");
                RenderPopup("app-menu-dark", 1320, 860, "AvatarPopup", Named<FrameworkElement>("AvatarButton"));
                // Avisos: "Info" no lugar de "Success", que a configuração do usuário pode ter desligado
                var toasts = Named<System.Windows.Controls.StackPanel>("ToastHost");
                toasts.Children.Clear();
                Private("ShowActionToast", "Taxa de atualização ajustada", "O monitor agora roda a 144 Hz.", "Info", null, null);
                Private("ShowActionToast", "Alguns ajustes não voltaram", "O Windows recusou a gravação de um valor do registro.", "Warning", "Ver no Histórico", new Action(() => { }));
                Render("toasts-dark", 1320, 860);
                toasts.Children.Clear();
                // Trilho só de ícones: a largura decide, então a tela é medida antes de procurar o botão
                Arrange(760, 620);
                Private("FillRailFlyout", "optimize", "Otimizar");
                RenderPopup("rail-menu-760", 760, 620, "RailFlyout", ((Dictionary<string, System.Windows.Controls.Button>)typeof(MainWindow).GetField("_topTabButtons", flags)!.GetValue(window)!)["optimize"]);
                // Tutorial: sem janela visível nenhum alvo conta como na tela, então o balão sai no centro e sem o contorno.
                // Encerrado à mão: EndTutorial gravaria nas preferências deste PC
                var tutorial = Named<System.Windows.Controls.Grid>("TutorialLayer");
                tutorial.Visibility = Visibility.Visible;
                Arrange(1320, 860);
                SetPrivate("_tutorialSteps", Private("WelcomeTour")); SetPrivate("_tutorialIndex", 2);
                Private("ShowTutorialStep", false);
                Render("tutorial-dark", 1320, 860);
                SetPrivate("_tutorialSteps", null); SetPrivate("_tutorialIndex", 0);
                tutorial.Children.Clear(); tutorial.Visibility = Visibility.Collapsed;
                // ---- Páginas já carregadas
                async Task Until(Func<bool> ready, int limitMs) { for (var waited = 0; waited < limitMs && !ready(); waited += 100) await Task.Delay(100); }
                object? Field(string field) => typeof(MainWindow).GetField(field, flags)!.GetValue(window);
                foreach (var (tab, name) in new[] { (1, "appearance"), (2, "home"), (3, "modes"), (4, "updates") })
                {
                    SetPrivate("_settingsTab", tab);
                    Private("NavigateTo", "settings");
                    Render($"settings-{name}-dark", 1320, 1400);
                }
                SetPrivate("_settingsTab", 0);
                // Meu PC: leitura real, só consulta (o nome deste PC aparece na captura)
                SetPrivate("_myPcData", null); // a captura "mypc-dark" já pode ter lido: espera a página desta vez
                Private("NavigateTo", "mypc");
                Pump(Until(() => Field("_myPcData") != null, 30000));
                Pump(Task.Delay(2500)); // os indicadores chegam depois da ficha
                var live = new HardwareSample(23, 54, 8.6, 16, 31, 2_400_000, 310_000, 14, CpuMhz: 4650, GpuTempC: 56);
                foreach (var update in ((List<Action<HardwareSample>>)Field("_homeLive")!).ToList()) update(live);
                Render("mypc-loaded-dark", 1320, 1700);
                // Inicialização: itens de exemplo. Espera a leitura aberta pela captura anterior, que os substituiria ao terminar
                Pump(Until(() => !(bool)Field("_autorunsLoading")!, 90000));
                AutorunEntry Autorun(AutorunCategory category, string name, string location, string company, string path, bool enabled = true, SignatureStatus signature = SignatureStatus.Verified, bool exists = true, string detail = "") =>
                    new() { Category = category, Name = name, Location = location, Key = name, Company = company, Signer = signature == SignatureStatus.Verified ? company : "", ImagePath = path, Command = path, Enabled = enabled, Signature = signature, FileExists = exists, Detail = detail };
                const string runKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
                SetPrivate("_autoruns", new List<AutorunEntry>
                {
                    Autorun(AutorunCategory.Logon, "Exemplo Chat", runKey, "Exemplo Ltda.", @"C:\Program Files\Exemplo Chat\chat.exe"),
                    Autorun(AutorunCategory.Logon, "Exemplo Launcher", runKey, "Exemplo Games", @"C:\Program Files (x86)\Exemplo Games\launcher.exe", enabled: false),
                    Autorun(AutorunCategory.Logon, "Utilitário antigo", runKey, "", @"C:\Ferramentas\antigo\utilitario.exe", signature: SignatureStatus.NotSigned),
                    Autorun(AutorunCategory.Tasks, "Atualizador de exemplo", @"\Exemplo", "Exemplo Ltda.", @"C:\Program Files\Exemplo\updater.exe"),
                    Autorun(AutorunCategory.Tasks, "Tarefa sem arquivo", @"\Exemplo", "", @"C:\Program Files\Removido\tarefa.exe", signature: SignatureStatus.NotApplicable, exists: false),
                    Autorun(AutorunCategory.Services, "Serviço de exemplo", @"HKLM\System\CurrentControlSet\Services", "Exemplo Hardware", @"C:\Program Files\Exemplo Hardware\service.exe"),
                });
                Private("NavigateTo", "startup");
                Render("startup-loaded-dark", 1320, 1200);
                SetPrivate("_autoruns", null);
                // Execução ao vivo com saída inventada: o script nunca é chamado. Depende do campo _liveSource em RunLiveAsync
                if (typeof(MainWindow).GetField("_liveSource", flags) is { } liveSource)
                {
                    var steps = ((PowerShellBridge)Field("_powershell")!).GetSteps("padrao").Select(s => s.Name).Take(9).ToList();
                    var rest = new TaskCompletionSource();
                    async Task Simulate(string operation, IReadOnlyList<string>? selected, IProgress<string> output, CancellationToken token)
                    {
                        void Plan(string activity, IEnumerable<string> names) => output.Report("[PLANO] " + JsonSerializer.Serialize(new { Atividade = activity, Etapas = names.ToArray() }));
                        Plan("Ponto de restauracao", new[] { "Criar ponto de restauracao" });
                        output.Report("[ETAPA] Criar ponto de restauracao"); output.Report("[OK] Criar ponto de restauracao");
                        Plan("Otimizacao Padrao", steps);
                        for (var i = 0; i < steps.Count; i++)
                        {
                            output.Report("[ETAPA] " + steps[i]);
                            if (i == 4) await rest.Task; // a primeira captura é feita aqui
                            output.Report(i == 2 ? $"[FALHA] {steps[i]}: Acesso negado." : "[OK] " + steps[i]);
                        }
                        await Task.Delay(300); // as linhas chegam à tela antes do fim
                    }
                    liveSource.SetValue(window, (Func<string, IReadOnlyList<string>?, IProgress<string>, CancellationToken, Task>)Simulate);
                    Private("NavigateTo", "optimization");
                    var run = (Task)Private("RunLiveAsync", "padrao", null)!;
                    Pump(Task.Delay(800));
                    Render("live-running-dark", 1320, 1100);
                    rest.SetResult();
                    Pump(run);
                    toasts.Children.Clear();
                    Render("live-failed-dark", 1320, 1300);
                    liveSource.SetValue(window, null);
                }
                else Console.WriteLine("SKIP live-running-dark, live-failed-dark: falta o campo _liveSource em MainWindow.LiveRunView.cs");
                // DiskLens e Modo de energia: só o conteúdo, sem Show(). Arquivos de exemplo, que não existem no disco
                void RenderWindow(string name, Window source, int width, int height, bool fit = false)
                {
                    var content = (FrameworkElement)source.Content;
                    if (fit) { content.Measure(new Size(width, double.PositiveInfinity)); height = (int)Math.Ceiling(content.DesiredSize.Height); }
                    for (var pass = 0; pass < 2; pass++) // as colunas das tabelas se ajustam depois da primeira medida
                    {
                        content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout();
                        Pump(Task.Delay(200));
                    }
                    var back = new DrawingVisual();
                    using (var dc = back.RenderOpen()) dc.DrawRectangle(source.Background, null, new Rect(0, 0, width, height));
                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(back); bitmap.Render(content);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(root, name + ".png")); png.Save(stream);
                    Console.WriteLine("RENDER " + name);
                }
                var windowLog = new ActivityLog(Path.Combine(root, "render.log"));
                var lens = new DiskLensWindow(windowLog);
                RenderWindow("disklens-start-dark", lens, 1104, 780);
                const long gb = 1024L * 1024 * 1024;
                var top = new DiskLensFolder(@"C:\Exemplo");
                foreach (var (folder, files) in new (string, (string Name, double Gb)[])[]
                {
                    ("Jogos", new[] { ("mapas.pak", 42.0), ("texturas.pak", 31.5), ("audio.pak", 9.2) }),
                    ("Vídeos", new[] { ("gravacao-01.mp4", 18.4), ("gravacao-02.mp4", 12.1) }),
                    ("Downloads", new[] { ("instalador.iso", 6.3), ("instalador (1).iso", 6.3), ("arquivo.zip", 2.2) }),
                    ("Documentos", new[] { ("backup.zip", 1.4) }),
                })
                {
                    var child = new DiskLensFolder(top.Path + "\\" + folder);
                    child.Files.AddRange(files.Select(f => new DiskLensFile(child.Path + "\\" + f.Name, (long)(f.Gb * gb), new DateTime(2026, 5, 10, 12, 0, 0, DateTimeKind.Utc))));
                    child.Size = child.Files.Sum(f => f.Size); top.Size += child.Size; top.Folders.Add(child);
                }
                var allFiles = top.Folders.SelectMany(f => f.Files).ToList();
                lens.LoadScan(new DiskLensScan(top, allFiles, new[] { top }.Concat(top.Folders).ToList(), 3));
                var lensTabs = (System.Windows.Controls.TabControl)lens.FindName("Tabs");
                lensTabs.SelectedIndex = 0; RenderWindow("disklens-map-dark", lens, 1104, 780);
                lensTabs.SelectedIndex = 2; RenderWindow("disklens-files-dark", lens, 1104, 780);
                lens.ShowDuplicates(new[] { new DiskLensDuplicates("exemplo", allFiles.Where(f => f.Name.StartsWith("instalador", StringComparison.Ordinal)).ToList()) });
                lensTabs.SelectedIndex = 3; RenderWindow("disklens-duplicates-dark", lens, 1104, 780);
                // Modo de energia: Render só consulta os planos; normalmente é chamado no Loaded
                var power = new PowerModeWindow(windowLog, closeAfterChoice: false);
                typeof(PowerModeWindow).GetMethod("Render", flags | BindingFlags.DeclaredOnly, Type.EmptyTypes)!.Invoke(power, null);
                RenderWindow("powermode-dark", power, 424, 0, fit: true);
                PQueirozOptimizer.Services.AppearanceService.Apply(PQueirozOptimizer.Services.AppearanceService.Defaults());
                // Variações de aparência em resoluções menores (aplicadas só na memória, sem salvar)
                void Variant(string name, PQueirozOptimizer.Models.AppearanceSettings look, int width, int height, params string[] pages)
                {
                    PQueirozOptimizer.Services.AppearanceService.Apply(look);
                    foreach (var page in pages)
                    {
                        typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { page });
                        if (page == "dashboard") Pump((Task)typeof(MainWindow).GetMethod("RenderDashboardAsync", flags)!.Invoke(window, null)!);
                        Render($"{page}-{name}", width, height);
                    }
                }
                Variant("oled-1366", new() { Theme = PQueirozOptimizer.Models.ThemeMode.Oled, Accent = PQueirozOptimizer.Models.AccentIntensity.Vibrant, Density = PQueirozOptimizer.Models.Density.Compact, CardSize = PQueirozOptimizer.Models.CardSize.Compact }, 1366, 728, "dashboard", "settings", "resources", "services");
                Variant("comfort-1600", new() { Accent = PQueirozOptimizer.Models.AccentIntensity.Soft, Density = PQueirozOptimizer.Models.Density.Comfortable, CardSize = PQueirozOptimizer.Models.CardSize.Large }, 1600, 860, "dashboard", "fixes");
                Variant("ocean-orange", new() { Theme = PQueirozOptimizer.Models.ThemeMode.Ocean, AccentColor = "#F97316", SecondaryColor = "#FACC15" }, 1320, 860, "settings", "dashboard");
                Variant("graphite-green", new() { Theme = PQueirozOptimizer.Models.ThemeMode.Graphite, AccentColor = "#10B981" }, 1320, 860, "dashboard");
                Variant("light-blue", new() { Theme = PQueirozOptimizer.Models.ThemeMode.Light, AccentColor = "#3B82F6" }, 1320, 860, "dashboard");
                // Trilho compacto nas larguras pequenas (a mínima da janela é 760) e as páginas densas no tema claro
                Variant("760", new(), 760, 620, "dashboard", "gaming", "network", "settings");
                Variant("claro", new() { Theme = PQueirozOptimizer.Models.ThemeMode.Light }, 1320, 860, "gaming", "services", "history", "network", "settings");
                Variant("forest", new() { Theme = PQueirozOptimizer.Models.ThemeMode.Forest }, 1320, 860, "dashboard");
                PQueirozOptimizer.Services.AppearanceService.Apply(PQueirozOptimizer.Services.AppearanceService.Defaults());
                typeof(MainWindow).GetMethod("ApplyTheme", flags)!.Invoke(window, new object[] { false, false });
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "dashboard" });
                Pump((Task)typeof(MainWindow).GetMethod("RenderDashboardAsync", flags)!.Invoke(window, null)!);
                Render("dashboard-light", 1320, 860);
                RenderSplash("splash-light");
                typeof(MainWindow).GetMethod("NavigateTo", flags)!.Invoke(window, new object[] { "optimization" });
                Render("optimizations-light", 1320, 860);
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}

