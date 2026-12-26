using Microsoft.Win32;

namespace PQueirozOptimizer.Services;

/// <summary>
/// Leitura única da gravação em segundo plano ("Gravar o que aconteceu"), para a Otimização inteligente e o raio-x do
/// Turbo dizerem a mesma coisa. Num Windows padrão os valores não existem e ela está desligada.
/// </summary>
public static class BackgroundCapture
{
    private const string GameDvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";

    /// <summary>Ligada só com HistoricalCaptureEnabled = 1 e a captura não desligada pelo usuário nem por política.</summary>
    public static bool IsOn(Func<RegistryHive, string, string, int?> dword) =>
        dword(RegistryHive.CurrentUser, GameDvr, "HistoricalCaptureEnabled") == 1
        && dword(RegistryHive.CurrentUser, GameDvr, "AppCaptureEnabled") != 0
        && dword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR") != 0;
}
