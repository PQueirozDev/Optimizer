using System.IO;
using System.Text.Json;

namespace PQueirozOptimizer.Services;

/// <summary>Ponto de restauração do Windows, com as etiquetas e a cor que o app guarda localmente.</summary>
public sealed record RestorePoint(int Sequence, string Description, DateTime CreatedAt, string[] Tags, string Color);

/// <summary>
/// Pontos de restauração: lista, cria (com nome, descrição, etiquetas e cor) e restaura. O Windows só guarda a
/// descrição; etiquetas e cor ficam num arquivo do app ligado ao número do ponto.
/// </summary>
public sealed class RestorePointService
{
    private readonly ActivityLog _log;
    private static readonly string MetaPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OtimizadorPC", "pontos-restauracao.json");

    private readonly Func<Task<IReadOnlyList<RestorePoint>>> _list;
    private readonly Func<string, Task> _create;

    public RestorePointService(ActivityLog log) : this(log, ListAsync, null) { }

    /// <summary>Os testes trocam a listagem e a criação: nenhum ponto real é criado.</summary>
    internal RestorePointService(ActivityLog log, Func<Task<IReadOnlyList<RestorePoint>>> list, Func<string, Task>? create)
    {
        _log = log; _list = list; _create = create ?? CheckpointAsync;
    }

    private sealed class Meta { public string[] Tags { get; set; } = Array.Empty<string>(); public string Color { get; set; } = "Accent"; }

    private static Dictionary<int, Meta> LoadMeta()
    {
        try { return File.Exists(MetaPath) ? JsonSerializer.Deserialize<Dictionary<int, Meta>>(File.ReadAllText(MetaPath)) ?? new() : new(); }
        catch (Exception ex) when (ex is IOException or JsonException) { return new(); }
    }

    /// <summary>Pontos existentes. Lança se o Windows não deixar ler: falha não é o mesmo que lista vazia.</summary>
    public static async Task<IReadOnlyList<RestorePoint>> ListAsync()
    {
        var json = await PowerShellBridge.RunScriptAsync(
            "@(Get-ComputerRestorePoint -ErrorAction Stop | ForEach-Object { [pscustomobject]@{ Seq = [int]$_.SequenceNumber; Desc = $_.Description; When = ([Management.ManagementDateTimeConverter]::ToDateTime($_.CreationTime)).ToString('o') } }) | ConvertTo-Json -Compress",
            timeout: TimeSpan.FromSeconds(60));
        var meta = LoadMeta();
        var list = new List<RestorePoint>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
        foreach (var e in items)
        {
            var seq = e.GetProperty("Seq").GetInt32();
            var m = meta.TryGetValue(seq, out var x) ? x : new Meta();
            list.Add(new RestorePoint(seq, e.GetProperty("Desc").GetString() ?? "", DateTime.TryParse(e.GetProperty("When").GetString(), out var d) ? d : DateTime.MinValue, m.Tags, m.Color));
        }
        return list.OrderByDescending(p => p.CreatedAt).ToList();
    }

    /// <summary>
    /// Cria o ponto. O Windows normalmente aceita só um por dia; o limite é suspenso durante a criação e
    /// volta ao valor anterior em seguida. Só conta como criado se a lista passar a ter um ponto com número maior.
    /// </summary>
    public async Task<RestorePoint> CreateAsync(string name, string description, string[] tags, string color)
    {
        var text = string.IsNullOrWhiteSpace(description) ? name.Trim() : $"{name.Trim()} — {description.Trim()}";
        var before = Newest(await _list())?.Sequence ?? 0;
        await _create(text);
        var created = Newest(await _list());
        if (created is null || created.Sequence <= before)
            throw new InvalidOperationException("O Windows não criou um ponto de restauração novo. Confira se a Proteção do Sistema está ligada e se há espaço reservado para ela.");
        if (tags.Length > 0 || color != "Accent")
        {
            var meta = LoadMeta();
            meta[created.Sequence] = new Meta { Tags = tags, Color = color };
            Directory.CreateDirectory(Path.GetDirectoryName(MetaPath)!);
            SafeFile.WriteAllText(MetaPath, JsonSerializer.Serialize(meta));
        }
        _log.Write("SUCCESS", $"Ponto de restauração criado: {text}");
        return created;
    }

    private static RestorePoint? Newest(IReadOnlyList<RestorePoint> points) => points.OrderByDescending(p => p.Sequence).FirstOrDefault();

    private async Task CheckpointAsync(string text)
    {
        // O finally do script não roda se o PowerShell for encerrado (tempo limite ou cancelar): o app devolve o limite
        var frequencyBefore = ReadCreationFrequency();
        try
        {
        await PowerShellBridge.RunScriptAsync(
            "$k = 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore';" +
            "$old = (Get-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency;" +
            "Enable-ComputerRestore -Drive \"$env:SystemDrive\\\" -ErrorAction SilentlyContinue;" +
            "Set-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord;" +
            "try { Checkpoint-Computer -Description $env:PQO_DESC -RestorePointType MODIFY_SETTINGS }" +
            "finally { if ($null -ne $old) { Set-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -Value $old -Type DWord } else { Remove-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue } }",
            new Dictionary<string, string> { ["PQO_DESC"] = text.Length > 250 ? text[..250] : text }, TimeSpan.FromMinutes(5));
        }
        finally { if (frequencyBefore.Read) RestoreCreationFrequency(frequencyBefore.Value); }
    }

    private const string SystemRestoreKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";

    /// <summary>Read = false quando a leitura falhou: aí não se sabe o original e nada é mexido depois.</summary>
    private static (bool Read, object? Value) ReadCreationFrequency()
    {
        try { using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SystemRestoreKey); return (true, key?.GetValue("SystemRestorePointCreationFrequency")); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return (false, null); }
    }

    private void RestoreCreationFrequency(object? before)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SystemRestoreKey, writable: true);
            if (key is null) return;
            if (before is int value) key.SetValue("SystemRestorePointCreationFrequency", value, Microsoft.Win32.RegistryValueKind.DWord);
            else key.DeleteValue("SystemRestorePointCreationFrequency", throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            _log.Write("WARN", "O limite de um ponto de restauração por dia não pôde ser devolvido: " + ex.Message);
        }
    }

    /// <summary>Restaura o sistema para o ponto. O Windows reinicia na hora para concluir.</summary>
    public async Task RestoreAsync(int sequence)
    {
        _log.Write("WARN", $"Restaurando o sistema para o ponto {sequence}; o PC vai reiniciar");
        await PowerShellBridge.RunScriptAsync("Restore-Computer -RestorePoint ([int]$env:PQO_SEQ) -Confirm:$false",
            new Dictionary<string, string> { ["PQO_SEQ"] = sequence.ToString() }, TimeSpan.FromMinutes(5));
    }
}
