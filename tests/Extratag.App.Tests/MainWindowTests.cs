using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Extratag.App.Controls;
using Extratag.App.Services;
using Extratag.App.ViewModels;
using Extratag.App.Views;
using Extratag.Core.Import;
using Extratag.Core.Persistence;
using Extratag.SampleData;
using Microsoft.Data.Sqlite;

namespace Extratag.App.Tests;

/// <summary>
/// Testes da janela inteira com os PDFs de exemplo. Além das verificações, salvam
/// capturas em bin/Debug/net10.0/screenshots para conferir o visual.
/// </summary>
public sealed class MainWindowTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("extratag-ui-").FullName;

    public void Dispose()
    {
        // O pool do SQLite mantém o arquivo aberto depois do Dispose; no Windows isso impede apagar a pasta.
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    [AvaloniaFact]
    public async Task Empty_state_is_shown_before_any_import()
    {
        var (window, viewModel) = await OpenWindowAsync();

        Assert.True(viewModel.IsEmpty);
        Assert.True(viewModel.ShowFirstSteps);
        Assert.True(viewModel.FirstSteps[0].IsCurrent);
        Save(window, "00-vazio");
    }

    [AvaloniaFact]
    public async Task Importing_samples_fills_the_list_and_the_chart()
    {
        var (window, viewModel) = await OpenWindowAsync();

        await viewModel.ImportFilesAsync(WriteSamples());
        Pump();

        Assert.True(viewModel.VisibleRows.Count > 80);
        // Setembro a novembro, mais o comecinho de dezembro da fatura que fecha em 05/12.
        Assert.Equal(["set/26", "out/26", "nov/26", "dez/26"], viewModel.ChartPoints.Select(p => p.Label));
        Assert.DoesNotContain("falha", viewModel.Status, StringComparison.OrdinalIgnoreCase);
        Assert.True(viewModel.FirstSteps[0].IsDone);
        Save(window, "01-importado");
    }

    [AvaloniaFact]
    public async Task Demo_button_imports_the_fictional_samples_and_first_steps_track_progress()
    {
        var (_, viewModel) = await OpenWindowAsync();

        await viewModel.ImportDemoCommand.ExecuteAsync(null);
        Pump();

        Assert.True(viewModel.AllCount > 100);
        Assert.Contains("fictícios", viewModel.Status, StringComparison.Ordinal);
        Assert.Equal("1 de 3", viewModel.FirstStepsProgress);

        // Duas etiquetas, três lançamentos cada: o mínimo para o modelo começar a sugerir.
        // Busca, seleciona e cria a etiqueta: com seleção, criar já aplica.
        foreach (var (name, search) in new[] { ("Transporte", "UBER"), ("Mercado", "SUPERMERCADO") })
        {
            viewModel.SearchText = search;
            var rows = SelectFirst(viewModel, 3);
            viewModel.NewTagName = name;
            await viewModel.CreateTagCommand.ExecuteAsync(null);
            Assert.All(rows, r => Assert.Equal([name], r.Tags.Select(t => t.Name)));
        }

        viewModel.SearchText = "";
        Assert.False(viewModel.ShowFirstSteps);
        Assert.All(viewModel.FirstSteps, step => Assert.True(step.IsDone));
    }

    [AvaloniaFact]
    public async Task Tagging_updates_chart_filter_in_real_time()
    {
        var (window, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());

        await CreateTagsWithRulesAsync(viewModel);

        var everything = viewModel.TotalExpensesText;
        viewModel.Tags.Single(t => t.Name == "Mercado").ToggleChartFilterCommand.Execute(null);
        Pump();

        Assert.NotEqual(everything, viewModel.TotalExpensesText);
        Assert.All(viewModel.TagTotals, t => Assert.Equal("Mercado", t.Name));

        viewModel.Tags.Single(t => t.Name == "Transporte").ToggleChartFilterCommand.Execute(null);
        viewModel.DismissToastCommand.Execute(null);
        viewModel.Selection.Select(0);
        Pump();
        HoverChart(window);
        Save(window, "02-filtro-mercado-transporte");

        viewModel.ClearChartFilterCommand.Execute(null);
        Pump();
        Assert.Equal(everything, viewModel.TotalExpensesText);
    }

    [AvaloniaFact]
    public async Task Row_checkboxes_add_to_the_selection_and_the_header_selects_all()
    {
        var (window, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        viewModel.DismissToastCommand.Execute(null);
        Pump();

        // Clicar na caixa de duas linhas soma as duas, como num app de e-mail.
        Click(window, RowCheckBox(window, 0));
        Click(window, RowCheckBox(window, 2));

        Assert.Equal(2, viewModel.Selection.SelectedItems.Count);
        Assert.Null(viewModel.AllVisibleSelected); // parte da lista: caixa do cabeçalho com traço
        Assert.Equal("2 selecionados", viewModel.SelectionCountText);
        Save(window, "05-selecao-e-barra-de-acoes");

        var header = window.GetVisualDescendants().OfType<CheckBox>().First(c => AutomationName(c) == "Selecionar todos");
        Click(window, header); // com traço, o clique limpa
        Assert.Empty(viewModel.Selection.SelectedItems);

        Click(window, header);
        Assert.Equal(viewModel.VisibleRows.Count, viewModel.Selection.SelectedItems.Count);
        Assert.True(viewModel.AllVisibleSelected);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Pump();
        Assert.Empty(viewModel.Selection.SelectedItems);
    }

    [AvaloniaFact]
    public async Task Untagged_queue_moves_selection_to_the_next_row()
    {
        var (_, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        viewModel.NewTagName = "Revisado";
        await viewModel.CreateTagCommand.ExecuteAsync(null);
        viewModel.Filter = ListFilter.Untagged;
        Pump();
        var first = viewModel.VisibleRows[0];
        var second = viewModel.VisibleRows[1];
        var untagged = viewModel.UntaggedCount;

        await viewModel.ToggleTagByShortcutCommand.ExecuteAsync("1");
        Pump();

        Assert.DoesNotContain(first, viewModel.VisibleRows);
        Assert.Same(second, viewModel.Selection.SelectedItem);
        Assert.Contains(first.Tags, t => t.Name == "Revisado");
        Assert.Equal(untagged - 1, viewModel.UntaggedCount);
    }

    [AvaloniaFact]
    public async Task Undo_brings_back_tags_and_deleted_rows_also_in_the_database()
    {
        var databasePath = Path.Combine(_directory, "desfazer.db");
        var (window, viewModel) = await OpenWindowAsync(databasePath: databasePath);
        await viewModel.ImportFilesAsync(WriteSamples());
        var total = viewModel.AllCount;
        viewModel.NewTagName = "Mercado";
        await viewModel.CreateTagCommand.ExecuteAsync(null);

        // Etiquetar e desfazer.
        var rows = SelectFirst(viewModel, 3);
        await viewModel.ToggleTagByShortcutCommand.ExecuteAsync("1");
        Assert.All(rows, r => Assert.NotEmpty(r.Tags));
        Assert.True(viewModel.CanUndo);
        await viewModel.UndoCommand.ExecuteAsync(null);
        Assert.All(rows, r => Assert.Empty(r.Tags));
        Assert.False(viewModel.CanUndo);

        // Excluir pela tecla Delete e desfazer com Ctrl+Z, como o usuário faria.
        var doomed = SelectFirst(viewModel, 2);
        FocusRow(window, 0);
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await viewModel.DeleteSelectedCommand.ExecutionTask!;
        Pump();
        Assert.Equal(total - 2, viewModel.AllCount);
        Assert.Contains("excluídos", viewModel.Status, StringComparison.Ordinal);
        Save(window, "06-aviso-com-desfazer");

        window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        await viewModel.UndoCommand.ExecutionTask!;
        Pump();
        Assert.Equal(total, viewModel.AllCount);
        Assert.Equal(doomed, viewModel.Selection.SelectedItems);

        // Voltaram no banco também, com os mesmos Ids.
        var reloaded = await new LedgerStore(databasePath).LoadTransactionsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(total, reloaded.Count);
        Assert.All(doomed, row => Assert.Contains(reloaded, t => t.Id == row.Model.Id));
    }

    [AvaloniaFact]
    public async Task Deleting_a_tag_can_be_undone_with_its_rule()
    {
        var (_, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        await CreateTagsWithRulesAsync(viewModel);
        var transport = viewModel.Tags.Single(t => t.Name == "Transporte");
        var tagged = viewModel.VisibleRows.Where(r => r.HasTag(transport.Id)).ToList();

        await transport.DeleteCommand.ExecuteAsync(null);
        Assert.DoesNotContain(transport, viewModel.Tags);
        Assert.All(tagged, r => Assert.False(r.HasTag(transport.Id)));

        await viewModel.UndoCommand.ExecuteAsync(null);
        Assert.Equal(1, viewModel.Tags.IndexOf(transport));
        Assert.All(tagged, r => Assert.True(r.HasTag(transport.Id)));
        Assert.Contains(viewModel.Rules, r => r.Tag == transport && r.Pattern == "UBER");
    }

    [AvaloniaFact]
    public async Task Rule_form_starts_from_the_selected_row_and_can_be_undone()
    {
        var (_, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        viewModel.NewTagName = "Transporte";
        await viewModel.CreateTagCommand.ExecuteAsync(null);
        var uber = viewModel.VisibleRows.First(r => r.Description.StartsWith("Uber", StringComparison.Ordinal));
        SelectOnly(viewModel, uber);

        viewModel.StartRuleCommand.Execute(null);

        Assert.Equal("UBER TRIP", viewModel.NewRulePattern);
        Assert.Equal("Transporte", viewModel.NewRuleTag?.Name);
        Assert.True(viewModel.CreateRuleCommand.CanExecute(null));
        await viewModel.CreateRuleCommand.ExecuteAsync(null);
        var tagged = viewModel.VisibleRows.Where(r => r.Tags.Count > 0).ToList();
        Assert.True(tagged.Count > 5);
        Assert.All(tagged, r => Assert.StartsWith("Uber", r.Description, StringComparison.OrdinalIgnoreCase));
        Assert.Single(viewModel.Rules);

        await viewModel.UndoCommand.ExecuteAsync(null);
        Assert.Empty(viewModel.Rules);
        Assert.All(tagged, r => Assert.Empty(r.Tags));
        Assert.False(viewModel.CreateRuleCommand.CanExecute(null)); // trecho vazio depois de criar
    }

    [AvaloniaFact]
    public async Task Invert_sign_turns_an_expense_into_income_and_can_be_undone()
    {
        var (_, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        var before = viewModel.TotalIncomeText;
        var row = viewModel.VisibleRows.First(r => !r.IsIncome);
        viewModel.Selection.Select(viewModel.VisibleRows.ToList().IndexOf(row));

        await viewModel.InvertSignCommand.ExecuteAsync(null);

        Assert.True(row.IsIncome);
        Assert.NotEqual(before, viewModel.TotalIncomeText);
        Assert.StartsWith("+", row.AmountText, StringComparison.Ordinal);

        await viewModel.UndoCommand.ExecuteAsync(null);
        Assert.False(row.IsIncome);
        Assert.Equal(before, viewModel.TotalIncomeText);
    }

    [AvaloniaFact]
    public async Task Suggestions_learn_from_tags_and_enter_accepts_them()
    {
        var (window, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        await CreateTagsWithRulesAsync(viewModel);

        await viewModel.RefreshSuggestionsAsync();
        Pump();

        // A regra "CONTA DE" não pega este lançamento do extrato agrupado; o modelo pega,
        // porque "ENERGIA SUL" aparece na "CONTA DE LUZ ENERGIA SUL" já etiquetada.
        var energy = viewModel.VisibleRows.Single(r => r.Matches("BOLETO ENERGIA SUL"));
        Assert.Empty(energy.Tags);
        Assert.Equal("Contas", energy.SuggestedTag?.Name);
        Assert.Contains("só neste computador", viewModel.SuggestionInfo, StringComparison.Ordinal);

        // Fora dos totais (ex.: pagamento de fatura) não recebe sugestão; voltando, recebe de novo.
        Assert.All(viewModel.VisibleRows.Where(r => r.IsIgnored), r => Assert.Null(r.SuggestedTag));
        energy.IsIgnored = true;
        Assert.Null(energy.SuggestedTag);
        energy.IsIgnored = false;
        await viewModel.RefreshSuggestionsAsync();
        Assert.Equal("Contas", energy.SuggestedTag?.Name);

        viewModel.Filter = ListFilter.Untagged;
        viewModel.DismissToastCommand.Execute(null);
        Pump();
        var index = SelectOnly(viewModel, energy);
        var next = viewModel.VisibleRows[index + 1];
        Assert.True(viewModel.HasSelectionSuggestions);
        Assert.Equal("Aceitar Contas", viewModel.AcceptSuggestionLabel);
        Save(window, "04-sugestoes");

        // Como o usuário: foco na linha selecionada e Enter.
        FocusRow(window, index);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump();

        Assert.Contains(energy.Tags, t => t.Name == "Contas");
        Assert.Null(energy.SuggestedTag);
        Assert.DoesNotContain(energy, viewModel.VisibleRows);
        Assert.Same(next, viewModel.Selection.SelectedItem);

        // A linha aceita saiu da lista levando o foco junto; o próximo Enter tem que funcionar igual.
        var another = SelectFirstWithSuggestion(viewModel);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump();
        Assert.NotEmpty(another.Tags);

        // Já na caixa de busca, Enter não pode aceitar nada.
        var third = SelectFirstWithSuggestion(viewModel);
        var search = window.FindControl<TextBox>("SearchBox")!;
        Assert.True(search.Focus());
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump();
        Assert.Empty(third.Tags);
    }

    [AvaloniaFact]
    public async Task Suggested_filter_lists_suggestions_that_can_be_refused_or_all_accepted()
    {
        var (window, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        await CreateTagsWithRulesAsync(viewModel);
        await viewModel.RefreshSuggestionsAsync();

        viewModel.Selection.Clear();
        viewModel.Filter = ListFilter.Suggested;
        viewModel.DismissToastCommand.Execute(null);
        Pump();
        Assert.False(viewModel.HasSelection); // sem seleção, a barra mostra "Aceitar as N sugestões"
        var suggested = viewModel.SuggestedCount;
        Assert.Equal($"Aceitar as {suggested} sugestões", viewModel.AcceptAllSuggestionsLabel);
        Assert.True(suggested > 0);
        Assert.Equal(suggested, viewModel.VisibleRows.Count);
        Assert.All(viewModel.VisibleRows, r => Assert.True(r.HasSuggestion));
        Save(window, "07-filtro-com-sugestao");

        // Com busca, "aceitar todas" vale só para o que está na lista.
        viewModel.SearchText = "condominio";
        var visible = viewModel.VisibleRows.Count;
        Assert.InRange(visible, 2, suggested - 1);
        Assert.Equal($"Aceitar as {visible} sugestões", viewModel.AcceptAllSuggestionsLabel);
        viewModel.SearchText = "";

        // Recusar: some da fila e não volta no próximo treino, mas dá para desfazer.
        var energy = viewModel.VisibleRows.Single(r => r.Matches("BOLETO ENERGIA SUL"));
        energy.DismissSuggestionCommand.Execute(null);
        Assert.DoesNotContain(energy, viewModel.VisibleRows);
        Assert.False(viewModel.HasSelection); // recusar pelo ✕ não seleciona outra linha
        Assert.Equal(suggested - 1, viewModel.SuggestedCount);
        await viewModel.RefreshSuggestionsAsync();
        Assert.Null(energy.SuggestedTag);
        await viewModel.UndoCommand.ExecuteAsync(null);
        Assert.Equal("Contas", energy.SuggestedTag?.Name);
        Assert.Contains(energy, viewModel.VisibleRows);

        // Aceitar todas esvazia a fila.
        await viewModel.AcceptAllSuggestionsCommand.ExecuteAsync(null);
        Pump();
        Assert.Equal(0, viewModel.SuggestedCount);
        Assert.True(viewModel.IsFilteredEmpty);
        Assert.Contains("Contas", energy.Tags.Select(t => t.Name));
    }

    [AvaloniaFact]
    public async Task Protected_pdf_asks_for_the_password_only_when_needed()
    {
        var prompt = new FakePasswordPrompt("errada", "1234");
        var (_, viewModel) = await OpenWindowAsync(passwordPrompt: prompt);

        await viewModel.ImportFilesAsync([Fixture("fatura-com-senha-1234.pdf")]);

        Assert.Equal([("fatura-com-senha-1234.pdf", false), ("fatura-com-senha-1234.pdf", true)], prompt.Calls);
        Assert.True(viewModel.AllCount > 20);

        // O próximo PDF protegido tenta a senha que funcionou antes de perguntar de novo.
        await viewModel.ImportFilesAsync([Fixture("extrato-com-senha-1234.pdf")]);
        Assert.Equal(2, prompt.Calls.Count);
        Assert.Contains("extrato-com-senha-1234.pdf (extrato)", viewModel.Status, StringComparison.Ordinal);

        // A janela de verdade, só para conferir o visual.
        var dialog = new PasswordDialog("fatura-com-senha-1234.pdf", previousAttemptFailed: true);
        dialog.Show();
        Pump();
        Save(dialog, "09-senha");
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Skipping_the_password_skips_only_that_file()
    {
        var (_, viewModel) = await OpenWindowAsync(passwordPrompt: new FakePasswordPrompt());
        var samples = WriteSamples();

        await viewModel.ImportFilesAsync([Fixture("fatura-com-senha-1234.pdf"), samples[0]]);

        Assert.Contains("fatura-com-senha-1234.pdf: pulado", viewModel.Status, StringComparison.Ordinal);
        Assert.True(viewModel.AllCount > 0);
    }

    [AvaloniaFact]
    public async Task Collapsing_the_chart_gives_the_list_more_room()
    {
        var (window, viewModel) = await OpenWindowAsync();
        await viewModel.ImportFilesAsync(WriteSamples());
        viewModel.DismissToastCommand.Execute(null);
        Pump();
        var list = window.FindControl<ListBox>("TransactionList")!;
        var before = list.Bounds.Height;

        viewModel.ToggleChartCommand.Execute(null);
        Pump();

        Assert.True(list.Bounds.Height > before + 150, $"{before} → {list.Bounds.Height}");
        Save(window, "08-grafico-recolhido");

        viewModel.ToggleChartCommand.Execute(null);
        Pump();
        Assert.Equal(before, list.Bounds.Height, precision: 0);
    }

    [AvaloniaFact]
    public async Task Dark_theme_renders()
    {
        var (window, viewModel) = await OpenWindowAsync(ThemeVariant.Dark);
        await viewModel.ImportFilesAsync(WriteSamples());
        await CreateTagsWithRulesAsync(viewModel);
        await viewModel.RefreshSuggestionsAsync();
        viewModel.DismissToastCommand.Execute(null);
        SelectFirst(viewModel, 2);
        Pump();

        Save(window, "03-tema-escuro");
    }

    // ── Auxiliares ───────────────────────────────────────────────────────

    private async Task<(MainWindow Window, MainWindowViewModel ViewModel)> OpenWindowAsync(
        ThemeVariant? theme = null,
        IPasswordPrompt? passwordPrompt = null,
        string? databasePath = null)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = theme ?? ThemeVariant.Light;

        var store = new LedgerStore(databasePath ?? Path.Combine(_directory, $"{Guid.NewGuid():N}.db"));
        var viewModel = new MainWindowViewModel(
            store, new ImportService(store), new NoFilePicker(), passwordPrompt ?? new FakePasswordPrompt(), new EmbeddedDemoData())
        {
            // Sem treino automático em segundo plano: cada teste chama RefreshSuggestionsAsync quando quer.
            SuggestionRefreshDelay = null,
            // Avisos não somem sozinhos: o teste decide quando fechar.
            ToastDuration = null,
        };
        var window = new MainWindow { DataContext = viewModel, Width = 1360, Height = 880 };
        window.Show();
        window.FindDescendantOfType<ColumnChart>()!.AnimationDuration = TimeSpan.Zero;
        await viewModel.LoadAsync();
        Pump();
        return (window, viewModel);
    }

    /// <summary>Cria etiquetas e regras como um usuário faria.</summary>
    private static async Task CreateTagsWithRulesAsync(MainWindowViewModel viewModel)
    {
        foreach (var (name, pattern) in new[]
                 {
                     ("Mercado", "SUPERMERCADO"), ("Transporte", "UBER"), ("Alimentação", "IFOOD"), ("Casa", "ALUGUEL"),
                     ("Contas", "CONTA DE"), ("Assinaturas", "NETFLIX"), ("Saúde", "FARMACIA"), ("Lazer", "CINEMA"),
                 })
        {
            viewModel.NewTagName = name;
            await viewModel.CreateTagCommand.ExecuteAsync(null);
            viewModel.NewRuleTag = viewModel.Tags.Single(t => t.Name == name);
            viewModel.NewRulePattern = pattern;
            await viewModel.CreateRuleCommand.ExecuteAsync(null);
        }
    }

    private static TransactionRowViewModel SelectFirstWithSuggestion(MainWindowViewModel viewModel)
    {
        var row = viewModel.VisibleRows.First(r => r.HasSuggestion);
        SelectOnly(viewModel, row);
        return row;
    }

    /// <summary>Seleciona só esta linha (o modo fila, por exemplo, já deixa a primeira selecionada).</summary>
    private static int SelectOnly(MainWindowViewModel viewModel, TransactionRowViewModel row)
    {
        var index = viewModel.VisibleRows.ToList().IndexOf(row);
        viewModel.Selection.Clear();
        viewModel.Selection.Select(index);
        Pump();
        return index;
    }

    private static List<TransactionRowViewModel> SelectFirst(MainWindowViewModel viewModel, int count)
    {
        viewModel.Selection.Clear();
        viewModel.Selection.SelectRange(0, count - 1);
        Pump();
        return [.. viewModel.VisibleRows.Take(count)];
    }

    private static void FocusRow(Window window, int index) =>
        window.FindControl<ListBox>("TransactionList")!.ContainerFromIndex(index)!.Focus();

    private static CheckBox RowCheckBox(Window window, int index) =>
        window.FindControl<ListBox>("TransactionList")!.ContainerFromIndex(index)!
            .GetVisualDescendants().OfType<CheckBox>().First(c => AutomationName(c) == "Selecionar lançamento");

    private static string? AutomationName(Control control) => Avalonia.Automation.AutomationProperties.GetName(control);

    private static void Click(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Pump();
    }

    private List<string> WriteSamples()
    {
        var paths = new List<string>();
        foreach (var (name, content) in SamplePdfFactory.DemoSet())
        {
            var path = Path.Combine(_directory, name);
            File.WriteAllBytes(path, content);
            paths.Add(path);
        }

        return paths;
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static void HoverChart(Window window)
    {
        var chart = window.FindDescendantOfType<ColumnChart>()!;
        var point = chart.TranslatePoint(new Point(chart.Bounds.Width * 0.62, chart.Bounds.Height * 0.6), window)!.Value;
        window.MouseMove(point, RawInputModifiers.None);
        Pump();
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static void Save(Window window, string name)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        window.CaptureRenderedFrame()?.Save(Path.Combine(directory, $"{name}.png"), PngBitmapEncoderOptions.Default);
    }

    private sealed class NoFilePicker : IFilePicker
    {
        public Task<IReadOnlyList<string>> PickPdfFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);
    }

    /// <summary>Responde à pergunta da senha com as respostas dadas, em ordem; depois, "pular".</summary>
    private sealed class FakePasswordPrompt(params string?[] answers) : IPasswordPrompt
    {
        private readonly Queue<string?> _answers = new(answers);

        public List<(string FileName, bool PreviousAttemptFailed)> Calls { get; } = [];

        public Task<string?> AskAsync(string fileName, bool previousAttemptFailed)
        {
            Calls.Add((fileName, previousAttemptFailed));
            return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : null);
        }
    }
}
