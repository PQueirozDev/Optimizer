# Changelog

As notas completas de cada versão aparecem no app (Novidades) e nas releases do GitHub.

## 5.0.0 (26/12/2026): Otimizar agora, Desfazer tudo e visual único

- Novo Otimizar agora: um botão no Início lê o PC, mostra uma lista curta de ajustes seguros e só aplica depois que você confirma. Antes cria e confere um ponto de restauração; no fim, lê o Windows de novo e mostra o que foi confirmado.
- Novo Desfazer tudo, no Histórico: usa os backups guardados para voltar os ajustes de uma vez e confere cada item. Arquivos apagados e aplicativos removidos não voltam, exceto o OneDrive, que é reinstalado quando está no backup.
- DNS, serviços desativados pela página Serviços e configurações de jogos continuam sendo desfeitos na página de cada um. O Desfazer tudo mostra o caminho.
- Taxa do monitor mais segura: ao trocar, o app pergunta se você quer manter e, sem resposta em 15 segundos, a taxa anterior volta sozinha.
- Visual único, bem escuro e com uma só cor de destaque. A escolha de temas saiu, e quem usava outro passa para este. O ícone do app também é novo.
- Modo Jogo: a pausa do SysMain agora vem desmarcada, com o mesmo aviso do Modo Turbo.
- Novo aviso quando o arquivo de paginação está desligado, com atalho para a configuração do Windows. O app não muda nada sozinho.
- A gravação em segundo plano agora é lida do mesmo jeito em todas as telas.
- Reversão mais confiável: chaves que já sumiram não travam mais o processo, e um backup ilegível é mantido e aparece como falha.

## 4.0.0 (24/12/2026): interface nova, overlay e Modo Turbo

- Interface refeita do zero: navegação lateral, fundo preto, medidores em traços, fonte nova e uma só ação principal por página.
- Overlay de FPS personalizável: modelos prontos, métricas e ordem, cores por limite, fonte, tamanho, fundo e posição por arrasto, com prévia na página.
- Overlay com atalhos globais, uma configuração para cada jogo, importar e exportar, e resumo das partidas para comparar. Continua sem injetar nada no jogo.
- Modo Turbo: mostra o que pesa em segundo plano, põe em economia ou fecha o que você escolher, pausa serviços e devolve tudo como estava, até depois de uma queda.
- Raio-X do jogo: aponta o que pode segurar o desempenho neste PC, como a taxa do monitor e a memória livre.
- Otimização mais honesta: dois ajustes de rede e multimídia sem ganho comprovado deixaram de ser recomendados. Continuam disponíveis.
- Modo Jogo não encerra mais à força um programa que ainda tem janela aberta.
- Convite do Discord atualizado: o link antigo tinha parado de funcionar.

## 3.0.0 (23/12/2026): código aberto

- O Qrztweaks agora é gratuito e de código aberto (licença MIT): todos os recursos liberados, sem chave, conta ou plano.
- Quem já tinha uma chave não precisa fazer nada: configurações, backups e histórico continuam iguais.
- Personalizar Windows ganhou busca e 13 opções novas, como nunca combinar janelas na barra, abas fora do Alt + Tab, drivers pelo Windows Update e detalhes técnicos na tela azul.
- Novo ajuste reversível: desligar a IA do Bloco de Notas e do Paint.
- DiskLens mais seguro: um arquivo grande demais para a Lixeira é preservado, em vez de apagado de vez, e locais protegidos aparecem marcados antes da limpeza.
- DiskLens não baixa mais arquivos que estão só no OneDrive nem conta links físicos como duplicados, e mostra quanto está marcado para limpar.
- Energia para notebooks: sair em modo economia devolve o brilho e o Wallpaper Engine, o painel abre mesmo com as preferências corrompidas e a inicialização do TranslucentTB só muda quando preciso.
- Drivers abre a página oficial do fabricante da sua placa de vídeo, e Imagens do Windows indica somente a ISO oficial da Microsoft.
- Site novo em qrztwk.pqueirozdev.com.br, com o código, a licença e como contribuir.
- Removidos: janela de ativação, planos, modo demonstração, lista de revogação e o gerador de chaves.

