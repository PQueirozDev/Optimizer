using System.IO;
using System.Text.Json;

namespace PQueirozOptimizer.Services;

/// <summary>Acesso ao monitor principal. Os testes usam um monitor falso: nenhum modo real é trocado.</summary>
public interface IDisplayDevice
{
    DisplayRefresh? Primary();
    void Test(DisplayRefresh display, int hz);
    void ApplyTemporarily(DisplayRefresh display, int hz);
    void ApplyAndSave(DisplayRefresh display, int hz);
}

public sealed class LiveDisplayDevice : IDisplayDevice
{
    public DisplayRefresh? Primary() => DisplayService.Primary();
    public void Test(DisplayRefresh display, int hz) => DisplayService.Test(display, hz);
    public void ApplyTemporarily(DisplayRefresh display, int hz) => DisplayService.ApplyTemporarily(display, hz);
    public void ApplyAndSave(DisplayRefresh display, int hz) => DisplayService.ApplyAndSave(display, hz);
}

/// <summary>Taxa que o monitor tinha antes de o app mudar, e a que o app deixou.</summary>
public sealed record RefreshRateBackup(string Device, string Monitor, int Width, int Height, int PreviousHz, int AppliedHz, DateTime SavedAtUtc);

public enum RefreshRateOutcome
{
    /// <summary>A taxa nova foi mantida, gravada e conferida.</summary>
    Kept,
    /// <summary>Sem resposta, recusada ou cancelada: a taxa anterior voltou.</summary>
    Reverted,
    /// <summary>Nada mudou: o monitor recusou o modo ou a leitura mudou antes de começar.</summary>
    NotChanged,
    /// <summary>Algo falhou depois da troca; a taxa atual está no detalhe e o backup foi mantido.</summary>
    Failed,
}

public sealed record RefreshRateResult(RefreshRateOutcome Outcome, string Detail);

public enum RefreshRateUndo { Restored, ChangedByUser, Failed }

/// <summary>
/// Troca da taxa de atualização com volta segura: guarda a taxa anterior, testa o modo, aplica sem gravar (reiniciar
/// desfaz) e só grava depois do "Manter". O banner do Início e o "Otimizar agora" usam este mesmo caminho.
/// </summary>
public sealed class RefreshRateChange
{
    public static readonly string DefaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OtimizadorPC", "Tweaks", "monitor-taxa.json");
    private readonly IDisplayDevice _device;
    private readonly ActivityLog? _log;
    private readonly string _path;

    public RefreshRateChange(IDisplayDevice device, ActivityLog? log = null, string? path = null) { _device = device; _log = log; _path = path ?? DefaultPath; }

    public static RefreshRateChange Live(ActivityLog log) => new(new LiveDisplayDevice(), log);

    public bool HasBackup => File.Exists(_path);

