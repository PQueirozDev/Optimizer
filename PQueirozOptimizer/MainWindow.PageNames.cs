using System.Windows;

namespace PQueirozOptimizer;

/// <summary>Nomes e ícones das páginas, perfis e operações, usados em mais de uma tela.</summary>
public partial class MainWindow
{
    // Os mesmos títulos do menu
    private static readonly Dictionary<string, string> PageTitles = new()
    {
        ["optimization"] = "Otimizações", ["startup"] = "Inicialização", ["fixes"] = "Correções", ["tools"] = "Utilitários",
        ["services"] = "Serviços", ["apps"] = "Aplicativos", ["drivers"] = "Drivers", ["network"] = "Rede", ["resources"] = "Recursos",
        ["diagnostics"] = "Central de diagnóstico", ["health"] = "Saúde do hardware", ["devices"] = "Dispositivos", ["stress"] = "Stress test", ["library"] = "Biblioteca", ["overlay"] = "Overlay", ["turbo"] = "Modo Turbo", ["smart"] = "Otimização inteligente", ["perflab"] = "Laboratório de desempenho", ["profiles"] = "Perfis", ["gaming"] = "Modo Jogo", ["customize"] = "Personalizar Windows", ["bios"] = "Editor de BIOS", ["biosadvisor"] = "Assistente de BIOS",
        ["auto"] = "Otimizar agora", ["undo"] = "Desfazer tudo", ["dashboard"] = "Início", ["mypc"] = "Meu PC", ["history"] = "Histórico", ["restore"] = "Pontos de restauração", ["settings"] = "Configurações", ["patchnotes"] = "Novidades", ["about"] = "Sobre",
    };

    /// <summary>
    /// Nome do perfil para exibir. O perfil pronto "Modo Debloat &amp; Privacidade" continua com esse nome nas
    /// preferências salvas (trocar criaria um perfil duplicado), mas aparece em português.
    /// </summary>
    internal static string ProfileDisplayName(string name) =>
        name.Equals("Modo Debloat & Privacidade", StringComparison.OrdinalIgnoreCase) ? "Modo remoção de aplicativos e privacidade" : name;

    /// <summary>Ícone vetorial de cada otimização (no lugar dos emojis antigos).</summary>
    internal static string OptimizationGlyph(string id) => id switch
    {
        "padrao" => Glyphs.Speed, "gamer" or "gamerservicos" => Glyphs.Game, "debloat" => Glyphs.Shield, "quickclean" => Glyphs.Broom,
        "analisar" => Glyphs.Diagnostic, "benchmark" => Glyphs.AreaChart, "update" => Glyphs.Refresh, "reverter" => Glyphs.Undo,
        _ => Glyphs.Repair,
    };

    // Nome das operações em lote (não o da página equivalente)
    private static readonly Dictionary<string, string> OperationTitles = new()
    {
        ["debloat"] = "Remoção de aplicativos e privacidade", ["gamer"] = "Versão Avançada (jogos)", ["gamerservicos"] = "Avançada sem parar serviços", ["inteligente"] = "Otimização inteligente",
    };
}
