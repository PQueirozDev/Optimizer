# Como contribuir

Correções, ideias e relatos de problema são bem-vindos.

## Relatar um problema

Abra uma [issue](https://github.com/PQueirozDev/Optimizer/issues/new/choose) com a versão do app, a versão do Windows,
o que você fez e o que aconteceu. Em **Histórico → Atividade** o app exporta o registro já sem nome de usuário, nome do
PC e e-mails. Falhas de segurança seguem por outro caminho: veja [SECURITY.md](SECURITY.md).

## Enviar código

1. Faça um fork e crie uma branch a partir de `main`.
2. Abra a pasta com o .NET 8 SDK instalado: `dotnet run --project .\PQueirozOptimizer\PQueirozOptimizer.csproj`.
3. Rode os testes antes do pull request:

```powershell
.\tests\Verify-PowerShell.ps1
dotnet run --project .\tests\Optimizer.Verification
```

A organização do código está em [docs/ARQUITETURA.md](docs/ARQUITETURA.md) e o dia a dia em
[docs/DESENVOLVIMENTO.md](docs/DESENVOLVIMENTO.md).

## Regras para um ajuste novo

- **Precisa funcionar.** Cite a documentação da Microsoft ou uma medição que outra pessoa consiga repetir. Ajuste sem
  efeito comprovado não entra.
- **Precisa voltar.** Guarde o valor anterior e escreva como desfazer. Se não dá para desfazer, o app avisa antes.
- **Não enfraquece o Windows.** Nada de desligar Defender, SmartScreen, UAC, atualizações de segurança ou BitLocker.
- **Risco declarado.** No script, use `# risco:` e, se preciso, `# requer:`. Toda chave de registro entra na lista permitida.
- **Dois idiomas.** Textos em português, com a tradução para o inglês nos arquivos `Translator.*.cs`.

Não copie código de projetos com licença incompatível com a MIT (GPL e AGPL, por exemplo). Ao enviar uma contribuição, você
concorda em publicá-la sob a [licença MIT](LICENSE).
