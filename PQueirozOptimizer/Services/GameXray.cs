using Microsoft.Win32;

namespace PQueirozOptimizer.Services;

/// <summary>O que o Raio-X leu do PC. Null = não foi possível ler (a verificação é omitida, não adivinhada).</summary>
public sealed record XrayFacts(DisplayRefresh? Display, bool? GameMode, bool? BackgroundRecording, bool OnBattery, bool PowerSaverPlan, double? FreeRamGb, double? TotalRamGb, bool EcoDisabled, bool? WindowedOptimizations, bool? MemoryIntegrity);

public enum XrayTone { Good, Attention, Info }

/// <param name="Link">Página do Windows que resolve, ou null.</param>
public sealed record XrayFinding(string Id, XrayTone Tone, string Title, string Detail, string? Link);

/// <summary>
/// Raio-X do jogo: o que neste PC costuma limitar a partida mais do que qualquer ajuste de registro. Só leitura; cada
/// achado aponta para a tela do Windows que resolve.
/// </summary>
public static class GameXray
{
    private static readonly Guid PowerSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");

    public static IReadOnlyList<XrayFinding> Evaluate(XrayFacts f)
    {
        var list = new List<XrayFinding>();
        void Add(string id, XrayTone tone, string title, string detail, string? link = null) => list.Add(new(id, tone, title, detail, link));

        if (f.Display is { } d)
        {
            if (d.BelowMax) Add("hz", XrayTone.Attention, $"Monitor a {d.CurrentHz} Hz, mas aceita {d.MaxHz} Hz", "É a mudança mais visível que existe aqui: escolha a taxa maior nas configurações de vídeo.", "ms-settings:display-advanced");
            else Add("hz", XrayTone.Good, $"Monitor na taxa máxima ({d.CurrentHz} Hz)", "");
        }
        if (f.OnBattery) Add("battery", XrayTone.Attention, "Notebook na bateria", "Na bateria, CPU e GPU limitam a potência. Ligue na tomada para jogar.");
        if (f.PowerSaverPlan) Add("plan", XrayTone.Attention, "Plano Economia de energia ativo", "Ele segura a frequência do processador. Use Equilibrado ou um plano de desempenho.", "ms-settings:powersleep");
        if (f is { FreeRamGb: { } free, TotalRamGb: { } total })
        {
            if (free < 3 || free / total < 0.15) Add("ram", XrayTone.Attention, $"Pouca memória livre: {free:0.0} de {total:0} GB", "Jogos atuais usam de 8 a 12 GB. Sem espaço, o Windows usa o disco e o jogo engasga. Feche programas na lista acima.");
            else Add("ram", XrayTone.Good, $"Memória livre: {free:0.0} de {total:0} GB", "");
        }
        if (f.BackgroundRecording is { } dvr)
        {
            if (dvr) Add("dvr", XrayTone.Attention, "Gravação em segundo plano ligada", "O Windows grava o jogo o tempo todo, usando o codificador da placa de vídeo. Desligue se não usa.", "ms-settings:gaming-gamedvr");
            else Add("dvr", XrayTone.Good, "Gravação em segundo plano desligada", "");
        }
        if (f.GameMode is { } mode)
        {
            if (!mode) Add("gamemode", XrayTone.Attention, "Modo de Jogo do Windows desligado", "Ele segura o Windows Update e dá preferência ao jogo.", "ms-settings:gaming-gamemode");
            else Add("gamemode", XrayTone.Good, "Modo de Jogo do Windows ligado", "");
        }
        if (f.WindowedOptimizations == false) Add("windowed", XrayTone.Info, "Otimizações para jogos em janela desligadas", "Reduzem a latência de jogos DirectX 10 e 11 em janela ou sem bordas.", "ms-settings:display-advancedgraphics");
        if (f.EcoDisabled) Add("eco", XrayTone.Info, "Power Throttling desligado no Windows", "Assim o Windows ignora o modo de economia que o Turbo pede para os programas. A prioridade menor continua valendo.");
        if (f.MemoryIntegrity == true) Add("hvci", XrayTone.Info, "Integridade de memória ligada", "Protege o Windows contra drivers maliciosos e custa alguns pontos percentuais em certos jogos. Recomendamos deixar ligada; alguns anti-cheats exigem.");
        return list.OrderBy(x => x.Tone switch { XrayTone.Attention => 0, XrayTone.Info => 1, _ => 2 }).ToList();
    }

    public static XrayFacts Read(TurboMeasure? measure, bool ecoDisabled)
    {
        var source = PowerModeService.GetSource();
        return new XrayFacts(DisplayService.Primary(),
            User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled") is not 0,
            BackgroundCapture.IsOn((hive, path, name) => hive == RegistryHive.LocalMachine ? Machine(path, name) : User(path, name)),
            source.HasBattery && !source.PluggedIn, PowerModeService.GetActivePlan() == PowerSaver,
            measure is null ? null : measure.RamTotalGb - measure.RamUsedGb, measure?.RamTotalGb, ecoDisabled,
            SystemConditions.WindowsBuild < 22000 ? null : (UserText(@"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings") ?? "").Contains("SwapEffectUpgradeEnable=1", StringComparison.OrdinalIgnoreCase),
            Machine(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") is { } hvci ? hvci == 1 : null);
    }

    private static int? User(string path, string name) { using var key = Registry.CurrentUser.OpenSubKey(path); return key?.GetValue(name) as int?; }
    private static string? UserText(string path, string name) { using var key = Registry.CurrentUser.OpenSubKey(path); return key?.GetValue(name) as string; }
    private static int? Machine(string path, string name) { using var key = Registry.LocalMachine.OpenSubKey(path); return key?.GetValue(name) as int?; }
}