## 2.7.0 (14/11/2026): DiskLens

- DiskLens integrado a Ferramentas → Utilitários e à busca Ctrl+K: análise de armazenamento, mapa navegável, pastas gigantes e arquivos grandes.
- Busca de duplicados em etapas (tamanho, amostra e SHA-256 integral), com uma cópia preservada por grupo e sem seleção automática.
- Revisão dos caminhos antes da limpeza, revalidação de conteúdo/metadata, proteção de locais do sistema e envio à Lixeira pelo Windows.

## 2.6.1 (14/11/2026): energia para notebooks

- Ferramentas → Utilitários agora inclui o painel completo de energia para notebooks, integrado ao aplicativo.
- Modos automático, desempenho e economia; troca ao conectar/desconectar a tomada, limite de brilho a 70% com restauração e pausa/retomada do Wallpaper Engine.
- Controle do TranslucentTB, notificações, inicialização com o Windows, atalho próprio e menu ao lado do relógio. O seletor rápido de planos continua disponível.
- Preferências da ferramenta Modo de Energia podem ser importadas sem alterar a instalação anterior; o painel integrado guarda sua própria configuração.

## 2.6.0 (14/11/2026): visual renovado no app e no site

- Tema padrão com superfícies grafite, azul suave, menos brilho e cantos mais discretos.
- Início com leituras maiores de CPU, GPU e memória, barras compactas e indicadores de saúde mais claros.
- Navegação sem brilho nas abas, com títulos e espaçamentos consistentes.
- Site escuro com cinco seções na página inicial, download em destaque e páginas separadas para recursos e políticas.
- Os preços e o fluxo de compra pelo Discord são preservados; a integração de pagamentos Stripe ainda não está ativa.

## 2.5.0 (26/10/2026): tutorial, central de reversão e segurança

Relatório da auditoria em `AUDIT_REPORT.md`.

### Novo
- Tutorial da primeira abertura pelas páginas reais, com riscos e como desfazer; continua de onde parou.
- Ajuda "?" nas funções avançadas (o que faz, quando usar, benefício, riscos, como desfazer).
- Favoritos na busca Ctrl+K e no Início.
- Início com Este PC (Windows, espaço por disco) e Otimizações (modo ativo, última otimização, ajustes em vigor, backup).
- Histórico com as execuções da Otimização inteligente e as outras alterações feitas pelo app.
- Biblioteca com Riot, Battle.net, EA app e Xbox; Modo Jogo do perfil antes do jogo abrir; sessões de jogo por perfil.
- Laboratório com gráficos por segundo; diagnóstico de travadas, GPU quente e Windows em HDD.
- Configurações: frequência do monitor, avisos de sucesso, capas pela internet, exportar/importar preferências.

### Segurança e correções
- Backups (NVIDIA, DNS, plano de energia, BIOS, registro) gravados por troca atômica; backup ilegível bloqueia a alteração em vez de virar "vazio".
- Preferências não são mais apagadas com o arquivo em uso; nulos e temas desconhecidos não derrubam a abertura.
- Grupos de serviços: sem falso sucesso; confirmação para Windows Update, acesso remoto e Xbox.
- Log exportado sem nome de usuário, PC, e-mails ou chaves.
- Laboratório não declara ganho sem FPS; CSV importado não herda as condições deste PC.

### Desempenho
- Monitor para com a janela minimizada ou na bandeja; Laboratório e stress test sem travar a interface; gráficos com menos alocação.

## 2.1.0 (11/10/2026): redesign visual

### Novo visual
- Tema padrão **Azul meia-noite**: fundo preto, texto branco e azul como destaque; botões principais claros.
  Claro, Grafite, Roxo meia-noite (a paleta roxa da 2.0) e os outros temas continuam; quem escolheu outro tema
  mantém a escolha e vê uma vez o convite para o tema novo.
- **Barra lateral** em categorias recolhíveis (Principal, Otimização, Desempenho, Ferramentas, Sistema), cartão da
  licença com menu de temas, monitor ao vivo compacto e modo só com ícones.
- **Barra superior** com Otimizar, alertas (sino), busca Ctrl+K e idioma; o estado da operação e o aviso de
  administrador só aparecem quando informam algo.
