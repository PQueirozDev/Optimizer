using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PQueirozOptimizer.Services;

/// <summary>Um valor do registro que um ajuste grava.</summary>
public sealed record RegistryWrite(RegistryHive Hive, string Key, string Name, RegistryValueKind Kind, object Value);

/// <summary>
/// Ajustes de registro com reversão em um clique: antes de gravar, guarda o valor original de cada item
/// (ou que ele não existia) num arquivo por ajuste em ProgramData. O aplicativo roda como administrador e o
/// arquivo poderia ser editado, então a reversão só restaura chaves que o próprio ajuste declara (<c>allowed</c>).
/// </summary>
public sealed class RegistryTweakStore
{
    private readonly string _directory;

    public RegistryTweakStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OtimizadorPC", "Tweaks");
    }

    private sealed class Entry
    {
        public string Hive { get; set; } = "";
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Existed { get; set; }
        public bool KeyCreated { get; set; }
        public string? Kind { get; set; }
        public JsonElement? Data { get; set; }
        public string? TargetKind { get; set; }
        public JsonElement? TargetData { get; set; }
        /// <summary>Quando o "antes" foi lido (UTC). Nunca regravado: diz qual backup de um mesmo valor é o mais antigo.</summary>
        public long? CapturedAt { get; set; }
        /// <summary>Valores gravados antes do atual por este ajuste.</summary>
        public List<PastValue> Past { get; set; } = new();
        /// <summary>false em backups de versões anteriores: <see cref="Past"/> pode não ter tudo.</summary>
        public bool PastComplete { get; set; }
    }

    private sealed class PastValue
    {
        public string? Kind { get; set; }
        public JsonElement? Data { get; set; }
    }

    private sealed class Backup
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public Dictionary<string, string> Meta { get; set; } = new();
        public DateTime AppliedAtUtc { get; set; }
        /// <summary>null = backup de versões anteriores (sem estado gravado): vale como aplicado, como antes.</summary>
        public string? Status { get; set; }
        public List<Entry> Entries { get; set; } = new();
    }

    /// <summary>O que o backup deste ajuste guarda, valor por valor. Lança se o arquivo não puder ser lido.</summary>
    public IReadOnlyList<SavedValue> Saved(string id)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) return Array.Empty<SavedValue>();
        var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(path)) ?? new Backup();
        var result = new List<SavedValue>();
        foreach (var e in backup.Entries)
        {
            if (!Enum.TryParse<RegistryHive>(e.Hive, out var hive)) continue;
            var before = !e.Existed ? RegistryData.Missing : e.Data is { ValueKind: not JsonValueKind.Null } data ? RegistryData.Of(e.Kind, data) : null;
            var applied = e.Past.Append(new PastValue { Kind = e.TargetKind, Data = e.TargetData }).Where(p => p.Data is not null).Select(p => RegistryData.Of(p.Kind, p.Data!.Value)).ToList();
            result.Add(new SavedValue(hive, e.Key, e.Name, before, applied) { Complete = e.PastComplete, CapturedAt = e.CapturedAt });
        }
        return result;
    }

    public sealed record AppliedTweak(string Id, string Title, IReadOnlyDictionary<string, string> Meta, DateTime AppliedAtUtc);

    private string PathFor(string id) => Path.Combine(_directory, Regex.Replace(id, @"[^A-Za-z0-9_.-]", "_") + ".json");

    public bool IsApplied(string id)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) return false;
        try
        {
            var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(path));
            if (backup is null) return false;
            return backup.Status is null || (backup.Status == "Applied" && backup.Entries.All(IsCurrent));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return false; }
    }

    public IReadOnlyList<AppliedTweak> List(string idPrefix)
    {
        if (!Directory.Exists(_directory)) return Array.Empty<AppliedTweak>();
        var result = new List<AppliedTweak>();
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            try
            {
                var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(file));
                if (backup != null && backup.Id.Length > 0 && backup.Id.StartsWith(idPrefix, StringComparison.Ordinal)) result.Add(new AppliedTweak(backup.Id, backup.Title, backup.Meta, backup.AppliedAtUtc));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        }
        return result.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Backups de ajustes que não podem ser lidos (arquivo cortado ou sem acesso): <see cref="List"/> não os mostra.</summary>
    public IReadOnlyList<string> ListUnreadable()
    {
        if (!Directory.Exists(_directory)) return Array.Empty<string>();
        var result = new List<string>();
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            try { using var _ = JsonDocument.Parse(File.ReadAllText(file)); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { result.Add(Path.GetFileName(file)); }
        }
        return result;
    }

    /// <summary>
    /// Grava os valores. Se o ajuste já estava aplicado, o backup original é mantido (reaplicar não
    /// troca o "antes" por um valor já alterado).
    /// </summary>
    public void Apply(string id, string title, IReadOnlyList<RegistryWrite> writes, IReadOnlyDictionary<string, string>? meta = null)
    {
        var path = PathFor(id);
        var backup = File.Exists(path) ? JsonSerializer.Deserialize<Backup>(File.ReadAllText(path)) ?? new Backup() : new Backup();
        backup.Id = id; backup.Title = title; backup.AppliedAtUtc = DateTime.UtcNow; backup.Status = "Pending";
        if (meta != null) backup.Meta = new Dictionary<string, string>(meta);
        foreach (var w in writes)
        {
            var hive = w.Hive.ToString();
            var existingEntry = backup.Entries.FirstOrDefault(e => e.Hive == hive && e.Key.Equals(w.Key, StringComparison.OrdinalIgnoreCase) && e.Name.Equals(w.Name, StringComparison.OrdinalIgnoreCase));
            if (existingEntry != null)
            {
                if (existingEntry.TargetData is { } last && !existingEntry.Past.Any(p => p.Kind == existingEntry.TargetKind && p.Data?.GetRawText() == last.GetRawText()))
                    existingEntry.Past.Add(new PastValue { Kind = existingEntry.TargetKind, Data = last });
                existingEntry.TargetKind = w.Kind.ToString();
                existingEntry.TargetData = Serialize(w.Kind, w.Value);
                continue;
            }
            using var root = RegistryKey.OpenBaseKey(w.Hive, RegistryView.Registry64);
            using var existing = root.OpenSubKey(w.Key);
            var entry = new Entry { Hive = hive, Key = w.Key, Name = w.Name, KeyCreated = existing is null, CapturedAt = DateTime.UtcNow.Ticks, PastComplete = true };
            if (existing?.GetValue(w.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value)
            {
                var kind = existing.GetValueKind(w.Name);
                entry.Existed = true; entry.Kind = kind.ToString(); entry.Data = Serialize(kind, value);
            }
            entry.TargetKind = w.Kind.ToString();
            entry.TargetData = Serialize(w.Kind, w.Value);
            backup.Entries.Add(entry);
        }
        // O backup vai para o disco antes de qualquer mudança: se algo falhar no meio, ainda dá para reverter
        Save(path, backup);
        try
        {
            foreach (var w in writes)
            {
                using var root = RegistryKey.OpenBaseKey(w.Hive, RegistryView.Registry64);
                using var key = root.CreateSubKey(w.Key, writable: true) ?? throw new InvalidOperationException("Não foi possível abrir " + w.Key);
                key.SetValue(w.Name, w.Value, w.Kind);
            }
            backup.Status = backup.Entries.All(IsCurrent) ? "Applied" : "Partial";
            Save(path, backup);
            if (backup.Status != "Applied") throw new InvalidOperationException("O ajuste foi aplicado apenas parcialmente; o backup foi mantido para reversão.");
        }
        catch
        {
            backup.Status = "Partial";
            Save(path, backup);
            throw;
        }
    }

    private bool IsCurrent(Entry entry)
    {
        if (!Enum.TryParse<RegistryHive>(entry.Hive, out var hive) || !Enum.TryParse<RegistryValueKind>(entry.TargetKind, out var kind) || entry.TargetData is not { } data) return false;
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(entry.Key);
        if (key?.GetValue(entry.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } value) return false;
        try { return key.GetValueKind(entry.Name) == kind && Serialize(kind, value).GetRawText() == data.GetRawText(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    /// <summary>
    /// Ajustes aplicados por completo cujos valores já não estão no registro: o Windows (atualização, reset de
    /// política, outro programa) desfez o que o app gravou. O backup continua valendo para reaplicar ou reverter.
    /// </summary>
    public IReadOnlyList<AppliedTweak> ListReset()
    {
        if (!Directory.Exists(_directory)) return Array.Empty<AppliedTweak>();
        var result = new List<AppliedTweak>();
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            try
            {
                var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(file));
                if (backup is { Status: "Applied" } && backup.Entries.Count > 0 && !backup.Entries.All(IsCurrent))
                    result.Add(new AppliedTweak(backup.Id, backup.Title, backup.Meta, backup.AppliedAtUtc));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        }
        return result.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Grava de novo os valores de um ajuste desfeito, mantendo o backup original. Só vale para arquivos criados
    /// por administradores: o processo é elevado e não pode gravar no registro o que um usuário comum plantou ali.
    /// </summary>
    public int Reapply(string id)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) throw new FileNotFoundException("Este ajuste não tem mais backup.");
        if (!OwnedByAdministrators(path)) throw new UnauthorizedAccessException("O backup deste ajuste não foi criado pelo app; reaplique pelo próprio ajuste.");
        var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(path)) ?? throw new InvalidDataException("Backup inválido.");
        if (backup.Status != "Applied") throw new InvalidOperationException("O ajuste não estava aplicado por completo.");
        var written = 0;
        foreach (var e in backup.Entries.Where(e => !IsCurrent(e)))
        {
            if (!Enum.TryParse<RegistryHive>(e.Hive, out var hive) || hive is not (RegistryHive.LocalMachine or RegistryHive.CurrentUser)
                || !Enum.TryParse<RegistryValueKind>(e.TargetKind, out var kind) || e.TargetData is not { } data) continue;
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = root.CreateSubKey(e.Key, writable: true) ?? throw new InvalidOperationException("Não foi possível abrir " + e.Key);
            key.SetValue(e.Name, Deserialize(kind, data), kind);
            written++;
        }
        if (!backup.Entries.All(IsCurrent)) throw new InvalidOperationException("O Windows bloqueou parte dos valores; tente de novo depois de reiniciar.");
        return written;
    }

    private static bool OwnedByAdministrators(string path)
    {
        try
        {
            var owner = new FileInfo(path).GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            // Processo elevado grava arquivos com dono "Administradores"; um arquivo do próprio usuário sem elevação
            // (mesmo SID da conta) não passa
            return owner != null && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    /// <summary>Restaura o que havia antes. Itens fora de <paramref name="allowed"/> são ignorados.</summary>
    public int Revert(string id, Func<RegistryHive, string, string, bool> allowed)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) return 0;
        var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(path)) ?? new Backup();
        var restored = 0;
        var failures = new List<string>();
        // Itens fora da lista permitida não são restaurados, mas também não podem sumir do backup
        var kept = new List<Entry>();
        foreach (var e in backup.Entries)
        {
            if (!Enum.TryParse<RegistryHive>(e.Hive, out var hive) || hive is not (RegistryHive.LocalMachine or RegistryHive.CurrentUser) || !allowed(hive, e.Key, e.Name)) { kept.Add(e); continue; }
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                if (e.Existed)
                {
                    // O valor existia, mas o backup não diz qual era: apagar o atual não é restaurar
                    if (!Enum.TryParse<RegistryValueKind>(e.Kind, out var kind) || !Enum.IsDefined(kind) || kind is RegistryValueKind.None or RegistryValueKind.Unknown
                        || e.Data is not { ValueKind: not JsonValueKind.Null } data)
                        throw new InvalidDataException("o backup não tem o valor anterior legível");
                    var previous = Deserialize(kind, data);
                    using var key = root.CreateSubKey(e.Key, writable: true) ?? throw new IOException("a chave não pôde ser aberta");
                    key.SetValue(e.Name, previous, kind);
                    if (key.GetValue(e.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } now || key.GetValueKind(e.Name) != kind
                        || Serialize(kind, now).GetRawText() != Serialize(kind, previous).GetRawText())
                        throw new IOException("o valor lido depois não é o anterior");
                }
                else
                {
                    using (var key = root.OpenSubKey(e.Key, writable: true)) key?.DeleteValue(e.Name, throwOnMissingValue: false);
                    // A chave criada pelo ajuste sai junto, se ficou vazia
                    if (e.KeyCreated)
                    {
                        using var key = root.OpenSubKey(e.Key);
                        if (key is { ValueCount: 0, SubKeyCount: 0 }) { key.Dispose(); root.DeleteSubKey(e.Key, throwOnMissingSubKey: false); }
                    }
                }
                restored++;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException or InvalidDataException or InvalidOperationException or FormatException or JsonException or ArgumentException)
            { failures.Add($"{e.Key}\\{e.Name}: {ex.Message}"); }
        }
        if (failures.Count > 0) throw new InvalidOperationException("Alguns valores não puderam ser restaurados: " + string.Join("; ", failures));
        if (kept.Count > 0)
        {
            backup.Entries = kept;
            // "Retained": fora de IsApplied, ListReset e Reapply; continua no backup e pode ser revertido de novo
            backup.Status = "Retained";
            Save(path, backup);
            throw new InvalidOperationException($"{restored} valor(es) restaurado(s); {kept.Count} ficaram guardados no backup porque estão fora da lista que o app pode restaurar.");
        }
        File.Delete(path);
        return restored;
    }

    private void Save(string path, Backup backup)
    {
        EnsureProtectedDirectory(_directory);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Cria a pasta de dados elevados ou, se já existe, confere e reprotege. Uma pasta criada antes por outra
    /// conta (ou um junction apontando para outro lugar) não pode ser usada do jeito que está: quem a criou
    /// poderia trocar os arquivos que o app depois executa ou restaura como administrador.
    /// </summary>
    internal static void EnsureProtectedDirectory(string directory)
    {
        var info = new DirectoryInfo(directory);
        if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException($"A pasta {directory} é um link para outro local; por segurança, ela não será usada.");
        if (!info.Exists) info.Create();
        ProtectDirectory(directory);
    }

    /// <summary>
    /// Arquivo que o app pode executar elevado: não é link e o dono é Administradores ou SYSTEM. Arquivos plantados
    /// por outra conta continuam com ela como dona mesmo depois de a pasta ser reprotegida, então são recusados.
    /// </summary>
    internal static bool IsTrustedFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            var owner = info.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            return owner is not null && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException) { return false; }
    }

    /// <summary>Só administradores e o sistema alteram os backups; usuários comuns apenas leem.</summary>
    internal static void ProtectDirectory(string directory)
    {
        // Sem elevação, restringir a pasta aos administradores trancaria o próprio processo do lado de fora
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return;
        try
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(directory).SetAccessControl(security);
        }
        // Sem administrador (ex.: testes) a pasta continua funcionando com as permissões herdadas
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException) { }
        try
        {
            // O dono sempre pode mudar as permissões: a pasta passa a ser dos Administradores. Separado das
            // permissões acima para que, se o Windows recusar a troca de dono, a ACL continue aplicada.
            var owner = new DirectorySecurity();
            owner.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            new DirectoryInfo(directory).SetAccessControl(owner);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException) { }
    }

    private static JsonElement Serialize(RegistryValueKind kind, object value) => kind switch
    {
        RegistryValueKind.Binary => JsonSerializer.SerializeToElement(Convert.ToBase64String((byte[])value)),
        RegistryValueKind.MultiString => JsonSerializer.SerializeToElement((string[])value),
        RegistryValueKind.DWord => JsonSerializer.SerializeToElement(Convert.ToInt32(value)),
        RegistryValueKind.QWord => JsonSerializer.SerializeToElement(Convert.ToInt64(value)),
        _ => JsonSerializer.SerializeToElement(value.ToString()),
    };

    private static object Deserialize(RegistryValueKind kind, JsonElement data) => kind switch
    {
        RegistryValueKind.Binary => Convert.FromBase64String(data.GetString() ?? ""),
        RegistryValueKind.MultiString => data.Deserialize<string[]>() ?? Array.Empty<string>(),
        RegistryValueKind.DWord => data.GetInt32(),
        RegistryValueKind.QWord => data.GetInt64(),
        _ => data.GetString() ?? "",
    };
}
