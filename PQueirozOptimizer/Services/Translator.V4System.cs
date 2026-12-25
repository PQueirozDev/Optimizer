using System.Text.RegularExpressions;

namespace PQueirozOptimizer.Services;

/// <summary>Inglês do overlay, do Modo Turbo, do Raio-X e dos ajustes revistos na 4.0.</summary>
public static partial class Translator
{
    private static readonly Dictionary<string, string> V4SystemExact = new(StringComparer.Ordinal)
    {
        // Notas da 4.0.0
        ["Interface refeita do zero: navegação lateral, fundo preto, medidores em traços, fonte nova e uma só ação principal por página."] = "Interface rebuilt from scratch: side navigation, black background, ruler style meters, a new font and a single main action per page.",
        ["Overlay de FPS personalizável: modelos prontos, métricas e ordem, cores por limite, fonte, tamanho, fundo e posição por arrasto, com prévia na página."] = "Customizable FPS overlay: ready presets, metrics and their order, colors by limit, font, size, background and drag to position, with a preview on the page.",
        ["Overlay com atalhos globais, uma configuração para cada jogo, importar e exportar, e resumo das partidas para comparar. Continua sem injetar nada no jogo."] = "Overlay with global shortcuts, one setup per game, import and export, and match summaries to compare. It still injects nothing into the game.",
        ["Modo Turbo: mostra o que pesa em segundo plano, põe em economia ou fecha o que você escolher, pausa serviços e devolve tudo como estava, até depois de uma queda."] = "Turbo Mode: shows what weighs in the background, saves power on or closes what you choose, pauses services and puts everything back, even after a crash.",
        ["Raio-X do jogo: aponta o que pode segurar o desempenho neste PC, como a taxa do monitor e a memória livre."] = "Game X-ray: points out what may hold performance back on this PC, such as the monitor refresh rate and free memory.",
        ["Otimização mais honesta: dois ajustes de rede e multimídia sem ganho comprovado deixaram de ser recomendados. Continuam disponíveis."] = "More honest optimization: two network and multimedia tweaks without proven gains are no longer recommended. They are still available.",
        ["Modo Jogo não encerra mais à força um programa que ainda tem janela aberta."] = "Game Mode no longer force closes a program that still has an open window.",
        ["Convite do Discord atualizado: o link antigo tinha parado de funcionar."] = "Discord invite updated: the old link had stopped working.",
        // Navegação
        ["Modo Turbo"] = "Turbo Mode", ["Alivie o segundo plano para jogar e devolva tudo como estava."] = "Lighten the background to play and put everything back as it was.",
        ["Turbo ligado"] = "Turbo on",
        // Overlay
        ["Arraste para posicionar · clique duplo conclui"] = "Drag to position · double-click to finish",
        ["aguardando um jogo DirectX"] = "waiting for a DirectX game", ["Sem FPS: "] = "No FPS: ", ["Sem FPS:"] = "No FPS:",
        ["Usar o modelo"] = "Use the preset", ["Subir"] = "Move up", ["Descer"] = "Move down", ["Remover"] = "Remove", ["Apagar partidas"] = "Delete matches", ["Partidas"] = "Matches",
        ["Apagar o resumo de todas as partidas?"] = "Delete the summary of every match?",
        ["Mínimo"] = "Minimal", ["Só o FPS, sem fundo."] = "Just FPS, no background.", ["Competitivo"] = "Competitive", ["Uma linha com FPS, tempo de quadro e 1% low."] = "One line with FPS, frame time and 1% low.",
        ["Completo"] = "Complete", ["Tudo o que tem leitura, com gráfico."] = "Everything that has a reading, with a graph.", ["Streamer"] = "Streamer", ["Grande e legível na transmissão."] = "Large and readable on stream.",
        ["MÉD"] = "AVG", ["0,1%"] = "0.1%", ["JOGO"] = "GAME", ["HORA"] = "TIME",
        ["Tempo de quadro"] = "Frame time", ["FPS médio"] = "Average FPS", ["0,1% low"] = "0.1% low", ["Gráfico de tempo de quadro"] = "Frame time graph", ["Uso da CPU"] = "CPU usage", ["Clock da CPU"] = "CPU clock",
        ["Uso da GPU"] = "GPU usage", ["Temperatura da GPU"] = "GPU temperature", ["Memória de vídeo"] = "Video memory", ["Uso da RAM"] = "RAM usage", ["Nome do jogo"] = "Game name", ["Relógio"] = "Clock",
        ["Quadros apresentados no último segundo, contados pelo Windows (ETW)."] = "Frames presented in the last second, counted by Windows (ETW).",
        ["Média do último segundo, em milissegundos."] = "Average of the last second, in milliseconds.", ["Média da janela escolhida abaixo."] = "Average of the window chosen below.",
        ["FPS do quadro no percentil 99 da janela. Precisa de 100 quadros."] = "FPS of the 99th percentile frame in the window. Needs 100 frames.",
        ["FPS do quadro no percentil 99,9 da janela. Precisa de 1.000 quadros."] = "FPS of the 99.9th percentile frame in the window. Needs 1,000 frames.",
        ["Os últimos quadros, um a um. Picos são engasgos."] = "The latest frames, one by one. Spikes are stutters.", ["Contador do Windows."] = "Windows counter.", ["Frequência real informada pelo Windows."] = "Actual frequency reported by Windows.",
        ["Motor 3D, o mesmo contador do Gerenciador de Tarefas."] = "3D engine, the same counter as Task Manager.", ["Sensor do driver NVIDIA. Em outras placas fica sem leitura."] = "NVIDIA driver sensor. No reading on other cards.",
        ["Driver NVIDIA ou contador do Windows."] = "NVIDIA driver or Windows counter.", ["Memória física em uso."] = "Physical memory in use.", ["Resposta de 1.1.1.1 a cada 5 s. Não é o ping do servidor do jogo."] = "Reply from 1.1.1.1 every 5 s. It is not the game server's ping.",
        ["Processo em primeiro plano."] = "Foreground process.", ["Hora do Windows."] = "Windows time.",
        ["O arquivo é grande demais para ser uma configuração do overlay."] = "The file is too large to be an overlay setup.", ["O arquivo não é uma configuração de overlay válida."] = "The file is not a valid overlay setup.",
        ["O arquivo não é uma configuração de overlay do Qrztweaks."] = "The file is not a Qrztweaks overlay setup.",
        ["O arquivo do overlay estava danificado. A configuração anterior foi recuperada."] = "The overlay file was damaged. The previous setup was recovered.",
        ["O arquivo do overlay estava danificado e foi substituído pela configuração padrão."] = "The overlay file was damaged and was replaced by the default setup.",
        ["O arquivo do overlay está em uso por outro programa. As mudanças desta vez não serão gravadas."] = "The overlay file is in use by another program. This time's changes won't be saved.",
        // Turbo
        ["O Windows não deixou encerrar este programa."] = "Windows did not allow this program to be ended.",
        ["O plano de energia de antes não existe mais: o Equilibrado foi ativado"] = "The previous power plan no longer exists: Balanced was activated",
        ["Analisar de novo"] = "Analyze again", ["Ligando o Modo Turbo"] = "Turning Turbo on", ["Devolvendo tudo como estava"] = "Putting everything back",
        ["O jogo fechou e o Turbo devolveu tudo."] = "The game closed and Turbo put everything back.", ["O jogo fechou, mas parte da restauração ficou pendente."] = "The game closed, but part of the restore is pending.",
        ["O app foi fechado com o Turbo ligado. Tudo já foi devolvido."] = "The app closed with Turbo on. Everything has been put back.", ["Parte do que o Turbo mudou ainda não voltou. Tente devolver de novo."] = "Some of what Turbo changed isn't back yet. Try restoring again.",
        ["O Modo Turbo já está ligado. Desligue antes de ligar de novo."] = "Turbo is already on. Turn it off before turning it on again.",
        ["O Modo Jogo está ligado e já controla o plano de energia e os serviços. Desative-o antes de ligar o Turbo."] = "Game Mode is on and already controls the power plan and services. Turn it off before turning Turbo on.",
        ["O Modo Turbo está ligado e já controla o plano de energia e os serviços. Desligue-o antes de ativar o Modo Jogo."] = "Turbo is on and already controls the power plan and services. Turn it off before turning Game Mode on.",
        ["Parte do Windows"] = "Part of Windows", ["O próprio Qrztweaks"] = "Qrztweaks itself", ["Anti-cheat"] = "Anti-cheat", ["Segurança"] = "Security", ["Serviço ou outra conta"] = "Service or another account",
        ["Processo protegido pelo Windows"] = "Process protected by Windows", ["Áudio, vídeo ou periférico"] = "Audio, video or peripheral", ["Voz, transmissão ou loja de jogos"] = "Voice, streaming or game store", ["Jogo"] = "Game",
        ["Parte de um programa protegido"] = "Part of a protected program", ["Faz parte de outros programas"] = "Part of other programs", ["Em uso na tela"] = "In use on screen", ["Terminal ou tarefa em andamento"] = "Terminal or running task", ["Trabalho não salvo"] = "Unsaved work", ["Pode ter trabalho não salvo"] = "May have unsaved work",
        ["Para a indexação de arquivos. A busca do menu Iniciar fica mais lenta enquanto isso."] = "Stops file indexing. Start menu search is slower meanwhile.",
        ["Mapas baixados"] = "Downloaded maps", ["Atualização de mapas offline."] = "Offline map updates.", ["Inventário e compatibilidade"] = "Inventory and compatibility", ["Varredura de programas instalados."] = "Scan of installed programs.",
        ["Não pause com um download da Store em andamento. O Windows pode religar sozinho."] = "Don't pause during a Store download. Windows may turn it back on by itself.",
        ["Em SSD muda pouco; em HD pode piorar. Alguns servidores verificam se ele está ligado."] = "Little change on an SSD; may get worse on a hard drive. Some servers check that it is on.",
        ["Envio de diagnóstico. Alguns servidores verificam se ele está ligado."] = "Sends diagnostics. Some servers check that it is on.", ["Só pause se não houver nada para imprimir."] = "Only pause if there is nothing to print.",
        ["Outro serviço em uso depende dele, então não pode ser pausado."] = "Another running service depends on it, so it can't be paused.",
        ["Plano de energia de desempenho"] = "Performance power plan", ["O plano atual volta ao desligar o Turbo."] = "The current plan returns when Turbo is turned off.",
        ["Seu Ryzen X3D precisa do plano Equilibrado para usar o CCD com cache. O plano não muda."] = "Your Ryzen X3D needs the Balanced plan to use the CCD with cache. The plan won't change.",
        ["Na bateria o plano de energia não muda. Ligue na tomada para usar."] = "On battery the power plan won't change. Plug in to use it.", ["Um plano de desempenho já está ativo."] = "A performance plan is already active.", ["Este PC não tem o plano Alto desempenho."] = "This PC doesn't have the High performance plan.",
        ["Desligar o Turbo quando o jogo fechar"] = "Turn Turbo off when the game closes", ["Reconhece os jogos da Biblioteca e dos Perfis."] = "Recognizes games from the Library and Profiles.",
        ["Reabrir o que foi fechado"] = "Reopen what was closed", ["Ao devolver tudo, abre de novo os programas que o Turbo fechou."] = "When everything goes back, reopens the programs Turbo closed.",
        ["Encerrar o que não tem janela"] = "End what has no window", ["Vale só para os marcados com Fechar que continuarem rodando escondidos depois do pedido."] = "Only for those marked Close that keep running hidden after being asked.",
        ["Continua aberto: pode estar pedindo para salvar."] = "Still open: it may be asking you to save.",
        ["Continua em segundo plano. Marque \"Encerrar o que não tem janela\" para parar de vez."] = "Still in the background. Turn on \"End what has no window\" to stop it completely.",
        ["Plano de energia de desempenho ativado"] = "Performance power plan on", ["Plano de energia anterior restaurado"] = "Previous power plan restored",
        // Raio-X
        ["É a mudança mais visível que existe aqui: escolha a taxa maior nas configurações de vídeo."] = "It is the most visible change here: pick the higher rate in display settings.",
        ["Notebook na bateria"] = "Laptop on battery", ["Na bateria, CPU e GPU limitam a potência. Ligue na tomada para jogar."] = "On battery, the CPU and GPU limit power. Plug in to play.",
        ["Plano Economia de energia ativo"] = "Power saver plan active", ["Ele segura a frequência do processador. Use Equilibrado ou um plano de desempenho."] = "It holds the processor frequency down. Use Balanced or a performance plan.",
        ["Jogos atuais usam de 8 a 12 GB. Sem espaço, o Windows usa o disco e o jogo engasga. Feche programas na lista acima."] = "Current games use 8 to 12 GB. Without room, Windows uses the disk and the game stutters. Close programs in the list above.",
        ["Gravação em segundo plano ligada"] = "Background recording on", ["O Windows grava o jogo o tempo todo, usando o codificador da placa de vídeo. Desligue se não usa."] = "Windows records the game all the time, using the graphics card's encoder. Turn it off if you don't use it.",
        ["Gravação em segundo plano desligada"] = "Background recording off", ["Modo de Jogo do Windows desligado"] = "Windows Game Mode off", ["Ele segura o Windows Update e dá preferência ao jogo."] = "It holds back Windows Update and favors the game.", ["Modo de Jogo do Windows ligado"] = "Windows Game Mode on",
        ["Otimizações para jogos em janela desligadas"] = "Optimizations for windowed games off", ["Reduzem a latência de jogos DirectX 10 e 11 em janela ou sem bordas."] = "They reduce latency in DirectX 10 and 11 games in windowed or borderless mode.",
        ["Power Throttling desligado no Windows"] = "Power Throttling off in Windows", ["Assim o Windows ignora o modo de economia que o Turbo pede para os programas. A prioridade menor continua valendo."] = "So Windows ignores the efficiency mode Turbo requests for programs. The lower priority still applies.",
        ["Integridade de memória ligada"] = "Memory integrity on", ["Protege o Windows contra drivers maliciosos e custa alguns pontos percentuais em certos jogos. Recomendamos deixar ligada; alguns anti-cheats exigem."] = "Protects Windows against malicious drivers and costs a few percent in some games. We recommend keeping it on; some anti-cheats require it.",
        // Catálogo e Otimização inteligente
        ["Afeta principalmente processos em segundo plano; o jogo em foco já não é limitado. Benefício pequeno e variável. Com isto ligado, o Windows ignora o modo de economia (EcoQoS) que o Modo Turbo pede para os programas em segundo plano."] = "Mainly affects background processes; the game in focus isn't throttled already. Small, variable benefit. With this on, Windows ignores the efficiency mode (EcoQoS) that Turbo Mode requests for background programs.",
        ["Necessário para o DLSS Frame Generation. Fora disso, a própria Microsoft diz que não se deve esperar diferença significativa."] = "Required for DLSS Frame Generation. Otherwise, Microsoft itself says not to expect a significant difference.",
        ["A documentação da Microsoft diz que \"GPU Priority\" não é usado e que o MMCSS só vale para programas que se registram nele. Não há ganho comprovado em jogos; por isso não é recomendado por padrão."] = "Microsoft's documentation says \"GPU Priority\" is not used and that MMCSS only applies to programs that register with it. There is no proven gain in games, so it isn't recommended by default.",
        ["Não encontramos teste nem documento oficial que mostre ganho em jogos atuais. Fica disponível, mas não é recomendado por padrão."] = "We found no test or official document showing a gain in current games. It stays available, but isn't recommended by default.",
        ["Modo Turbo ligado"] = "Turbo Mode on", ["O Turbo vai devolver o plano de energia e os serviços ao ser desligado. Desligue-o antes de aplicar ajustes de energia."] = "Turbo will put the power plan and services back when turned off. Turn it off before applying power tweaks.",
        ["Plano de energia com o Turbo ligado"] = "Power plan with Turbo on", ["O Turbo vai devolver o plano anterior ao ser desligado e desfaria a troca. Desligue o Turbo antes."] = "Turbo will put the previous plan back when turned off and would undo the change. Turn Turbo off first.",
    };