- **Início** limpo: estado do PC com nota de saúde e indicadores reais (temperatura da GPU pelo driver NVIDIA,
  estabilidade pelo registro de eventos, dispositivos com erro), quatro números ao vivo com curva do último
  minuto, atalhos e atividade recente.
- Nova página **Meu PC**: especificações lidas na hora (processador, placa de vídeo e driver, memória, placa-mãe e
  BIOS, sistema, rede, armazenamento), indicadores explicados e **Copiar resumo** para o suporte.
- Gráficos com curva suave, área em gradiente e valor ao passar o mouse; medidor circular; grade responsiva
  (4, 2 ou 1 coluna); histórico em linha do tempo; abas segmentadas; animações de 120 a 220 ms.
- Ícone do app, favicon e arte do instalador em azul.

### Idioma
- Com o app em português não aparecem mais nomes em inglês: Otimização inteligente, Laboratório de desempenho,
  Laboratório de otimização, Assistente de BIOS, Novidades, Histórico, Aplicativos, Jogos competitivos.
  O modo inglês continua com Smart Optimize, Performance Lab etc.

### Correções
- Modo demonstração: Início, Meu PC, Configurações, Novidades e Sobre abrem (antes mostravam "recurso bloqueado").
- Botões principais com texto definido por string ficavam com o texto na cor errada em temas claros.
- A barra de progresso indeterminada escondida não anima mais.

## 2.0.0 (em desenvolvimento, branch `dev/qrztweaks-2.0`)

### Novo
- **Smart Optimize**: análise do PC, estado real de cada ajuste (recomendado, já aplicado, não aplicável,
  incompatível, requer revisão, falha na leitura), recomendações por objetivo (gaming competitivo, notebook,
  programação, uso diário, personalizado), conflitos bloqueantes e verificação no Windows depois de aplicar.
- **Catálogo de ajustes** com risco, reinício, efeitos colaterais, verificação, reversão e evidência de cada etapa.
- **Performance Lab**: FPS médio, mínimo, 1% low, 0,1% low e frametime P95/P99 pelo PresentMon; sensores por
  segundo; gráficos ao vivo; histórico; comparação antes/depois; exportação CSV, JSON e PDF.
- **Optimization Lab**: experimento com um ajuste por vez, teste t de Welch e limiar prático de 3%.
- **Diagnóstico inteligente** com evidências, confiança, causas, como confirmar e riscos.
- **Command Center**, barra lateral compactável (Ctrl+B), tema Meia-noite, modo compacto para segundo monitor.
- **Perfis personalizados** com importação validada e ativação do Modo Jogo ao abrir o jogo.
- **Modo demonstração** (só leitura) e **pedido de transferência** na tela de ativação.
- Site: seções Smart Optimize, Performance Lab e Segurança; versão e patch notes vindas das releases.

### Segurança e confiabilidade (Etapa A e revisão)
- Atualizações exigem `SHA256SUMS.txt` assinado com a chave de releases; atualização interrompida é avisada.
- Ferramentas do Windows sempre por System32; desinstaladores sem `cmd`; exclusões amplas do Defender recusadas.
- Pastas de dados elevados reprotegidas a cada uso; SCEWIN e PresentMon executados só de cópias confiáveis.
- BIOS: export validado, valores numéricos conferidos pelo tamanho do campo, restauração bloqueada se a BIOS mudou.
- Toda etapa declara o risco; arriscados e não reversíveis pedem confirmação própria.
- Registro de operação interrompida, com aviso na abertura seguinte.
- Atualizador instala direto a versão mais recente (antes passava por cada versão intermediária).
- Ícone redesenhado em vetor, nítido em 16 px.

### Corrigido
- Primeira ativação offline de licença com validade quebrava a validação.
- Backup de grupos de serviços podia ser perdido numa queda; serviço que não iniciava ficava reativado.
- Instalação limpa de driver deixava a busca de drivers desligada se algo falhasse antes do DDU.

## 1.10.4 e anteriores

Veja as [releases no GitHub](https://github.com/PQueirozDev/Optimizer/releases).