    /// <summary>Lança <see cref="InvalidDataException"/> se o arquivo existe e não pode ser lido.</summary>
    public RefreshRateBackup? Backup()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            var saved = JsonSerializer.Deserialize<RefreshRateBackup>(File.ReadAllText(_path));
            if (saved is { PreviousHz: > 1, AppliedHz: > 1, Width: > 0, Height: > 0, Device.Length: > 0 }) return saved;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { throw new InvalidDataException("O backup da taxa do monitor não pôde ser lido.", ex); }
        throw new InvalidDataException("O backup da taxa do monitor não pôde ser lido.");
    }

    // O Windows arredonda taxas fracionárias (143,98 aparece como 143 ou 144)
    internal static bool Same(int a, int b) => Math.Abs(a - b) <= 1;
    private static bool SameScreen(DisplayRefresh now, string device, string monitor, int width, int height) =>
        now.Device == device && now.Monitor == monitor && now.Width == width && now.Height == height;
    private static bool SameScreen(DisplayRefresh now, DisplayRefresh read) => SameScreen(now, read.Device, read.Monitor, read.Width, read.Height);

    /// <param name="confirm">Pergunta "Manter esta taxa?"; false ou cancelamento = volta à taxa anterior.</param>
    public async Task<RefreshRateResult> RunAsync(DisplayRefresh display, Func<CancellationToken, Task<bool>> confirm, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (_device.Primary() is not { } now || !SameScreen(now, display) || !Same(now.CurrentHz, display.CurrentHz) || now.MaxHz < display.MaxHz)
            return new(RefreshRateOutcome.NotChanged, "O monitor mudou depois da leitura; nada foi alterado.");
        RefreshRateBackup? earlier;
        try
        {
            earlier = Backup();
            _device.Test(display, display.MaxHz);
            Save(new RefreshRateBackup(display.Device, display.Monitor, display.Width, display.Height, Original(earlier, now), display.MaxHz, DateTime.UtcNow));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        { return new(RefreshRateOutcome.NotChanged, ex.Message); }

        bool keep = false, saving = false;
        string? problem = null;
        try
        {
            _device.ApplyTemporarily(display, display.MaxHz);
            if (!Reads(display, display.MaxHz)) problem = "O monitor não ficou na taxa pedida.";
            else keep = await confirm(token) && !token.IsCancellationRequested;
            if (keep)
            {
                saving = true;
                _device.ApplyAndSave(display, display.MaxHz);
                if (!Reads(display, display.MaxHz)) { keep = false; problem = "O monitor não ficou na taxa pedida."; }
            }
        }
        catch (OperationCanceledException) { keep = false; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { keep = false; problem = ex.Message; }
        if (keep)
        {
            _log?.Write("SUCCESS", $"Monitor principal: {now.CurrentHz} Hz → {display.MaxHz} Hz ({display.Width}x{display.Height})");
            return new(RefreshRateOutcome.Kept, $"{now.CurrentHz} Hz → {display.MaxHz} Hz");
        }

        // Só grava a volta se a taxa nova chegou a ser gravada; antes do "Manter" nada vai para o registro
        try { if (saving) _device.ApplyAndSave(display, now.CurrentHz); else _device.ApplyTemporarily(display, now.CurrentHz); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { problem = ex.Message; }
        if (!Reads(display, now.CurrentHz))
        {
            _log?.Write("WARN", "Monitor principal: a taxa anterior não voltou. " + problem);
            return new(RefreshRateOutcome.Failed, $"A taxa anterior ({now.CurrentHz} Hz) não voltou. Reinicie o PC ou ajuste em Tela avançada.");
        }
        if (earlier is null) Discard(); else Save(earlier);
        _log?.Write("INFO", $"Monitor principal: voltou para {now.CurrentHz} Hz");
        return new(problem is null ? RefreshRateOutcome.Reverted : RefreshRateOutcome.Failed, problem ?? $"Sem confirmação: voltou para {now.CurrentHz} Hz.");
    }

    /// <summary>Volta a taxa guardada, só se o monitor, a resolução e a taxa ainda forem os que o app deixou.</summary>
    public (RefreshRateUndo Outcome, string Detail) Undo()
    {
        RefreshRateBackup? saved;
        try { saved = Backup(); } catch (InvalidDataException ex) { return (RefreshRateUndo.Failed, ex.Message); }
        if (saved is null) return (RefreshRateUndo.Failed, "Não há taxa anterior guardada.");
        if (_device.Primary() is not { } now) return (RefreshRateUndo.Failed, "O Windows não informou o modo atual do monitor.");
        // Outro monitor na saída: o guardado pode voltar, então o backup continua
        if (now.Device != saved.Device || now.Monitor != saved.Monitor) return (RefreshRateUndo.ChangedByUser, "O monitor principal é outro; a taxa dele não foi mexida.");
        var sameSize = now.Width == saved.Width && now.Height == saved.Height;
        if (sameSize && Same(now.CurrentHz, saved.PreviousHz)) { Discard(); return (RefreshRateUndo.Restored, $"O monitor já está em {now.CurrentHz} Hz."); }
        if (!sameSize || !Same(now.CurrentHz, saved.AppliedHz))
        {
            Discard();
            return (RefreshRateUndo.ChangedByUser, $"Você mudou a tela depois ({now.Width}x{now.Height}, {now.CurrentHz} Hz); a sua escolha foi mantida.");
        }
        try { _device.Test(now, saved.PreviousHz); _device.ApplyAndSave(now, saved.PreviousHz); }
        catch (Exception ex) when (ex is InvalidOperationException) { return (RefreshRateUndo.Failed, ex.Message); }
        if (!Reads(now, saved.PreviousHz)) return (RefreshRateUndo.Failed, "O monitor não ficou na taxa pedida.");
        Discard();
        _log?.Write("SUCCESS", $"Monitor principal: voltou para {saved.PreviousHz} Hz");
        return (RefreshRateUndo.Restored, $"O monitor voltou para {saved.PreviousHz} Hz.");
    }

    /// <summary>Uma segunda troca sobre a do próprio app mantém a taxa original do usuário.</summary>
    private static int Original(RefreshRateBackup? earlier, DisplayRefresh now) =>
        earlier is not null && SameScreen(now, earlier.Device, earlier.Monitor, earlier.Width, earlier.Height) && Same(now.CurrentHz, earlier.AppliedHz) ? earlier.PreviousHz : now.CurrentHz;

    private bool Reads(DisplayRefresh display, int hz) => _device.Primary() is { } now && SameScreen(now, display) && Same(now.CurrentHz, hz);

    private void Save(RefreshRateBackup backup)
    {
        RegistryTweakStore.EnsureProtectedDirectory(Path.GetDirectoryName(_path)!);
        SafeFile.WriteAllText(_path, JsonSerializer.Serialize(backup));
    }

    private void Discard()
    {
        try { File.Delete(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log?.Write("WARN", "Backup da taxa do monitor: " + ex.Message); }
    }
}
