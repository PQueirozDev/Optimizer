using System.Runtime.CompilerServices;

namespace PQueirozOptimizer.Services;

/// <summary>
/// Traduções da interface 4.0. Cada área tem o próprio arquivo (Translator.V4*.cs); aqui elas entram na busca do
/// tradutor sem passar por cima de um texto que já existia.
/// </summary>
public static partial class Translator
{
    private static readonly Dictionary<string, string> V4BaseExact = new(StringComparer.Ordinal)
    {
        ["Buscar página, ajuste ou ferramenta"] = "Search pages, tweaks or tools",
        ["Monitor ao vivo"] = "Live monitor",
        ["Página atual"] = "Current page",
        ["Em andamento"] = "In progress",
        ["Tentar de novo"] = "Try again",
        ["O que faz"] = "What it does",
        ["Quando usar"] = "When to use",
        ["Benefício esperado"] = "Expected benefit",
        ["Riscos"] = "Risks",
        ["Como desfazer"] = "How to undo",
    };

#pragma warning disable CA2255 // O app é o único dono do assembly: registrar na carga é intencional
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void RegisterV4()
    {
        foreach (var source in new[] { V4BaseExact, V4NavExact, V4HomeExact, V4OptimizeExact, V4GamesExact, V4ControlsExact, V5AutoExact })
            foreach (var (pt, en) in source) OpenSourceExact.TryAdd(pt, en);
    }
}