    private static readonly (Regex Regex, Func<Match, string> Build)[] V4SystemPatterns =
    {
        P(@"^Monitor a (\d+) Hz, mas aceita (\d+) Hz$", m => $"Monitor at {m.Groups[1].Value} Hz, but it supports {m.Groups[2].Value} Hz"),
        P(@"^Monitor na taxa máxima \((\d+) Hz\)$", m => $"Monitor at its maximum rate ({m.Groups[1].Value} Hz)"),
        P(@"^Pouca memória livre: (\S+) de (\S+) GB$", m => $"Low free memory: {m.Groups[1].Value} of {m.Groups[2].Value} GB"),
        P(@"^Memória livre: (\S+) de (\S+) GB$", m => $"Free memory: {m.Groups[1].Value} of {m.Groups[2].Value} GB"),
        P(@"^Em economia: (\d+) programa\(s\)$", m => $"In efficiency mode: {m.Groups[1].Value} program(s)"),
        P(@"^Mantido: (.+) \(outro serviço depende dele\)$", m => $"Kept: {T(m, 1)} (another service depends on it)"),
        P(@"^(.+) continua aberto \(pode estar pedindo para salvar\)$", m => $"{m.Groups[1].Value} is still open (it may be asking you to save)"),
        P(@"^(.+) continua em segundo plano$", m => $"{m.Groups[1].Value} is still in the background"),
        P(@"^Plano de energia mantido: (.+)$", m => $"Power plan kept: {m.Groups[1].Value}"),
        P(@"^Religado: (.+)$", m => $"Started again: {m.Groups[1].Value}"),
        P(@"^Reaberto: (.+)$", m => $"Reopened: {m.Groups[1].Value}"),
        P(@"^Pendente: (.+)$", m => $"Pending: {m.Groups[1].Value}"),
    };
}
