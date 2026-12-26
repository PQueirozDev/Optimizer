using System.Text.Json;
using Microsoft.Win32;

namespace PQueirozOptimizer.Services;

/// <summary>Um valor do registro em texto comparável, venha do backup de uma página, do backup do script ou do Windows.</summary>
public sealed record RegistryData(bool Exists, string? Kind, string Text)
{
    public static readonly RegistryData Missing = new(false, null, "");

    /// <summary>Backup antigo do script pode não dizer o tipo: aí vale só o conteúdo.</summary>
    public bool Same(RegistryData other) => Exists == other.Exists && (!Exists || (Text == other.Text && (Kind is null || other.Kind is null || Kind == other.Kind)));

    public static RegistryData Of(RegistryValueKind kind, object value) => new(true, kind.ToString(), kind switch
    {
        RegistryValueKind.DWord => unchecked((uint)Convert.ToInt32(value)).ToString(),
        RegistryValueKind.QWord => Convert.ToInt64(value).ToString(),
        RegistryValueKind.Binary => Convert.ToBase64String((byte[])value),
        RegistryValueKind.MultiString => string.Join('\0', (string[])value),
        _ => value.ToString() ?? "",
    });

    /// <summary>Valor gravado em JSON pelo app (binário em base64) ou pelo script (binário em lista de números).</summary>
    public static RegistryData Of(string? kind, JsonElement value) => new(true, kind, value.ValueKind switch
    {
        JsonValueKind.Number when kind != "QWord" && value.TryGetInt64(out var n) && n is >= int.MinValue and <= uint.MaxValue => unchecked((uint)n).ToString(),
        JsonValueKind.Array when value.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Number && e.TryGetByte(out _)) && kind != "MultiString" => Convert.ToBase64String(value.EnumerateArray().Select(e => e.GetByte()).ToArray()),
        JsonValueKind.Array => string.Join('\0', value.EnumerateArray().Select(e => e.ToString())),
        _ => value.ToString(),
    });

    /// <summary>Lança se o Windows não deixar ler: sem leitura não há conferência.</summary>
    public static RegistryData Read(RegistryHive hive, string key, string name)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var open = root.OpenSubKey(key);
        return open?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value ? Of(open.GetValueKind(name), value) : Missing;
    }
}

public enum BackupOrder { Unknown, FirstIsOlder, SecondIsOlder }

/// <summary>Um valor guardado num backup: o que havia antes e o que foi gravado por cima.</summary>
public sealed record SavedValue(RegistryHive Hive, string Key, string Name, RegistryData? Before, IReadOnlyList<RegistryData> Applied)
{
    /// <summary><see cref="Applied"/> tem tudo o que este ajuste já gravou. Backups antigos só guardam o último.</summary>
    public bool Complete { get; init; }
    /// <summary>Com a lista incompleta: o que este ajuste pode ter gravado; null = qualquer coisa.</summary>
    public IReadOnlyList<RegistryData>? Possible { get; init; }
    /// <summary>Quando o "antes" foi lido. Ao contrário da data do arquivo, nunca é regravado; null em backups antigos.</summary>
    public long? CapturedAt { get; init; }

    public bool SamePlace(SavedValue other) => Hive == other.Hive && Key.Equals(other.Key, StringComparison.OrdinalIgnoreCase) && Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase);

    private bool Wrote(RegistryData value) => Applied.Any(value.Same);
    private bool MayHaveWritten(RegistryData value) => Wrote(value) || (!Complete && value.Exists && (Possible is null || Possible.Any(value.Same)));

    /// <summary>
    /// Qual dos dois backups do mesmo valor guarda o original. O "antes" do mais novo é algo que o mais velho gravou, e o
    /// "antes" do mais velho não pode ter sido gravado pelo mais novo. Quando os valores não bastam, vale o momento da
    /// primeira leitura; se os dois se contradizem ou nada prova a ordem, a resposta é que não se sabe.
    /// </summary>
    public static BackupOrder Order(SavedValue first, SavedValue second)
    {
        if (first.Before is not { } a || second.Before is not { } b) return BackupOrder.Unknown;
        var byValue = first.Wrote(b) && !second.MayHaveWritten(a) ? BackupOrder.FirstIsOlder
            : second.Wrote(a) && !first.MayHaveWritten(b) ? BackupOrder.SecondIsOlder : BackupOrder.Unknown;
        var byTime = first.CapturedAt is { } x && second.CapturedAt is { } y && x != y ? x < y ? BackupOrder.FirstIsOlder : BackupOrder.SecondIsOlder : BackupOrder.Unknown;
        if (byTime == BackupOrder.Unknown) return byValue;
        return byValue == BackupOrder.Unknown || byValue == byTime ? byTime : BackupOrder.Unknown;
    }

    /// <summary>Item "Registro" do backup do script; null = outro tipo de item ou local que o app não reconhece.</summary>
    public static SavedValue? From(ScriptBackupItem item)
    {
        if (item.Type != "Registro" || Text("Caminho") is not { } path || Text("Nome") is not { } name || ScriptTweakDrift.Open(path) is not { } place) return null;
        var applied = Read("AplicadoExiste", "ValorAplicado", "TipoAplicado");
        return new(place.Hive, place.SubKey, name, Read("Existia", "ValorAnterior", "TipoAnterior"), applied is null ? Array.Empty<RegistryData>() : new[] { applied })
        {
            // Cada etapa do script grava sempre o mesmo valor; sem ele (execução interrompida) não se sabe o que foi gravado
            Complete = applied is not null,
            CapturedAt = item.Raw.TryGetProperty("CapturadoEm", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out var ticks) ? ticks : null,
        };

        string? Text(string property) => item.Raw.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        RegistryData? Read(string exists, string value, string kind) =>
            !item.Raw.TryGetProperty(exists, out var there) || there.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ? null
            : !there.GetBoolean() ? RegistryData.Missing
            : item.Raw.TryGetProperty(value, out var data) ? RegistryData.Of(Text(kind), data) : null;
    }
}
