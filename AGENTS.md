# Extratag — instruções para agentes

App desktop offline (C# / .NET 10 / Avalonia 12) que lê PDFs de extratos e faturas,
separa os lançamentos, permite etiquetá-los e mostra os gastos num gráfico filtrável.
É um protótipo de estudo público (C# + desktop Windows + modelos pequenos): o código
também é material de estudo, então comentários explicam o porquê das escolhas.

## Comandos

```bash
dotnet build                      # compila tudo (deve sair sem avisos)
dotnet test                       # 102 testes (núcleo + interface headless)
dotnet run --project src/Extratag.App -- --demo     # banco temporário com os PDFs fictícios
dotnet run --project tools/Extratag.SampleData -- samples   # regenera os PDFs fictícios
./tools/update-readme-media.sh    # roda os testes e refaz o GIF e as capturas do README
```

O SDK vem do `mise` (`dotnet@10` no config global). Use `--demo` ou `EXTRATAG_DB=/tmp/x.db`
para rodar sem tocar no banco real do usuário (`~/.config/Extratag/extratag.db`).

## Regras

- **Nunca** versionar PDFs bancários reais nem arquivos `.db`. Testes usam só os PDFs gerados por `tools/Extratag.SampleData` (e as cópias com senha em `tests/Extratag.App.Tests/Fixtures`).
- `Extratag.Core` não referencia Avalonia: regra de negócio fica testável sem interface.
- Identificadores em inglês; comentários, mensagens e textos da interface em português.
- Versões de pacotes ficam só em `Directory.Packages.props` (Central Package Management).
- Mudou a interface? Rode `dotnet test tests/Extratag.App.Tests` e olhe as capturas em
  `tests/Extratag.App.Tests/bin/Debug/net10.0/screenshots/` (claro e escuro) antes de dar por pronto.
- Cores de etiqueta seguem a paleta categórica fixa de `Styles/Palette.axaml` (8 cores, ordem fixa, variantes claro/escuro). Não gere cores novas: da 9ª etiqueta em diante a cor é neutra. Cores novas de interface precisam de contraste 4,5:1 para texto e 3:1 para bordas, nos dois temas.
- Ação que apaga ou muda dados em lote mostra aviso com **Desfazer** (`Notify(mensagem, undo: ...)`) em vez de pedir confirmação.
- Sugestões de etiqueta (`Tagging/TagSuggester.cs`, ML.NET com L-BFGS) são só sugestões: nunca aplique etiqueta sem o usuário aceitar. O ML.NET usa Reflection.Emit, então nada de `PublishAot`/`PublishTrimmed`. Mudou o modelo ou os limites? Os testes de calibração (`TagSuggesterTests`) e o `ReadmeTourTests` (que trava os números citados no README) precisam continuar passando.
- O banco usa `EnsureCreated` (sem migrations). Mudança de modelo exige adotar migrations ou recriar o banco; avise o usuário.

## Armadilhas do Avalonia já encontradas

- `ControlTheme` não aceita seletor de descendente (`^ Path.icon`): a cor de ícones por tipo de botão fica em `AppStyles.axaml`, com classes (`toolbar`, `toast`).
- Não crie estilo global `TextBlock { Foreground }`: ele atropela a cor que os botões passam ao conteúdo. A cor do texto vem de `:is(Window)` e é herdada; os `ContentPresenter` dos temas fazem `Foreground="{TemplateBinding Foreground}"`.
- `RowDefinition` não recebe DataContext (sem binding na altura): o gráfico recolhível ajusta a linha no code-behind.
- O `ListBox` trata Enter sozinho; atalhos que dependem do foco ficam no handler em túnel de `MainWindow.axaml.cs`.
