using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    private static readonly (string Version, string Date, string[] Notes)[] PatchNotes =
    {
        ("v5.0.0", "26/12/2026", new[]
        {
            "Novo Otimizar agora: um botão no Início lê o PC, mostra uma lista curta de ajustes seguros e só aplica depois que você confirma. Antes cria e confere um ponto de restauração; no fim, lê o Windows de novo e mostra o que foi confirmado.",
            "Novo Desfazer tudo, no Histórico: usa os backups guardados para voltar os ajustes de uma vez e confere cada item. Arquivos apagados e aplicativos removidos não voltam, exceto o OneDrive, que é reinstalado quando está no backup.",
            "DNS, serviços desativados pela página Serviços e configurações de jogos continuam sendo desfeitos na página de cada um. O Desfazer tudo mostra o caminho.",
            "Taxa do monitor mais segura: ao trocar, o app pergunta se você quer manter e, sem resposta em 15 segundos, a taxa anterior volta sozinha.",
            "Visual único, bem escuro e com uma só cor de destaque. A escolha de temas saiu, e quem usava outro passa para este. O ícone do app também é novo.",
            "Modo Jogo: a pausa do SysMain agora vem desmarcada, com o mesmo aviso do Modo Turbo.",
            "Novo aviso quando o arquivo de paginação está desligado, com atalho para a configuração do Windows. O app não muda nada sozinho.",
            "A gravação em segundo plano agora é lida do mesmo jeito em todas as telas.",
            "Reversão mais confiável: chaves que já sumiram não travam mais o processo, e um backup ilegível é mantido e aparece como falha.",
        }),
        ("v4.0.0", "24/12/2026", new[]
        {
            "Interface refeita do zero: navegação lateral, fundo preto, medidores em traços, fonte nova e uma só ação principal por página.",
            "Overlay de FPS personalizável: modelos prontos, métricas e ordem, cores por limite, fonte, tamanho, fundo e posição por arrasto, com prévia na página.",
            "Overlay com atalhos globais, uma configuração para cada jogo, importar e exportar, e resumo das partidas para comparar. Continua sem injetar nada no jogo.",
            "Modo Turbo: mostra o que pesa em segundo plano, põe em economia ou fecha o que você escolher, pausa serviços e devolve tudo como estava, até depois de uma queda.",
            "Raio-X do jogo: aponta o que pode segurar o desempenho neste PC, como a taxa do monitor e a memória livre.",
            "Otimização mais honesta: dois ajustes de rede e multimídia sem ganho comprovado deixaram de ser recomendados. Continuam disponíveis.",
            "Modo Jogo não encerra mais à força um programa que ainda tem janela aberta.",
            "Convite do Discord atualizado: o link antigo tinha parado de funcionar.",
        }),
        ("v3.0.0", "23/12/2026", new[]
        {
            "O Qrztweaks agora é gratuito e de código aberto (licença MIT): todos os recursos liberados, sem chave, conta ou plano.",
            "Quem já tinha chave não precisa fazer nada: configurações, backups e histórico continuam iguais.",
            "Personalizar Windows ganhou busca e 13 opções novas, como nunca combinar janelas na barra, abas fora do Alt + Tab, drivers pelo Windows Update e detalhes técnicos na tela azul.",
            "Novo ajuste reversível: desligar a IA do Bloco de Notas e do Paint.",
            "DiskLens mais seguro: um arquivo grande demais para a Lixeira é preservado, em vez de apagado de vez, e locais protegidos aparecem marcados antes da limpeza.",
            "DiskLens não baixa mais arquivos que estão só no OneDrive nem conta links físicos como duplicados, e mostra quanto está marcado para limpar.",
            "Energia para notebooks: sair em modo economia devolve o brilho e o Wallpaper Engine, o painel abre mesmo com as preferências corrompidas e a inicialização do TranslucentTB só muda quando preciso.",
            "Drivers abre a página oficial do fabricante da sua placa de vídeo, e Imagens do Windows indica somente a ISO oficial da Microsoft.",
            "Site novo em qrztwk.pqueirozdev.com.br, com o código, a licença e como contribuir.",
        }),
        ("v2.7.0", "14/11/2026", new[]
        {
            "DiskLens integrado a Ferramentas → Utilitários e à busca Ctrl+K: descubra o que ocupa espaço no computador.",
            "Mapa visual navegável, pastas gigantes e arquivos grandes, com análise em segundo plano, progresso e cancelamento.",
            "Duplicados identificados pelo conteúdo com SHA-256 integral. Nenhum arquivo é marcado automaticamente e uma cópia por grupo fica preservada.",
            "Limpeza com revisão dos caminhos e envio à Lixeira, proteção de locais do sistema e revalidação dos arquivos antes de agir. O espaço só é liberado ao esvaziar a Lixeira.",
        }),
        ("v2.6.1", "14/11/2026", new[]
        {
            "Ferramentas → Utilitários inclui o painel completo de energia para notebooks, integrado ao aplicativo.",
            "Modos automático, desempenho e economia: troca entre tomada e bateria, limite de brilho a 70% com restauração e pausa/retomada do Wallpaper Engine.",
            "Barra transparente com TranslucentTB, notificações, inicialização com o Windows, atalho próprio e menu ao lado do relógio.",
            "O seletor rápido de planos continua disponível. As preferências da ferramenta anterior podem ser importadas e ficam salvas separadamente no Qrztweaks.",
        }),
        ("v2.6.0", "14/11/2026", new[]
        {
            "Visual renovado: superfícies grafite, azul suave, menos brilho e cantos mais discretos em todas as páginas.",
            "Início com números maiores de CPU, GPU e memória, barras compactas de uso e indicadores de saúde mais fáceis de consultar.",
            "Navegação mais limpa, sem brilho nas abas, com títulos e espaçamentos consistentes.",
            "Site escuro e mais curto, com download em destaque e páginas próprias para recursos e políticas de compra.",
        }),
        ("v2.5.0", "26/10/2026", new[]
        {
            "Tutorial da primeira abertura refeito: ele passeia pelas páginas de verdade, explica os riscos e como desfazer, e continua de onde parou se o app fechar no meio.",
            "Ajuda \"?\" nas funções avançadas: o que faz, quando usar, o benefício esperado, os riscos e como desfazer.",
            "Início com os cards Este PC (versão do Windows e espaço de cada disco) e Otimizações (modo ativo, última otimização, ajustes em vigor e backup para desfazer).",
            "Histórico mostra as execuções da Otimização inteligente e todas as outras alterações feitas pelo app, com o caminho para desfazer cada uma.",
            "Biblioteca com jogos da Riot (VALORANT, League of Legends), Battle.net, EA app e Xbox. Com um perfil, o Modo Jogo liga antes do jogo abrir, e as sessões de jogo ficam registradas.",
            "Laboratório com gráficos de FPS, frametime, CPU e GPU em cada resultado. O diagnóstico agora aponta travadas (frametime irregular) e placa de vídeo quente, e avisa quando o Windows está num HDD.",
            "Configurações: frequência do monitor ao vivo, avisos de sucesso e exportar/importar as preferências.",
            "Mais leve: o monitor para com a janela minimizada ou na bandeja, e o Laboratório e o stress test não travam mais a tela.",
            "Mais seguro: backups de NVIDIA, DNS, plano de energia e BIOS não se perdem se o app fechar no meio, bloquear o Windows Update pede confirmação e o log exportado sai sem dados pessoais.",
            "Correções: as preferências não são mais apagadas quando o arquivo está em uso por outra janela do app, e o Laboratório não declara ganho sem FPS medido.",
        }),
        ("v2.4.1", "21/10/2026", new[]
        {
            "O overlay de jogo agora fica por cima do jogo em tela cheia sem bordas, no monitor onde o jogo está, mesmo quando o jogo muda a resolução ao abrir.",
            "Quando o jogo está em tela cheia exclusiva (modo em que nenhuma janela aparece por cima), a página do Overlay avisa e explica como resolver.",
        }),
        ("v2.4.0", "21/10/2026", new[]
        {
            "Novo visual Aurora como padrão: preto azulado com brilho azul, cards de vidro fosco e botões azuis.",
            "Menu no topo: a barra lateral deu lugar a 5 abas (Início, Otimizar, Desempenho, Jogos e Ferramentas), com as páginas de cada uma logo abaixo.",
            "Menu da conta no canto direito, com Configurações, Licença, Atualizações, Novidades, Sobre, Tema e modo compacto.",
            "Ícones novos, de traço fino e arredondado, em todo o app.",
            "Início reformulado: saúde do PC com nota e indicadores reais, medidores de CPU, GPU e RAM, gráfico de carga de 1, 5 ou 15 minutos e acesso rápido.",
            "Nova página Saúde do hardware: vida útil e erros dos discos, desgaste da bateria, erros WHEA e reinícios do driver de vídeo, com relatório do PC em HTML.",
            "Nova página Stress test: testa CPU e memória e diz se o PC está estável, instável ou se o resultado é inconclusivo.",
            "Nova página Biblioteca: jogos da Steam, Epic, GOG, Ubisoft e adicionados à mão num só lugar.",
            "Novo Overlay de jogo com FPS medido de verdade, além de CPU, GPU e RAM, sem atrapalhar os cliques.",
            "Nova página Dispositivos: remove aparelhos fantasmas e libera portas COM reservadas sem dono, com backup e desfazer.",
        }),
        ("v2.3.0", "19/10/2026", new[]
        {
            "Novo visual Grafite ciano como padrão: grafite em degraus, destaque em ciano e botões principais preenchidos, no estilo dos apps de hardware.",
            "Início reformulado: números ao vivo com ícone e curva, faixas \"Desempenho\" e \"Acesso rápido\" e atalhos mais compactos.",
            "Cantos, espaçamentos e listas padronizados em todas as páginas; a Rede ficou mais limpa, sem caixas dentro de caixas.",
            "Interruptores e caixas de seleção no padrão do Windows 11, com foco visível pelo teclado também nos botões preenchidos.",
            "Cards do Início abrem pelo teclado (Tab, Enter e Espaço).",
            "Contraste revisado em todos os temas e intensidades de cor, inclusive ao passar o mouse e ao clicar.",
            "O monitor da barra lateral não redesenha com a janela minimizada ou na bandeja.",
            "O tema Grafite agora se chama Cinza; os demais temas e cores personalizadas continuam disponíveis em Configurações → Aparência.",
        }),
        ("v2.2.0", "18/10/2026", new[]
        {
            "Personalizar Windows ganhou 14 interruptores novos (Widgets, modo compacto, inicialização sem espera, pausar atualizações por até 1 ano, repetição de tecla sem atraso, Game Bar, tela cheia e outros) e a seção Jogos.",
            "Debloat com 7 etapas novas de privacidade (Cortana, notícias e interesses, feedback, coleta de escrita, Localizar meu dispositivo e apps em segundo plano). Todas podem ser revertidas.",
            "Presets de jogos para PUBG, THE FINALS, Marvel Rivals, Dead by Daylight, Overwatch 2, Rainbow Six Siege, Dota 2, Deadlock, Rust, Battlefield 6 e Escape from Tarkov.",
            "Travar arquivo: deixa a configuração do jogo somente leitura, para o jogo não desfazer o preset ao abrir.",
            "Perfil NVIDIA também pode ser aplicado só em um jogo, no perfil que o driver já tem para ele.",
            "Avisos na Visão geral: ajustes que o Windows desfez (com botão Reaplicar), taxa de atualização do monitor abaixo do máximo e relógio do Windows errado.",
            "Nova categoria de limpeza: cache de shaders da placa de vídeo (desmarcada por padrão).",
            "Minimizar para a bandeja, em Configurações.",
            "Enquanto uma otimização roda, o Windows adia o desligamento e mostra o motivo; a instalação limpa de driver continua reiniciando o PC.",
            "Tentar de novo só as etapas que falharam, no fim de uma otimização.",
            "Corrigido: o histórico de atividade mostrava linhas internas do script e textos sem tradução para inglês.",
        }),
        ("v2.1.0", "11/10/2026", new[]
        {
            "Novo visual: tema Azul meia-noite (preto, branco e azul) como padrão, ícone azul e barra lateral em categorias recolhíveis, com o monitor ao vivo e a licença no rodapé.",
            "Início mais limpo: estado do PC com nota de saúde e indicadores reais (temperaturas, saúde, estabilidade e drivers), números ao vivo de processador, memória, placa de vídeo e rede e atalhos.",
            "Nova página Meu PC: especificações lidas na hora (processador, placa de vídeo e driver, memória, placa-mãe e BIOS, sistema, rede e armazenamento) e Copiar resumo para o suporte.",
            "Gráficos com curva suave e valor ao passar o mouse, histórico em linha do tempo, abas segmentadas e animações mais curtas.",
            "Com o app em português, páginas e recursos têm nomes em português: Otimização inteligente, Laboratório de desempenho, Assistente de BIOS e Novidades.",
            "Seu tema atual continua valendo; o Início oferece uma vez o novo tema Azul meia-noite.",
            "Correções: o modo demonstração abre o Início, o Meu PC e as Configurações, e o texto dos botões fica legível nos temas claros.",
        }),
        ("v2.0.0", "10/10/2026", new[]
        {
            "Otimização inteligente: analisa o PC, lê o estado de cada ajuste e recomenda pelo objetivo (jogos competitivos, notebook, programação, uso diário ou personalizado), com risco, reversão e evidência de cada item.",
            "Depois de aplicar, o estado é lido de novo no Windows: um ajuste só aparece como concluído quando a mudança é confirmada.",
            "Laboratório de desempenho: FPS médio, mínimo, 1% low, 0,1% low e frametime P95/P99 pelo PresentMon, sensores a cada segundo, histórico, comparação antes/depois e exportação em CSV, JSON e PDF.",
            "Laboratório de otimização: testa um ajuste por vez com várias gravações; diferenças pequenas aparecem como sem diferença comprovada.",
            "Diagnóstico inteligente com evidências e grau de confiança, tela inicial com alertas e ações rápidas, modo compacto para segundo monitor e perfis por jogo.",
            "Segurança: atualizações com hash assinado, exclusões amplas do Defender recusadas, BIOS validada antes de gravar e aviso de operação interrompida.",
            "Modo demonstração sem licença (só leitura) e pedido de transferência para quem trocou de PC ou reinstalou o Windows.",
        }),
        ("v1.10.4", "10/10/2026", new[]
        {
            "Executável e identificação do aplicativo no Windows atualizados para Qrztweaks, mantendo licenças, backups e atalhos antigos compatíveis.",
            "Novo ícone violeta com a letra Q e detalhe de raio no app, no instalador e no site.",
            "Revisão dos avisos e textos que ainda usavam o nome antigo.",
        }),
        ("v1.10.3", "10/10/2026", new[]
        {
            "Modo Jogo preserva os itens que não puderam ser restaurados e permite tentar novamente, sem informar sucesso indevido.",
            "Estado de recuperação salvo antes das alterações, com gravação atômica da sessão.",
            "Histórico com lista virtualizada, busca mais leve e atualização automática de novos registros.",
            "Indicadores de restauração pendente, busca adaptável à largura e níveis de atividade destacados.",
            "Corrigida a validação dos planos de otimização em notebooks nos testes de publicação.",
        }),
        ("v1.10.2", "10/10/2026", new[]
        {
            "Modo Jogo preserva os itens que não puderam ser restaurados e permite tentar novamente, sem informar sucesso indevido.",
            "Estado de recuperação salvo antes das alterações, com gravação atômica da sessão.",
            "Histórico com lista virtualizada, busca mais leve e atualização automática de novos registros.",
            "Indicadores de restauração pendente, busca adaptável à largura e níveis de atividade destacados.",
        }),
        ("v1.10.1", "05/10/2026", new[]
        {
            "Assistente de BIOS agora lê os valores atuais pelo SCEWIN escolhido pelo usuário, sem gravar alterações na BIOS, e mostra o nome exato da opção, o valor e as opções disponíveis.",
            "Banco de perfis e caminhos da BIOS com atualizações assinadas, sem precisar atualizar o aplicativo para receber novos perfis.",
            "Leituras da BIOS salvas entre aberturas e invalidadas quando a placa ou a versão da BIOS muda; a nota de otimização passa a considerar os valores lidos.",
            "Corrigida a verificação de assinaturas do Windows quando o aplicativo é iniciado pelo PowerShell 7.",
        }),
        ("v1.10.0", "05/10/2026", new[]
        {
            "Novo Assistente de BIOS (Sistema): detecta placa-mãe, BIOS, processador, memória e placa de vídeo e mostra o que conferir ou mudar na BIOS, com caminho, risco, impacto térmico e como desfazer. Nada é alterado automaticamente.",
            "Presets Seguro, Desempenho e Competitivo e uma nota de otimização que só conta o que tem evidência: detectado, inferido ou conferido por você na BIOS.",
            "Verificação da versão da BIOS pelo site oficial da fabricante (ASUS), analisador de memória (canais, XMP, slots), monitor de sensores e comparação antes/depois com CSV do PresentMon ou CapFrameX.",
            "Primeiro perfil completo: ASUS TUF GAMING B460M-PLUS com Intel Core i7-10700F, com os caminhos do manual oficial da ASUS.",
        }),
        ("v1.9.2", "05/10/2026", new[]
        {
            "O site oficial agora é qrztwk.pqueirozdev.com.br. Os links de compra e suporte do aplicativo usam o novo endereço.",
        }),
        ("v1.9.1", "05/10/2026", new[]
        {
            "O PQueiroz Optimizer agora se chama Qrztweaks, com logo nova. Licenças, configurações e backups continuam valendo.",
            "O instalador passa a se chamar Qrztweaks-Setup e troca os atalhos antigos pelos novos.",
        }),
        ("v1.9.0", "05/10/2026", new[]
        {
            "Novos planos: Base (R$ 15/mês), Intermediário (R$ 25/mês), Avançado (R$ 29,99/mês, app completo) e Vitalício (R$ 59,99, para sempre). Chaves Mensal já emitidas continuam com o app completo.",
            "Páginas fora do plano mostram o que falta e um botão de upgrade; Histórico e Pontos de restauração ficam liberados em todos os planos.",
            "Configurações → Minha licença mostra o que o plano libera e um botão de upgrade para cada plano acima do seu.",
            "Personalizar Windows → Efeitos visuais: as Opções de desempenho do Windows dentro do app, com \"Melhor desempenho\", \"Melhor aparência\" e um interruptor por efeito.",
            "A abertura agora aparece sozinha: a janela principal só surge quando a animação termina.",
            "Corrigido o modo translúcido, que não era aplicado ao abrir o app.",
        }),
        ("v1.8.18", "04/10/2026", new[]
        {
            "Corrigido o layout espremido numa coluna estreita, com cartões cortados, na janela normal e maximizada.",
            "Janela maximizada não passa mais por trás da barra de tarefas: a barra de status volta a aparecer, inclusive com dois monitores.",
            "Painel inicial: os cartões ficam lado a lado em telas largas e empilham só quando falta espaço.",
        }),
        ("v1.8.17", "04/10/2026", new[]
        {
            "Otimizações reformuladas: novos ajustes (gravação de jogos em segundo plano, Modo de Jogo, transparência, experiências personalizadas), valores de latência corrigidos e remoção de ações que mais atrapalhavam do que ajudavam.",
            "As otimizações agora aplicam o plano de energia Qrz no lugar do Desempenho Máximo; reverter volta ao plano anterior.",
            "Tela cheia corrigida: a janela maximizada respeita a barra de tarefas, sem bordas cortadas, e o conteúdo fica centralizado em telas largas.",
            "Corrigido o erro ao ligar/desligar grupos em Serviços e interruptores de Aplicativos e Personalizar Windows que podiam fechar o app.",
            "Proteção contra Adulteração detectada: o interruptor do Defender explica o motivo e abre a Segurança do Windows.",
            "Inicialização: apps da Microsoft Store aparecem e podem ser desligados; o botão de abrir as configurações do Windows voltou a funcionar.",
            "Correções de permissão na pasta de atualizações, na limpeza de cache de shaders e na restauração de serviços.",
        }),
        ("v1.8.16", "04/10/2026", new[]
        {
            "Interruptores: a animação aparece sempre, e a página não trava nem volta ao topo ao ligar/desligar em Aparência, Personalizar Windows, Serviços, Aplicativos e Inicialização.",
            "Personalizar Windows e Aplicativos aplicam as mudanças em segundo plano, sem congelar a tela.",
            "Nova tela de execução das otimizações: porcentagem real, etapa atual e quantas faltam.",
            "Nova aba \"Etapas\" mostra o que já foi feito, o que está em andamento e o que falta; o registro detalhado fica em outra aba, sem visual de terminal.",
        }),
        ("v1.8.15", "04/10/2026", new[]
        {
            "Removido o idioma espanhol: o app volta a ter português e inglês. Quem usava espanhol passa a ver o app em português.",
        }),
        ("v1.8.14", "04/10/2026", new[]
        {
            "Nova página Personalizar Windows: 24 preferências com liga/desliga aplicadas na hora, como barra de tarefas à esquerda, botão Finalizar tarefa, extensões de arquivo, menu de contexto clássico, Num Lock e aceleração do mouse.",
            "Cada ajuste da revisão mostra o risco (Seguro, Moderado ou Arriscado), e os que não se aplicam a este PC (placa de vídeo, Windows 11, desktop) ficam ocultos.",
            "Histórico: agora dá para desfazer um ajuste de cada vez, sem reverter os outros.",
            "Novos ajustes: desligar o Recall e o Click To Do, a hibernação, a inicialização rápida, os apps da Store em segundo plano e o ULPS de placas AMD.",
            "Limpeza ampliada: sobras do Windows Update, cache de entrega, relatórios de erro, despejos de travamento e lixeira, com o tamanho de cada um antes de limpar.",
            "Tarefas agendadas: executar, parar e excluir (só as de programas) direto na página Inicialização.",
            "Novo idioma: espanhol.",
            "Abertura nova, com logo animado, nome letra a letra e anel de progresso.",
        }),
        ("v1.8.13", "04/10/2026", new[]
        {
            "Ao ligar a janela translúcida, o app agora liga também os efeitos de transparência do Windows, avisando antes que a mudança vale para o sistema todo.",
        }),
        ("v1.8.12", "04/10/2026", new[]
        {
            "Dois temas novos: Areia, claro e com tom quente, menos ofuscante que o Claro; e Ameixa, escuro com tom vinho.",
            "Janela translúcida: quando os efeitos de transparência do Windows estão desligados, Configurações → Aparência avisa e abre a opção certa; ao ligá-los, o app fica translúcido na hora.",
            "O tema Automático agora acompanha a troca de claro/escuro do Windows sem precisar reabrir o app.",
        }),
        ("v1.8.11", "04/10/2026", new[]
        {
            "Visual mais limpo: saíram os gradientes, os brilhos e o fundo animado, e os cartões ficaram planos, sem sombra e sem subir ao passar o mouse.",
            "Ícones novos e exclusivos para cada otimização; SFC, DISM, CHKDSK e Reparar agora têm cada um o seu.",
            "Tamanhos de texto padronizados e cabeçalho das páginas mais compacto, deixando mais espaço para o conteúdo.",
            "Nova opção em Configurações → Aparência: janela translúcida, com o fundo desfocado do Windows 11 (requer a versão 22H2 ou mais nova).",
        }),
        ("v1.8.10", "03/10/2026", new[]
        {
            "O atualizador agora usa um feed público de releases como fallback quando a API do GitHub atinge o limite de requisições, evitando que novas versões deixem de aparecer.",
        }),
        ("v1.8.9", "03/10/2026", new[]
        {
            "Versão do aplicativo sincronizada com o instalador e com o mecanismo de atualizações para garantir que a nova build seja reconhecida corretamente.",
        }),
        ("v1.8.8", "03/10/2026", new[]
        {
            "A Central de diagnóstico agora é o único acesso principal aos diagnósticos, evitando duas funções com o mesmo nome e mantendo todas as verificações em um só lugar.",
        }),
        ("v1.8.7", "03/10/2026", new[]
        {
            "Nova Central de diagnóstico com verificações de sistema, drivers, serviços, rede, Bluetooth e integridade do Windows.",
            "Saúde do PC com atalhos clicáveis para abrir diretamente os componentes e reparos relacionados.",
            "Histórico de atividade com busca, filtros por resultado, cores e mensagens técnicas disponíveis ao passar o mouse.",
            "Correções com categorias fixas, ordenação por uso ou segurança, descrições recolhíveis e cartões mais compactos.",
        }),
        ("v1.8.6", "03/10/2026", new[]
        {
            "Aviso de atualização redesenhado: versão atual e nova, novidades em cartões, selo de download seguro e ações mais claras para atualizar ou continuar depois.",
            "Página Correções com busca rápida, filtro por categoria e cartões mais destacados para encontrar e executar reparos com menos cliques.",
        }),
        ("v1.8.5", "03/10/2026", new[]
        {
            "VALORANT nas configurações dos jogos, com dois perfis: Otimizado (o máximo de FPS) e Qrz (a configuração usada pelo Qrz). Sensibilidade, mira, teclas e volume continuam os seus, e o original volta com um clique.",
            "Nova correção de Bluetooth em Correções: identifica o adaptador físico, restaura o rádio e os serviços de descoberta, recarrega o dispositivo e instala o driver oficial do TP-Link UB500 somente quando esse modelo é detectado.",
        }),
        ("v1.8.3", "03/10/2026", new[]
        {
            "Corrigido o fechamento do app ao ligar ou desligar grupos em Serviços enquanto outra ação estava em andamento.",
            "As etiquetas ao lado dos interruptores agora dizem o estado do próprio ajuste (Aplicado ou Padrão), sem contradizer o interruptor.",
            "Nova otimização \"Avançada sem parar serviços\" e nova aba Serviços → Estado dos serviços, com a verificação da 2ª etapa (PcaSvc, DPS, DiagTrack, SysMain e EventLog) e botões para iniciar ou parar.",
            "Aparência: 4 temas novos (Claro, Grafite, Oceano e Floresta) e escolha da cor principal e secundária, com amostras ou um código de cor próprio.",
            "Se o app abrir sem permissão de administrador, ele se reabre pedindo o UAC; itens de inicialização protegidos pelo Windows agora explicam o motivo e abrem a tela certa.",
            "As animações dos interruptores aparecem de verdade (a página não é mais redesenhada no meio delas), com um pulso de brilho ao ligar.",
            "Nova janela de atualização com as novidades da versão, o progresso do download e os botões Atualizar agora e Depois.",
        }),
        ("v1.8.2", "03/10/2026", new[]
        {
            "Corrigido o interruptor que aparecia desligado quando estava ligado (acontecia quando uma ação falhava e o interruptor voltava ao estado anterior, como em Serviços).",
            "Animações novas nos controles: o interruptor desliza com um leve quique, a caixa de seleção desenha o ✓ e os botões afundam e voltam suavemente ao clicar.",
        }),
        ("v1.8.1", "03/10/2026", new[]
        {
            "Abertura até 5 vezes mais rápida: a Visão geral fica pronta em menos de 1 segundo (antes, cerca de 4). As informações do sistema agora são lidas direto do Windows, sem PowerShell.",
            "Nova tela de abertura, que acompanha o tema e mostra cada etapa do carregamento, e entrada mais rápida da interface.",
            "Corrigido o aviso de erro que aparecia durante o tutorial ao destacar um item da tela.",
        }),
        ("v1.8.0", "03/10/2026", new[]
        {
            "Nova página Modo Jogo: fecha programas em segundo plano, pausa serviços (Windows Update, indexação, telemetria) e ativa o plano de desempenho enquanto você joga; ao desativar, tudo volta como estava.",
            "Plano de energia Qrz: plano de baixa latência instalado e ativado em um clique, com volta ao plano anterior.",
            "Perfis de jogos: placa de vídeo dedicada, sem otimizações de tela cheia e prioridade de CPU alta sempre que o jogo abrir.",
            "Liberar memória em espera, menos processos svchost e instalação de runtimes (Visual C++, DirectX, .NET, XNA) pelo winget.",
            "Nova página Rede: teste de velocidade com ping, jitter e perda de pacotes, troca de DNS com medição, ajustes de latência reversíveis e reparos (DNS, relógio e reset).",
            "Monitor ao vivo: CPU, GPU, RAM e ping na barra lateral e gráficos em tempo real na visão geral.",
            "Ryzen X3D com dois CCDs: as otimizações mantêm a Game Bar e o plano Equilibrado, necessários para o jogo usar o 3D V-Cache, e o Modo Jogo mostra o que falta (driver de chipset, Game Bar, plano).",
            "Editor de BIOS pelo SCEWIN (BIOS AMI): leitura de todas as configurações, busca, recomendações seguras (Above 4G, Resizable BAR, Spread Spectrum), gravação só do que mudou e restauração da cópia original.",
            "Perfil NVIDIA para jogos gravado direto no driver (gerenciamento de energia, baixa latência, filtragem de textura, otimização segmentada, V-Sync e cache de sombreador), com restauração.",
            "Instalação limpa de driver com o DDU: ponto de restauração, remoção do driver atual, reinício e o instalador novo abre sozinho no próximo logon.",
            "Configurações dos jogos: presets competitivos para Fortnite, Apex Legends, Counter-Strike 2 e Rocket League, com cópia do arquivo original.",
            "Windows Defender: exclusão das pastas dos jogos e liga/desliga da proteção em tempo real.",
            "Visual novo: fundo aurora animado, cartões de vidro com borda em gradiente que sobem ao passar o mouse, botões com brilho, interruptores, abas, entrada em cascata e anel de saúde animado.",
            "Busca rápida (Ctrl+K) para abrir qualquer página ou recurso, e notificações no canto da tela ao concluir cada ação.",
            "Tutorial na primeira abertura: um tour guiado destaca cada área do app, e Recursos, Modo Jogo, Rede, Serviços e BIOS têm um tutorial curto na primeira visita. Reveja em Configurações → Tutoriais.",
            "Nova página Recursos: verificação de corrupção (ChkDsk, SFC e DISM), runtimes, reinstalação limpa do driver, atalhos do Windows, downloads recomendados e ferramentas de benchmark.",
            "Nova página Correções: 13 reparos rápidos para Windows Update, Loja, ícones, Explorer, áudio, pesquisa, impressão, relógio, DNS, rede, shaders, planos de energia e WinSxS.",
            "Novas páginas Pontos de restauração (criar com nome, etiquetas e cor, e restaurar), Serviços (8 grupos com estado original guardado) e Apps (Discord, Spotify e navegadores sem disputar a GPU, e desinstalador).",
            "BIOS por grupos (memória XMP/EXPO, Resizable BAR, Spread Spectrum, PBO, C-States e virtualização), passo a passo para ASUS e ASRock e aviso em notebooks. Win32 Priority com 6 níveis no Modo Jogo.",
            "Interface redesenhada: Visão geral com cartão de saúde e ação principal, métricas com gráficos reais, menu organizado por categorias, última atividade na barra inferior e grades que se ajustam a telas menores.",
            "Aparência em Configurações: tema Escuro, OLED ou Automático, intensidade do roxo, densidade, tamanho dos cards, animações e pré-visualização ao vivo.",
        }),
        ("v1.7.2", "30/09/2026", new[]
        {
            "A animação de abertura agora aparece também em PCs com os efeitos visuais do Windows reduzidos (como após a otimização do próprio app).",
        }),
        ("v1.7.1", "30/09/2026", new[]
        {
            "Animação de abertura: o logo aparece e a interface entra suavemente.",
            "Configurações → Atualizações: mostra a versão instalada e verifica novas versões na hora, com instalação em um clique.",
        }),
        ("v1.7.0", "29/09/2026", new[]
        {
            "Planos Mensal e Vitalício: o plano vem na chave e aparece no rodapé e em Configurações → Minha licença.",
            "Minha licença mostra titular, plano, validade e ID do computador, com atalhos para renovar, ativar outra chave e pedir suporte.",
            "Renovar pelo Discord: copia o pedido de renovação e abre o servidor; é só abrir um ticket e pagar via Pix.",
            "\"Quero o Vitalício\" gera o pedido de upgrade com o plano desejado.",
        }),
        ("v1.6.0", "29/09/2026", new[]
        {
            "Licença perto de vencer: o painel avisa nos últimos 7 dias, com \"Copiar pedido de renovação\" e \"Ativar nova chave\".",
            "Licença vencida ou recusada: a tela de ativação explica o motivo e já gera o pedido de renovação com o titular.",
            "Chaves revogadas pelo suporte deixam de funcionar ao abrir o aplicativo com internet.",
            "Atrasar o relógio do Windows não estende mais licenças com validade; a hora da internet corrige relógios adiantados.",
            "Os campos da chave e do ID na tela de ativação não cortam mais o texto.",
        }),
        ("v1.5.0", "28/09/2026", new[]
        {
            "Nova página Inicialização no estilo do Autoruns: itens de logon, tarefas agendadas e serviços, com editor, assinatura digital verificada e liga/desliga reversível.",
            "Atalho de modo de energia na Área de Trabalho (Ferramentas): troca entre eficiência, equilibrado e desempenho sem pedir administrador — ideal para notebooks.",
            "Operações longas podem ser canceladas, e erros inesperados não fecham mais o aplicativo.",
            "Painel: discos grandes não aparecem mais com 0% livre, e a memória mostra o valor instalado (16 GB, não 15,9 GB).",
            "Remoção de aplicativos: tarefas de telemetria ausentes no Windows 11 não interrompem mais a etapa, e o OneDrive é removido de verdade no Windows 11.",
            "Versão Padrão: mantém um plano de energia de desempenho já ativo, recria o Alto Desempenho quando apagado e a limpeza de disco agora limpa de fato.",
            "A revisão de ajustes mostra o que tem backup, o que não é reversível e o que é ação pontual; a análise ficou colorida e mais precisa.",
            "Ativação mais fácil: \"Copiar pedido\" gera a mensagem com o ID do computador, e a chave copiada é colada sozinha.",
        }),
        ("v1.4.0", "24/09/2026", new[]
        {
            "Análise do PC mostra placa-mãe, BIOS, memória (XMP/EXPO e dual channel), temperatura e Integridade de Memória.",
            "Nova medição de latência DPC e interrupções na análise e no benchmark, com comparação antes → depois.",
            "Versão Avançada ativa o modo MSI na placa de vídeo (reversível).",
            "Efeitos visuais e precisão do ponteiro agora são aplicados na hora; antes só mudavam o registro.",
            "Serviços já removidos do Windows não geram mais falha, e o plano Desempenho Máximo não é mais duplicado.",
            "O aplicativo abre uma única vez: clicar de novo traz a janela já aberta para frente.",
        }),
        ("v1.3.0", "23/09/2026", new[]
        {
            "Todo o aplicativo agora muda de idioma, incluindo mensagens e a saída das operações.",
            "Saída completa das operações ao vivo, com cores, contadores e botão para copiar o resultado.",
            "Nova página Inicialização do Windows para ativar e desativar programas que abrem com o PC.",
            "Corrige a Versão Avançada, que apagava configurações do agendador multimídia; nova ferramenta Reparar Configurações do Windows.",
            "Novos ajustes reversíveis: anúncios e aplicativos automáticos, Delivery Optimization, jogos em janela, Power Throttling, ID de publicidade, Bing, histórico de atividades e Copilot.",
            "SFC, DISM e CHKDSK exibem a saída corretamente; benchmark de disco usa o winsat (sem cache).",
        }),
        ("v1.2.0", "23/09/2026", new[]
        {
            "Visual novo: tema escuro/claro redesenhado, ícones na navegação e painel com pontuação de saúde.",
            "Atualização automática verificada por SHA256; o aplicativo reabre sozinho ao terminar.",
            "Backups de reversão protegidos contra alteração por outros usuários do Windows.",
            "Rodar várias otimizações seguidas agora reverte para o estado original.",
            "TRIM só em SSDs, GPU Scheduling só em placas compatíveis e SysMain preservado em HDs.",
            "Ponto de restauração criado mesmo quando o Windows já criou um nas últimas 24h.",
            "Licença vinculada ao ID do Windows (chaves antigas continuam válidas).",
        }),
        ("v1.1.1", "17/09/2026", new[]
        {
            "Ativação por chave assinada vinculada ao computador.",
            "Plano de energia com nome Qrztweaks.",
            "Redução de latência para mouse, teclado e USB.",
            "Melhorias nas políticas avançadas de privacidade e desempenho.",
        }),
        ("v1.0.5", "16/09/2026", new[]
        {
            "Modo Avançado com políticas de privacidade e desempenho.",
            "Backups, histórico e reversão de alterações.",
            "Verificação de atualização ao abrir o aplicativo.",
        }),
    };

    private void ShowPatchNotes()
    {
        PageTitle.Text = "Novidades"; PageBadge.Visibility = Visibility.Visible; PageBadgeText.Text = "Versão atual " + AppVersion;
        var root = new StackPanel();
        var (version, date, latest) = PatchNotes[0];

        // A versão mais recente aberta: número e data numa coluna, novidades na outra
        var open = new Grid();
        open.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        open.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var number = Text(version, 20, "TextBrush", FontWeights.Medium);
        number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); number.Tag = Translator.SystemDataTag;
        var when = Text(date, 13, "MutedBrush"); when.Margin = new Thickness(0, 4, 0, 10);
        var pill = Pill("Mais recente", "Success"); pill.HorizontalAlignment = HorizontalAlignment.Left;
        open.Children.Add(new StackPanel { Children = { number, when, pill } });
        var notes = NotesList(latest); Grid.SetColumn(notes, 1); open.Children.Add(notes);
        var card = HomeCard(open); card.Padding = new Thickness(AppearanceService.Space(24));
        root.Children.Add(card);

        // As anteriores fechadas; o texto só é montado quando a versão é aberta
        var title = GroupTitle("Versões anteriores"); title.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(12));
        root.Children.Add(title);
        root.Children.Add(RowList(PatchNotes.Skip(1).Select(n => OlderVersion(n.Version, n.Date, n.Notes))));
        ContentHost.Children.Clear(); ContentHost.Children.Add(ReadingColumn(root, 760));
    }

    /// <summary>Novidades em lista, com no máximo uns 70 caracteres por linha.</summary>
    private static StackPanel NotesList(string[] notes)
    {
        var list = new StackPanel { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var note in notes)
        {
            var text = Text(note, 13, "TextSecondaryBrush", wrap: true);
            text.LineHeight = 20; text.Margin = new Thickness(0, 0, 0, 10);
            list.Children.Add(text);
        }
        return list;
    }

    private static Expander OlderVersion(string version, string date, string[] notes)
    {
        var number = Text(version, 14, "TextBrush", FontWeights.Medium); number.Width = 100;
        number.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); number.Tag = Translator.SystemDataTag;
        var when = Text(date, 13, "MutedBrush"); when.Width = 100;
        var count = Text(string.Format(Translator.Tr("{0} novidades"), notes.Length), 13, "MutedBrush");
        var row = new Expander { Header = new StackPanel { Orientation = Orientation.Horizontal, Children = { number, when, count } }, Padding = new Thickness(0, 8, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(row, version);
        row.Expanded += (_, _) => row.Content ??= NotesList(notes);
        return row;
    }

    private void ShowBios()
    {
        PageTitle.Text = "Editor de BIOS"; PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();

        // O botão principal desta página fica no editor (marcar os grupos); reiniciar é um caminho à parte
        var open = IconButton(Glyphs.Refresh, "Reiniciar na BIOS/UEFI");
        open.Click += (_, _) =>
        {
            var answer = Msg(
                "O computador será reiniciado AGORA e abrirá diretamente as configurações de firmware (BIOS/UEFI).\n\nSalve seus trabalhos e feche outros programas antes de continuar.\n\nDeseja reiniciar agora?",
                "Reiniciar na BIOS/UEFI", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
            if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento terminar antes de reiniciar."; return; }
            try
            {
                _log.Write("INFO", "Reinício para a BIOS/UEFI solicitado pelo usuário.");
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /fw /t 5") { UseShellExecute = true, CreateNoWindow = true });
            }
            catch (Exception ex) { Msg("Não foi possível reiniciar na BIOS: " + ex.Message, "BIOS / UEFI", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        root.Children.Add(HomeCard(ActionRow(Glyphs.Chip, "Assistente seguro de BIOS",
            "Ajuste a BIOS pelo Windows com o editor abaixo (SCEWIN) ou reinicie direto na BIOS para fazer à mão. Os ajustes que costumam trazer ganho real estão listados no fim da página.", open), "HeroBrush"));
        var editor = BiosEditorCard(); editor.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        root.Children.Add(editor);

        var tips = GroupTitle("O que costuma trazer ganho real"); tips.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(12));
        root.Children.Add(tips);
        root.Children.Add(RowList(new UIElement[]
        {
            BenchRow(Glyphs.Memory, "XMP / EXPO", "Faz a memória rodar na velocidade anunciada. Costuma dar o maior ganho em jogos."),
            BenchRow(Glyphs.Monitor, "Resizable BAR", "Permite à placa de vídeo acessar toda a VRAM de uma vez. Exige CSM desativado."),
            BenchRow(Glyphs.Speed, "Modo de energia", "Mantenha C-States habilitados em notebooks; em desktops, o perfil padrão da placa já é bom."),
            BenchRow(Glyphs.Shield, "Atualização de BIOS", "Use apenas o atualizador oficial da fabricante e nunca desligue o PC durante o processo."),
        }));
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
    }

    #region About Page
    private const string AuthorSiteUrl = "https://pqueirozdev.com.br/";

    private void ShowAbout()
    {
        PageTitle.Text = _loc.T("Sobre", "About");
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();

        var hero = new DockPanel();
        var logo = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(12), VerticalAlignment = VerticalAlignment.Top };
        // O logo já tem o próprio bloco arredondado; o fundo de destaque só aparece se a imagem não carregar
        try { logo.Child = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Qrztweaks;component/Assets/app.png")), Width = 56, Height = 56 }; }
        catch (Exception ex) when (ex is System.IO.IOException or UriFormatException) { logo.SetResourceReference(Border.BackgroundProperty, "CardInsetBrush"); logo.Child = GlyphIcon(Glyphs.Lightning, 24, "AccentBrush"); }
        DockPanel.SetDock(logo, Dock.Left); hero.Children.Add(logo);
        var heroText = new StackPanel { Margin = new Thickness(20, 0, 0, 0), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var name = Text("Qrztweaks", 24, "TextBrush", FontWeights.SemiBold); name.Tag = Translator.SystemDataTag;
        heroText.Children.Add(name);
        var line = Text(AppVersion + " · " + _loc.T("Desenvolvido por Pedro Queiroz", "Developed by Pedro Queiroz"), 13, "MutedBrush", wrap: true);
        line.Tag = Translator.SystemDataTag; line.Margin = new Thickness(0, 2, 0, 12);
        heroText.Children.Add(line);
        var desc = Text(_loc.T(
            "Otimização, manutenção e gerenciamento do Windows em um só lugar, com revisão de cada ajuste antes de aplicar, backup automático e reversão com um clique.",
            "Windows optimization, maintenance and management in one place: every change is reviewed before applying, with automatic backup and one-click restore."), 13, "TextSecondaryBrush", wrap: true);
        desc.LineHeight = 20; desc.Tag = Translator.SystemDataTag;
        heroText.Children.Add(desc);
        hero.Children.Add(heroText);
        var heroCard = HomeCard(hero, "HeroBrush"); heroCard.Padding = new Thickness(AppearanceService.Space(24));
        root.Children.Add(heroCard);

        var facts = RowList(new UIElement[]
        {
            BenchRow(Glyphs.Shield, _loc.T("Segurança", "Safety"), _loc.T("Ponto de restauração e backup antes de cada ajuste", "Restore point and backup before every change")),
            BenchRow(Glyphs.Check, _loc.T("Transparência", "Transparency"), _loc.T("Você escolhe item por item o que aplicar", "You choose exactly what to apply")),
            BenchRow(Glyphs.Download, _loc.T("Atualizações", "Updates"), _loc.T("Instalador verificado por SHA256", "SHA256-verified installer")),
        });
        facts.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        root.Children.Add(facts);

        var site = IconButton(Glyphs.OpenInNew, _loc.T("Visitar site", "Visit website"));
        site.Click += (_, _) => OpenAuthorSite();
        var service = HomeCard(BenchRow(null, _loc.T("Precisa de um serviço ou automação?", "Need a service or automation?"), AuthorSiteUrl, site));
        service.Padding = new Thickness(AppearanceService.Space(20), AppearanceService.Space(4), AppearanceService.Space(20), AppearanceService.Space(4));
        service.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        root.Children.Add(service);

        var disclaimer = Text(_loc.T(
            "Remoções de arquivos e aplicativos não são desfeitas pelo backup de configurações; consulte os detalhes antes de aplicar.",
            "File and app removals cannot be undone by the configuration backup; review the details before applying."), 13, "MutedBrush", wrap: true);
        disclaimer.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        root.Children.Add(disclaimer);

        ContentHost.Children.Clear();
        ContentHost.Children.Add(ReadingColumn(root, 760));
    }

    private void OpenAuthorSite() => OpenUrl(AuthorSiteUrl);
    #endregion
}
