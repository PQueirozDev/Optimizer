namespace PQueirozOptimizer.Services;

/// <summary>Textos da v1.9.0: efeitos visuais em Personalizar Windows e nomes de níveis.</summary>
public static partial class Translator
{
    private static readonly Dictionary<string, string> PlansExact = new(StringComparer.Ordinal)
    {
        // ---------- Níveis e páginas ----------
        ["Base"] = "Base",
        ["Intermediário"] = "Intermediate",
        ["Avançado"] = "Advanced",
        ["Central de diagnóstico"] = "Diagnostics center",
        ["Otimização inteligente"] = "Smart optimization",

        // ---------- Efeitos visuais (Opções de desempenho) ----------
        ["Efeitos visuais"] = "Visual effects",
        ["As Opções de desempenho do Windows, direto aqui. \"Melhor desempenho\" desliga todas as animações e sombras; cada interruptor ajusta um efeito sozinho."] = "Windows Performance Options, right here. \"Best performance\" turns off every animation and shadow; each switch adjusts one effect on its own.",
        ["Melhor aparência"] = "Best appearance",
        ["Abrir no Windows"] = "Open in Windows",
        ["Aguarde a alteração em andamento terminar."] = "Wait for the current change to finish.",
        ["Ajustado para melhor desempenho."] = "Set for best performance.",
        ["Ajustado para melhor aparência."] = "Set for best appearance.",
        ["Animar controles e elementos dentro das janelas"] = "Animate controls and elements inside windows",
        ["Botões, barras e listas com transições animadas."] = "Buttons, bars and lists with animated transitions.",
        ["Animar janelas ao minimizar e maximizar"] = "Animate windows when minimizing and maximizing",
        ["A janela \"voa\" até a barra de tarefas em vez de sumir na hora."] = "The window \"flies\" to the taskbar instead of disappearing instantly.",
        ["Animações na barra de tarefas"] = "Animations in the taskbar",
        ["Ícones da barra deslizam e piscam ao abrir e fechar aplicativos."] = "Taskbar icons slide and flash when apps open and close.",
        ["Ativar Espiar"] = "Enable Peek",
        ["Passar o mouse no canto da barra deixa as janelas transparentes para ver a área de trabalho."] = "Hovering the corner of the taskbar makes windows transparent so you can see the desktop.",
        ["Esmaecer ou deslizar menus"] = "Fade or slide menus into view",
        ["Menus aparecem com fade ou deslizando, em vez de abrir na hora."] = "Menus fade or slide in instead of opening instantly.",
        ["Esmaecer ou deslizar dicas de ferramenta"] = "Fade or slide ToolTips into view",
        ["As dicas ao passar o mouse aparecem com animação."] = "Hover tips appear with an animation.",
        ["Esmaecer itens de menu após clicar"] = "Fade out menu items after clicking",
        ["O item clicado some aos poucos depois que o menu fecha."] = "The clicked item fades out after the menu closes.",
        ["Salvar visualizações de miniaturas da barra de tarefas"] = "Save taskbar thumbnail previews",
        ["Guarda a prévia das janelas minimizadas na memória."] = "Keeps previews of minimized windows in memory.",
        ["Mostrar retângulo de seleção translúcido"] = "Show translucent selection rectangle",
        ["O retângulo ao selecionar arquivos com o mouse fica azul translúcido."] = "The rectangle drawn when selecting files with the mouse is translucent blue.",
        ["Mostrar conteúdo da janela ao arrastar"] = "Show window contents while dragging",
        ["A janela inteira acompanha o mouse ao ser arrastada, e não só o contorno."] = "The whole window follows the mouse while dragged, not just its outline.",
        ["Mostrar sombras sob janelas"] = "Show shadows under windows",
        ["Sombra suave em volta das janelas abertas."] = "Soft shadow around open windows.",
        ["Mostrar miniaturas em vez de ícones"] = "Show thumbnails instead of icons",
        ["O Explorador mostra a prévia de fotos e vídeos; desligado, só o ícone do tipo de arquivo."] = "File Explorer shows previews of photos and videos; when off, only the file type icon.",
        ["Mostrar sombras sob o ponteiro do mouse"] = "Show shadows under mouse pointer",
        ["Sombra embaixo da seta do mouse."] = "Shadow under the mouse arrow.",
        ["Usar sombras subjacentes para rótulos de ícones na área de trabalho"] = "Use drop shadows for icon labels on the desktop",
        ["Sombra atrás do nome dos ícones da área de trabalho."] = "Shadow behind the names of desktop icons.",
        ["Suavizar bordas das fontes de tela"] = "Smooth edges of screen fonts",
        ["Deixa o texto nítido (ClearType). Desligado, as letras ficam serrilhadas."] = "Keeps text crisp (ClearType). When off, letters look jagged.",
        ["Rolagem suave de caixas de listagem"] = "Smooth-scroll list boxes",
        ["Listas rolam com animação em vez de pular de linha em linha."] = "Lists scroll smoothly instead of jumping line by line.",
        ["Deslizar caixas de combinação ao abrir"] = "Slide open combo boxes",
        ["Listas suspensas abrem deslizando."] = "Drop-down lists slide open.",
    };
}
