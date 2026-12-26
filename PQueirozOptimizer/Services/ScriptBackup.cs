using System.IO;
using System.Text.Json;

namespace PQueirozOptimizer.Services;

/// <summary>Um item do backup do script. <see cref="Key"/> é o texto que o script escreve em "[IGNORADO]".</summary>
public sealed record ScriptBackupItem(string Step, string Type, string Key, string Label, JsonElement Raw)
{
    public bool Irreversible => Type == "Irreversivel";
    public bool IsOneDrive => Type == "OneDrive";
}

public enum ScriptBackupState { None, Ok, Unreadable }

/// <summary>
/// Leitura do backup do script (ultima_otimizacao.json) só para conferir e mostrar: quem restaura é o próprio script, que
/// confere cada item na lista permitida dele.
/// </summary>
public sealed record ScriptBackup(ScriptBackupState State, IReadOnlyList<ScriptBackupItem> Items, string? Problem = null)
{
    public static ScriptBackup Read(string path)
    {
        if (!File.Exists(path)) return new(ScriptBackupState.None, Array.Empty<ScriptBackupItem>());
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("Itens", out var items) || items.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
                return Unreadable("O arquivo não tem a lista de itens.");
            var elements = items.ValueKind == JsonValueKind.Array ? items.EnumerateArray().Where(i => i.ValueKind != JsonValueKind.Null).ToList() : new List<JsonElement> { items };
            if (elements.Any(e => e.ValueKind != JsonValueKind.Object)) return Unreadable("O arquivo tem itens que o app não reconhece.");
            return new(ScriptBackupState.Ok, elements.Select(Item).ToList());
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return Unreadable(ex.Message); }

        static ScriptBackup Unreadable(string why) => new(ScriptBackupState.Unreadable, Array.Empty<ScriptBackupItem>(), why);
    }

    private static ScriptBackupItem Item(JsonElement e)
    {
        string Get(string name) => e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";
        var type = Get("Tipo");
        var label = type switch { "PlanoEnergia" => "Plano de energia", "Hibernacao" => "Hibernação", "OneDrive" => "OneDrive", "Irreversivel" => Get("Descricao"), _ => Get("Nome") };
        return new(Get("Etapa"), type, $"{type} {Get("Caminho")} {Get("Nome")}".TrimEnd(), label, e.Clone());
    }
}
