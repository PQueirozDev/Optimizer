# Site do Qrztweaks

Site estático publicado em [qrztwk.pqueirozdev.com.br](https://qrztwk.pqueirozdev.com.br/). Não tem build: a pasta `site/` vai ao ar como está.

| Arquivo | Conteúdo |
|---|---|
| `index.html` | Apresentação, leitor de ajustes com trechos reais do script, passos, contribuição e dúvidas |
| `recursos.html` | Cada tela do app e as notas das últimas versões |
| `termos.html` | Licença MIT, privacidade e direitos de quem comprou antes da versão 3 |
| `404.html` | Página não encontrada |
| `site.css`, `site.js` | Estilo e interações de todas as páginas, sem bibliotecas |

`site.js` lê as versões na API do GitHub e aponta os botões para o instalador oficial. O resultado fica em cache na aba por dez minutos. Sem resposta, os botões abrem a página da versão mais recente. As notas entram como texto, nunca como HTML.

## Ao editar

- Os trechos de código da página inicial vêm de `Otimizador_de_PC.ps1`. Se o script mudar, atualize os dois.
- Não publique ganho de FPS sem hardware, jogo, configurações, método e variação entre as gravações.
- O texto de Compras anteriores trata de direitos do consumidor: só mude com revisão do responsável.
- As capturas saem de `dotnet run --project .\tests\Optimizer.Verification -- <pasta> --shots` (e `--disklens-shot`), convertidas para WebP com 1600 px de largura. Confira se nenhuma mostra nome de usuário ou pasta pessoal.

Fonte: [Geist](https://vercel.com/font) (OFL 1.1). Ícones: [Phosphor](https://phosphoricons.com) (MIT).
