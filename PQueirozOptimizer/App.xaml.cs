using System.Runtime.InteropServices;
using System.Windows;

namespace PQueirozOptimizer;

public partial class App : Application
{
    /// <summary>Log único do processo: a janela principal mostra também os erros registrados aqui.</summary>
    public Services.ActivityLog Log { get; } = new();
    private bool _showingError;
    [DllImport("shell32.dll", SetLastError = true)]
    private static extern void SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);

    // Mantido vivo enquanto o app roda; o Windows libera o mutex quando o processo termina
    private static Mutex? _instanceMutex;

    /// <summary>
    /// Garante uma única janela do Qrztweaks. Se já houver uma aberta, ela vem para frente.
    /// Quando a outra instância ainda está fechando (ex.: reinício após atualização), espera ela sair.
    /// </summary>
    private static bool AcquireSingleInstance()
    {
        _instanceMutex = new Mutex(true, @"Local\PedroQueiroz.Optimizer.SingleInstance", out var created);
        if (created) return true;
        if (BringExistingToFront()) return false;
        try { return _instanceMutex.WaitOne(TimeSpan.FromSeconds(10)); }
        catch (AbandonedMutexException) { return true; }
    }

    private static bool BringExistingToFront()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        foreach (var name in new[] { current.ProcessName, "Qrztweaks", "PQueirozOptimizer" }.Distinct(StringComparer.OrdinalIgnoreCase))
        foreach (var other in System.Diagnostics.Process.GetProcessesByName(name))
        {
            using (other)
            {
                if (other.Id == current.Id || other.HasExited || other.MainWindowHandle == IntPtr.Zero) continue;
                if (IsIconic(other.MainWindowHandle)) ShowWindow(other.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(other.MainWindowHandle);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Um erro inesperado em um botão não deve fechar o aplicativo nem apagar o que está na tela:
    /// ele é registrado na atividade e o usuário recebe um aviso.
    /// </summary>
    private void RegisterErrorHandlers()
    {
        static string Describe(Exception ex) => $"{ex.GetType().Name}: {ex.Message} | {ex.StackTrace?.Replace(Environment.NewLine, " ")}";
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Write("ERROR", "Erro inesperado: " + Describe(args.Exception));
            args.Handled = true;
            if (_showingError) return;
            _showingError = true;
            try
            {
                MessageBox.Show(Services.Translator.Tr("Ocorreu um erro inesperado, mas o aplicativo continua aberto. Os detalhes foram salvos no Histórico.") + "\n\n" + args.Exception.Message,
                    "Qrztweaks", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { _showingError = false; }
        };
        TaskScheduler.UnobservedTaskException += (_, args) => { Log.Write("ERROR", "Erro em segundo plano: " + Describe(args.Exception.GetBaseException())); args.SetObserved(); };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => { if (args.ExceptionObject is Exception ex) Log.Write("ERROR", "Erro fatal: " + Describe(ex)); };
    }

    private static bool IsElevated()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    /// <summary>Abre outra cópia como administrador. False se o UAC foi recusado (o app segue aberto sem elevação).</summary>
    private bool RelaunchElevated(string[] args)
    {
        try
        {
            // Sem isso, a cópia nova herdaria o "rodar como quem chamou" e abriria sem elevação de novo
            Environment.SetEnvironmentVariable("__COMPAT_LAYER", null);
            var exe = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" };
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            System.Diagnostics.Process.Start(psi);
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Write("WARN", "O app abriu sem permissão de administrador e o pedido de elevação foi recusado: otimizações, serviços e atualizações podem ser bloqueados pelo Windows. (" + ex.Message + ")");
            return false;
        }
    }

    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        Services.StartupProfiler.Mark("app-startup");
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        RegisterErrorHandlers();
        var quickClean = e.Args.Contains("--quick-clean", StringComparer.OrdinalIgnoreCase);
        var notebookEnergy = e.Args.Contains("--notebook-energy", StringComparer.OrdinalIgnoreCase);
        var powerMode = notebookEnergy || e.Args.Contains("--power-mode", StringComparer.OrdinalIgnoreCase);
        // O app pede administrador no manifesto, mas um atalho com modo de compatibilidade (ou outro programa)
        // pode abri-lo sem: aí o Windows bloqueia otimizações, serviços e a atualização. Reabre pedindo o UAC.
        if (!powerMode && !Services.StartupProfiler.Enabled && !IsElevated() && RelaunchElevated(e.Args))
        {
            Shutdown();
            return;
        }
        // Os atalhos de Limpeza Rápida e de modo de energia rodam à parte e podem ser usados com o app aberto
        if (!quickClean && !powerMode && !AcquireSingleInstance())
        {
            Shutdown();
            return;
        }
        // O atalho de modo de energia abre sem elevação (__COMPAT_LAYER=RunAsInvoker); nada aberto daqui deve herdar isso
        if (powerMode) Environment.SetEnvironmentVariable("__COMPAT_LAYER", null);
        try
        {
            SetCurrentProcessExplicitAppUserModelID("PedroQueiroz.Optimizer.App.v1");
        }
        catch { }

        // Tradução e tema valem para todas as janelas
        Services.Translator.Attach();
        try
        {
            var config = new Services.ConfigService().Config;
            Services.Translator.Language = Services.LocalizationService.Normalize(config.Language);
            // Aparência aplicada antes de qualquer janela abrir: sem "piscar" o tema padrão
            Services.AppearanceService.Apply(Services.ConfigService.EffectiveAppearance(config));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        Services.StartupProfiler.Mark("config");
        // A tela de abertura só aparece na abertura normal (os atalhos abrem janelas pequenas e rápidas)
        var showSplash = !quickClean && !powerMode;
        if (showSplash)
        {
            StartupSplash.Show(StartupSplash.CurrentPalette(), System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "", Services.Translator.Tr("Carregando preferências..."));
            StartupSplash.Report(Services.Translator.Tr("Carregando preferências..."), 0.3);
        }

        if (notebookEnergy)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                NotebookEnergy.NotebookEnergyHost.Run(
                    e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase),
                    Services.NotebookEnergyService.StartupCommand());
            }
            catch (Exception ex)
            {
                Log.Write("ERROR", "Modo de energia para notebooks: " + ex.Message);
                MessageBox.Show(ex.Message, "Modo de energia", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Shutdown();
            return;
        }
        if (powerMode)
        {
            var picker = new PowerModeWindow(Log, closeAfterChoice: true);
            MainWindow = picker;
            picker.Closed += (_, _) => Shutdown();
            picker.Show();
            return;
        }

        if (quickClean)
        {
            var service = new Services.QuickCleanService(Log);
            var status = new System.Windows.Controls.TextBlock { Text = "Removendo arquivos temporários...", Margin = new Thickness(0, 18, 0, 8) };
            var window = new Window { Title = "Limpeza Rápida", Width = 410, Height = 190, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, Content = new System.Windows.Controls.StackPanel { Margin = new Thickness(28), Children = { new System.Windows.Controls.TextBlock { Text = "🧹  Limpeza Rápida", FontSize = 24, FontWeight = FontWeights.SemiBold }, status } } };
            window.SetResourceReference(Window.BackgroundProperty, "BackgroundBrush");
            MainWindow = window; window.Show();
            var result = await service.RunAsync(new Progress<string>(value => status.Text = value));
            status.Text = $"Limpeza concluída. {result.BytesFreed / 1024d / 1024d:N1} MB liberados";
            window.Hide();
            await Services.QuickCleanNotification.ShowAsync(result);
            Shutdown(); return;
        }
        if (showSplash) StartupSplash.Report(Services.Translator.Tr("Montando a interface..."), 0.6);
        MainWindow = new MainWindow();
        Services.StartupProfiler.Mark("window-created");
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow.Show();
        if (Services.StartupProfiler.Enabled) return; // a medição de abertura não liga nada
        _ = Services.TurboSession.RecoverAsync(Log);
        OverlayController.Attach();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        OverlayController.Shutdown();
        Services.TurboSession.Shutdown();
        base.OnExit(e);
    }
}
