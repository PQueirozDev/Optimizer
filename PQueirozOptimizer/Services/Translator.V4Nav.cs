namespace PQueirozOptimizer.Services;

/// <summary>Traduções da interface 4.0: navegação, busca, avisos, abertura, atualização e tutorial.</summary>
public static partial class Translator
{
    private static readonly Dictionary<string, string> V4NavExact = new(StringComparer.Ordinal)
    {
        ["Categoria aberta"] = "Open category",
        ["Expandir o menu lateral"] = "Expand the side menu",
        ["Recolher o menu lateral"] = "Collapse the side menu",
        ["Lendo o sistema..."] = "Reading the system...",
        ["Buscar"] = "Search",
        ["Ações"] = "Actions",
        ["Dentro das páginas"] = "Inside pages",
        ["Páginas"] = "Pages",
        ["Sugestões"] = "Suggestions",
        ["Tente outra palavra, como rede, driver ou limpeza, ou abra uma destas."] = "Try another word, such as network, driver or cleanup, or open one of these.",
        ["Navegar"] = "Navigate",
        ["Favoritar"] = "Favorite",
        ["Abrir"] = "Open",
        ["Fechar"] = "Close",
        ["Adicionado aos favoritos"] = "Added to favorites",
        ["Removido dos favoritos"] = "Removed from favorites",
        ["Abrir Data e hora"] = "Open Date & time",
        ["Ver no Histórico"] = "View in History",
        ["Abrir Atualizações"] = "Open Updates",
        ["Versão atual"] = "Current version",
        ["Nova versão"] = "New version",
        ["Download manual: a página oficial da release abre no navegador e você instala por lá."] = "Manual download: the official release page opens in your browser and you install it from there.",
        ["Menu lateral"] = "Side menu",
        ["As páginas ficam aqui, em cinco categorias; clique numa para abrir a lista dela. Em Otimizar estão a Otimização inteligente, os ajustes item por item, serviços, aplicativos, inicialização e drivers."] = "The pages live here, in five categories; click one to open its list. Optimize has Smart Optimize, item-by-item tweaks, services, apps, startup and drivers.",
        ["Pressione Ctrl+K e digite o que procura para abrir qualquer página ou ação. Ctrl+D marca a função como favorita."] = "Press Ctrl+K and type what you're looking for to open any page or action. Ctrl+D marks it as a favorite.",
        ["Baixe a versão pela página oficial do GitHub."] = "Download the version from the official GitHub page.",
        ["Menu do app"] = "App menu",
        ["Configurações, atualizações, novidades e código-fonte ficam neste menu; tema e idioma, nos botões ao lado. O tutorial pode ser refeito em Configurações → Tutoriais."] = "Settings, updates, what's new and source code are in this menu; theme and language are the buttons next to it. You can take the tutorial again in Settings → Tutorials.",
    };
}
