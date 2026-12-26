# Ícone Qrztweaks

Um "Q" geométrico claro cuja perna é um corte diagonal na cor de destaque, sobre um bloco quase preto. Só cores
chapadas: sem brilho nem degradê.

**Para trocar a cor, mude só `$accent`** no começo de `tools/Create-AppIcon.ps1` (deve ser a mesma cor de destaque do
app) e rode os dois scripts abaixo. O SVG é gerado: não edite a cor nele.

A fonte é o desenho em vetor dentro do script, que desenha cada tamanho direto na resolução final:

- **16 a 48 px**: medidas arredondadas para pixels inteiros e bloco no quadro todo, para continuar nítido na barra de
  tarefas.
- **64 px ou mais**: proporções completas, com uma margem transparente em volta do bloco.
- O fio de borda cinza separa o bloco preto de uma barra de tarefas escura.
- O vão entre o anel e a perna é recortado do anel.

```powershell
powershell -File .\tools\Create-AppIcon.ps1      # app.png, app.ico, ícones do site e qrztweaks-icon.svg
powershell -File .\tools\Create-InstallerArt.ps1 # imagens do instalador, a partir do app.png
```

`qrztweaks-icon.svg` é gerado pelo script (versão grande) e serve para referência ou para abrir num editor.
