<p align="center">
  <img src="docs/extratag-128.png" width="96" alt="Ícone do Extratag">
</p>

<h1 align="center">Extratag</h1>

<p align="center">
  Lê PDFs de extratos e faturas, separa os lançamentos, deixa você etiquetar cada um<br>
  e mostra um gráfico dos gastos que atualiza enquanto você etiqueta. Tudo offline.
</p>

> [!NOTE]
> **Este é um protótipo de estudo.** Fiz o Extratag para aprender **C#** e **desenvolvimento
> desktop para Windows** (com Avalonia, que usa XAML e MVVM como o WPF e também roda no Linux
> e no macOS) e para uma **miniexperiência com modelos de aprendizado pequenos**, treinados no
> próprio computador em vez de chamar um LLM. Ele funciona e tem testes, mas não é um produto:
> confira os números antes de confiar neles. O código é comentado em português e pensado para
> ser lido; veja o [guia de estudo](#guia-de-estudo-o-que-tem-de-c-e-net-aqui).

<p align="center">
  <img src="docs/extratag-tour.gif" alt="Demonstração em 10 etapas: importar PDFs, buscar e etiquetar lançamentos, revisar sugestões, aceitar ou recusar etiquetas e filtrar o gráfico." width="900">
</p>

## Experimente em 2 minutos

Você só precisa do [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0):

| Sistema | Como instalar |
|---|---|
| Windows | `winget install Microsoft.DotNet.SDK.10` |
| macOS | `brew install --cask dotnet-sdk@10` |
| Linux | pacote `dotnet-sdk-10.0` da distribuição, o [script oficial](https://learn.microsoft.com/dotnet/core/install/linux-scripted-manual) ou `mise use dotnet@10` |

Depois:

```bash
git clone https://github.com/bcosta19/extratag.git
cd extratag
dotnet run --project src/Extratag.App -- --demo
```

O `--demo` abre o app com **6 PDFs fictícios já importados** (3 extratos e 3 faturas, em
layouts diferentes), num **banco temporário que é apagado ao fechar**. Nada do que você
fizer na demonstração fica salvo.

Sem o `--demo`, o app abre vazio, com o seu banco de verdade, e oferece o botão
**"Experimentar com dados de exemplo"**.

## Roteiro de teste (5 minutos)

Com o app aberto em `--demo`, siga o cartão **Primeiros passos** no painel da direita ou o
roteiro abaixo. Cada passo diz o que você deve ver.

1. **Etiquete pela busca.** Digite `uber` na caixa de busca, marque a caixa à esquerda de 3
   linhas, escreva `Transporte` em **Nova etiqueta** e tecle Enter. A etiqueta é criada e
   aplicada aos 3 selecionados, e um aviso no rodapé oferece **Desfazer**.
2. **Mais uma etiqueta.** Faça o mesmo com `supermercado` → `Mercado`. O cartão Primeiros
   passos fica completo e some.
3. **Veja as sugestões.** Limpe a busca (✕). Logo depois do treino (o app espera 0,8 s sem
   etiquetas novas e treina em segundo plano) aparecem chips tracejados **"Transporte?"** nas
   outras corridas de Uber e **"Mercado?"** nas outras compras no supermercado: 18 sugestões,
   vindas do modelo treinado agora com os seus 6 exemplos. O filtro **Com sugestão** mostra
   só essas linhas.
4. **Responda às sugestões.** Clique numa para aceitar, recuse outra no ✕ ao lado dela ou use
   **Aceitar as N sugestões**. Com uma linha selecionada, **Enter** também aceita. Se o
   filtro **Com sugestão** estiver ligado, a lista fica vazia quando não sobra sugestão.
5. **Crie uma regra.** Clique em **Todos** para ver a lista inteira, selecione uma linha da
   Netflix e clique em **Criar regra…** na barra azul. O trecho já vem preenchido
   (`NETFLIX COM`); escolha uma etiqueta. A regra etiqueta o que existe e o que for importado
   depois.
6. **Explore o gráfico.** Clique em uma etiqueta em **Filtrar gráfico**, passe o mouse nas
   barras e recolha o gráfico pela seta para a lista ganhar espaço.
7. **Erre de propósito.** Selecione linhas, tecle **Delete** e depois **Ctrl+Z**. Elas voltam,
   no banco também.
8. **PDF com senha.** Importe `tests/Extratag.App.Tests/Fixtures/fatura-com-senha-1234.pdf`.
   O app pergunta a senha (`1234`) só quando precisa e a tenta de novo nos próximos PDFs
   protegidos.

O botão **?** no canto superior direito lista todos os atalhos de teclado.

### Com os seus PDFs

Rode sem `--demo` e importe pelo botão, arrastando os arquivos para a janela ou pela linha de
comando (`dotnet run --project src/Extratag.App -- caminho/*.pdf`).

- Os dados ficam em `%APPDATA%\Extratag\extratag.db` (Windows) ou `~/.config/Extratag/extratag.db`
  (Linux). Nada é enviado para a internet: nem os PDFs, nem os lançamentos, nem o modelo.
- Para testar sem misturar com os seus dados, aponte para outro arquivo:
  `EXTRATAG_DB=/tmp/teste.db dotnet run --project src/Extratag.App`
  (PowerShell: `$env:EXTRATAG_DB="$env:TEMP\teste.db"; dotnet run --project src/Extratag.App`).
- PDF escaneado (imagem, sem texto selecionável) não é lido. Veja as [limitações](#limitações-conhecidas).

## O que ele faz

- **Importa vários PDFs de uma vez** e reconhece sozinho se é extrato ou fatura. Gasto fica
  negativo e entrada positiva, seja qual for a convenção do banco.
- **Não duplica**: reimportar o mesmo PDF não repete lançamentos. Lançamentos iguais vindos de
  PDFs diferentes (o mesmo valor, no mesmo dia, em duas contas) entram os dois.
- **Etiquetas** com seleção por caixa, Ctrl/Shift + clique ou Ctrl+A, atalhos **Alt+1…9** e um
  **modo fila**: no filtro *Sem etiqueta*, a linha etiquetada sai e a seleção pula para a próxima.
- **Regras automáticas** ("descrição contém UBER TRIP → Transporte") para o que já existe e o
  que vier depois.
- **Sugestões que aprendem com você**: um modelo pequeno, treinado no seu computador com as
  etiquetas que você deu, sugere etiquetas para o resto. Nada é aplicado sem você aceitar, e o
  gráfico só conta etiquetas aceitas.
- **Desfazer em vez de confirmar**: etiquetar, aceitar sugestões, excluir, inverter sinal,
  excluir etiqueta e criar regra acontecem na hora, com **Desfazer** (ou Ctrl+Z) por alguns
  segundos.
- **Evita contar em dobro**: o pagamento da fatura no extrato já vem marcado como *fora do
  total*, porque as compras entram uma a uma pela fatura. Se você importou só o extrato, sem a
  fatura daquele cartão, desmarque a caixa **Ignorar** (última coluna) no pagamento para ele
  voltar a contar no gráfico.
- **Gráfico** por mês, semana ou dia, com totais por etiqueta e filtro por uma ou mais
  etiquetas (ou "sem etiqueta").
- **Tema claro e escuro**, seguindo o sistema.

<p align="center">
  <img src="docs/screenshot-claro.png" alt="Lista com sugestão selecionada e barra de ações" width="49%">
  <img src="docs/screenshot-escuro.png" alt="Tema escuro" width="49%">
</p>

## A miniexperiência com modelos pequenos

A pergunta era: dá para resolver "qual etiqueta este lançamento deveria ter?" sem LLM, com
algo que cabe no app, treina em segundos e não manda dados para fora? Deu, com um
classificador de texto do **ML.NET** (`Tagging/TagSuggester.cs`):

1. **Exemplos**: cada lançamento etiquetado vira um exemplo (descrição + se é entrada ou saída → etiqueta).
2. **Características do texto**: palavras, pares de palavras e trechos de 3 letras, sem
   números e sem palavras vazias ("de", "pelo"). Os trechos de 3 letras reconhecem grafias
   diferentes da mesma loja ("UBERTRIP" e "Uber *Trip").
3. **Voto do modelo**: regressão logística multiclasse (máxima entropia, otimizada por
   L-BFGS), que dá uma probabilidade para cada etiqueta. Abaixo de 50%, nada é sugerido.
4. **Teste de semelhança**: o voto é *relativo*: o modelo reparte a certeza entre as
   etiquetas que conhece e nunca responde "nenhuma". Com 3 etiquetas, "IOF compra
   internacional" ganhava Alimentação com 89% só pela palavra COMPRA. Por isso a sugestão
   também exige semelhança (cosseno) de pelo menos 0,45 com algum exemplo daquela etiqueta, na
   mesma direção (entrada com entrada, gasto com gasto).
5. **Quando treina**: ao abrir o app e 0,8 s depois da última etiqueta, numa thread separada.

**Resultados** (com os PDFs fictícios):

- Treinando com extratos e faturas "normais", acertou **12 de 12** lançamentos do extrato
  agrupado por dia, que escreve tudo de outro jeito ("Pagamento de boleto Energia Sul" em vez
  de "CONTA DE LUZ ENERGIA SUL"), exatamente onde as regras por palavra-chave falham.
  `TagSuggesterTests` exige pelo menos 90% de acerto nesse caso.
- Com **6 exemplos de 2 etiquetas**, já sugere 18 lançamentos, todos certos; lojas sem relação
  ficam sem sugestão. `ReadmeTourTests` trava esse número.
- Tempos de treino medidos durante o desenvolvimento, fora dos testes automatizados (servem
  como ordem de grandeza e mudam de máquina para máquina): ~50 ms com 6 exemplos, 0,15 a
  0,5 s com os 95 exemplos dos PDFs fictícios (o primeiro treino inclui o aquecimento do .NET)
  e ~1,3 s com 3.000 exemplos.

**Uma lição do caminho:** a primeira versão usava o otimizador SDCA. Quando o mesmo texto
aparecia com duas etiquetas (um lançamento com duas etiquetas vira dois exemplos iguais), ele
não convergia e chegou a **33 s** de treino. O teste de ponta a ponta do README revelou isso;
trocar para L-BFGS com regularização L2 levou o mesmo caso para **30 ms** naquela medição,
sem perder acerto.

**Próximos passos possíveis** (não feitos): um gerador de layouts sintéticos de extrato com
rótulos, e um modelo pequeno de classificação de tokens para *ler* PDFs de bancos novos,
mantendo as heurísticas atuais como reserva. A ideia continua a mesma: modelo pequeno,
local e medido, e nunca um modelo generativo inventando valores.

## Gerar o executável

```bash
# Windows: um único Extratag.exe (~120 MB, já inclui o runtime do .NET)
dotnet publish src/Extratag.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64

# Linux
dotnet publish src/Extratag.App -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
```

Os comandos são de uma linha só e funcionam igual no Bash e no PowerShell.

A publicação para Windows funciona a partir do Linux. Não ligue `PublishAot` nem
`PublishTrimmed`: o ML.NET gera código em tempo de execução (Reflection.Emit) e não funciona
com Native AOT. Ao criar uma tag `v*`, o GitHub Actions publica os dois executáveis na página
de Releases, junto com a `LICENSE` e os [avisos de terceiros](THIRD-PARTY-NOTICES.md). O
`.exe` não é assinado, então o Windows SmartScreen vai avisar na primeira vez.

## Testes

```bash
dotnet test
```

São 102 testes. Os de interface rodam **sem abrir janela** (Avalonia Headless com renderização
Skia) e salvam capturas em `tests/Extratag.App.Tests/bin/Debug/net10.0/screenshots/`. As
imagens e o GIF deste README saem de lá: `tools/update-readme-media.sh` roda os testes e
monta tudo (precisa do ImageMagick 7, do Python com Pillow e da fonte Liberation Sans).

## Arquitetura

```
src/
  Extratag.Core/            regra de negócio, sem nenhuma dependência de interface
    Domain/                 Transaction, Tag, TagRule, DocumentKind
    Parsing/                PdfTextExtractor (PdfPig) e StatementParser (heurísticas BR)
    Tagging/                normalização de descrições e TagSuggester (ML.NET)
    Import/                 ImportService (orquestra) e TransactionFingerprint (deduplicação)
    Persistence/            EF Core + SQLite (LedgerDbContext, LedgerStore)
    Reports/                agregações do gráfico (SpendingReport) e formatação (Money)
  Extratag.App/             interface Avalonia, padrão MVVM
    ViewModels/             estado e comandos; a janela principal é dividida por assunto
    Views/                  MainWindow, RuleEditor (formulário de regra), PasswordDialog
    Services/               seletor de arquivos, pergunta de senha, dados de exemplo
    Controls/               ColumnChart e MeterBar, desenhados à mão no DrawingContext
    Styles/                 paleta claro/escuro, ícones vetoriais e ControlThemes
tools/Extratag.SampleData/  gera os PDFs fictícios em 3 layouts diferentes
tests/                      xUnit v3: núcleo (parser, relatórios, banco, modelo) e interface (headless)
```

O caminho de um PDF até o gráfico:

```
PDF ──PdfTextExtractor──▶ linhas de texto ──StatementParser──▶ lançamentos
    ──ImportService (dedup + regras)──▶ LedgerStore (SQLite)
    ──MainWindowViewModel (memória)──▶ SpendingReport ──▶ ColumnChart
                        └──▶ TagSuggester (treina em segundo plano) ──▶ sugestões na lista
```

### Como o leitor de PDF decide o que é lançamento

Um PDF não guarda "linhas", só palavras soltas com coordenadas. O `PdfTextExtractor` agrupa
as palavras pela linha de base e reconstrói as linhas da tabela. Como cada banco tem um
layout, o `StatementParser` usa regras que valem para a maioria dos documentos brasileiros em
vez de um modelo por banco:

1. **Lançamento** é uma linha que começa com data (`05/12`, `05/12/2026`, `05 DEZ`, `5 de dezembro`) e tem um valor no formato `1.234,56`.
2. **Extrato ou fatura** é decidido pela contagem de palavras típicas ("vencimento", "pagamento mínimo" contra "saldo anterior", "agência").
3. **Dois valores na linha**: no extrato o segundo é o saldo; na fatura o último é o valor em reais (`USD 19,99  109,35`).
4. **Sinal**: `-`, `−`, `D`/`C` e `R$ -` são lidos. Sem sinal, a fatura assume compra e o extrato assume saída, a não ser que a descrição indique entrada (RECEBIDO, SALÁRIO, ESTORNO…).
5. **Extratos agrupados por dia** (data numa linha, lançamentos nas de baixo) herdam a data do grupo.
6. **Ano que falta** (`05 DEZ`) vem da data completa mais recente do documento: compra de dezembro numa fatura que vence em janeiro fica no ano anterior.
7. **Linhas de resumo** (saldo, total da fatura, pagamento mínimo, vencimento…) são descartadas. A regra olha o começo da descrição: `TOTAL DA FATURA` é resumo, `PIX ENVIADO TOTAL ENERGIES` é lançamento.

## Limitações conhecidas

- **PDF escaneado** (imagem, sem texto selecionável) não é lido: precisaria de OCR.
- Extratos com **colunas separadas de crédito e débito sem sinal** podem ter entradas lidas como gasto. Use **Inverter sinal**.
- Compras **parceladas** usam a data da compra original que a fatura mostra.
- As **sugestões** precisam de pelo menos 6 lançamentos etiquetados, com 2 etiquetas diferentes, e uma loja que você nunca etiquetou não recebe sugestão. Sugestões recusadas só ficam escondidas até fechar o app.
- O banco é criado com `EnsureCreated`, sem migrations: se o modelo de dados mudar, é preciso adotar migrations ou recriar o arquivo.
- Só testei com os PDFs fictícios e com os meus; outros bancos podem ter layouts que o parser ainda não entende.

## Guia de estudo: o que tem de C# e .NET aqui

| Conceito | Onde ver |
|---|---|
| `record`, `init`, pattern matching (`switch`, `is { }`, `and`/`or`, tuplas no `switch`) | `Parsing/StatementParser.cs`, `ViewModels/MainWindowViewModel.cs` |
| Collection expressions (`[..]`, `[.. lista]`) e construtores primários | quase todos os arquivos; `Import/ImportService.cs` |
| Regex gerada em tempo de compilação (`[GeneratedRegex]`) | `Parsing/BrazilianText.cs` |
| `decimal` para dinheiro e `DateOnly` para datas | `Domain/Transaction.cs` |
| `async`/`await`, `Task.Run` para tirar CPU da thread da UI, `SemaphoreSlim` como fila de escritas | `ImportService.cs`, `MainWindowViewModel.cs` |
| EF Core: muitos-para-muitos, `ExecuteDelete`, `AsNoTracking`, contexto curto, inserir com Id explícito | `Persistence/LedgerStore.cs` |
| `TimeProvider` para testar código que depende da data de hoje | `ImportService.cs`, `EndToEndTests.cs` |
| MVVM com source generators (`[ObservableProperty]` em propriedade parcial, `[RelayCommand]`) | `ViewModels/` |
| Classe `partial` dividida por assunto em vários arquivos | `ViewModels/MainWindowViewModel.*.cs` |
| Implementação explícita de interface (métodos fora da superfície pública) | `IRowActions.cs`, `MainWindowViewModel.Suggestions.cs` |
| "Desfazer" com closures (`Func<Task>` guardando o estado anterior) | `MainWindowViewModel.Notifications.cs` e `.Tagging.cs` |
| Raiz de composição (injeção de dependência sem framework) e opção de linha de comando | `App.axaml.cs` |
| Interfaces para isolar a janela do ViewModel (seletor de arquivos, senha) e falsos nos testes | `Services/`, `MainWindowTests.cs` |
| Janela modal que devolve um valor (`ShowDialog<string?>`) | `Views/PasswordDialog.axaml.cs` |
| Recursos embutidos no executável (`EmbeddedResource`) | `Extratag.App.csproj`, `Services/EmbeddedDemoData.cs` |
| `UserControl` reaproveitado em dois `Flyout`s | `Views/RuleEditor.axaml` |
| Controle customizado: `StyledProperty`, `AffectsRender`, `Render`, animação por frame | `Controls/ColumnChart.cs` |
| `ControlTheme`, estilos por classe (`Classes.on="{Binding}"`), recursos claro/escuro, ícones `StreamGeometry` | `Styles/` |
| Compiled bindings (`x:DataType`), `$parent[...]`, negação `!` em binding | `Views/MainWindow.axaml` |
| Code-behind quando binding não alcança (altura de linha do Grid), eventos em túnel | `Views/MainWindow.axaml.cs` |
| ML.NET: pipeline de texto, classificação multiclasse, probabilidades por classe | `Tagging/TagSuggester.cs` |
| Treino em segundo plano com debounce (`CancellationTokenSource`) e descarte de resultado velho | `MainWindowViewModel.Suggestions.cs` |
| Central Package Management e `Directory.Build.props` | raiz do repositório |
| xUnit v3, testes de UI headless com clique, teclado e captura de tela | `tests/` |
| CI no Windows e no Linux, release por tag | `.github/workflows/` |

## Contribuindo

Sugestões, issues e PRs são bem-vindos, lembrando que é um projeto de estudo.

- **Nunca anexe PDFs bancários reais** em issues ou PRs, nem prints com dados seus. Se um PDF
  não foi lido, descreva o layout ou copie algumas linhas trocando nomes e valores. Para
  reproduzir um layout novo, o melhor é ensinar o gerador de exemplos
  (`tools/Extratag.SampleData`) a produzir um PDF fictício parecido.
- Antes do PR: `dotnet build` sem avisos e `dotnet test` passando. Se mexer na interface, olhe
  as capturas geradas pelos testes, nos temas claro e escuro.
- Convenções: identificadores em inglês; comentários, mensagens e textos da interface em
  português. O `Extratag.Core` não referencia Avalonia. Versões de pacotes ficam só no
  `Directory.Packages.props`.

## Licença

[MIT](LICENSE). As bibliotecas incluídas no executável têm as próprias licenças: veja
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
