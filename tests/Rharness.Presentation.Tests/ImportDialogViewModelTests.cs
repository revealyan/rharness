using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.4b: диалог «Импорт чужих сессий» (features 2.5): <c>foreign/list</c> по харнесу, строки (имя · папка · когда · реплики),
/// поиск по имени и папке, уже импортированные — серым и не импортируются; «Импортировать» → <c>foreign/import</c> → событие
/// <see cref="ImportDialogViewModel.Imported"/> с результатом (включая <see cref="ForeignImportResult.Truncated"/>). Старый
/// супервизор без <c>foreign/*</c> — ошибка текстом, диалог не пустой.
/// </summary>
public class ImportDialogViewModelTests
{
    private const string List =
        """{"sessions":[{"nativeId":"n-1","projectPath":"C:\\work\\alpha","title":"Рефакторинг","startedAt":"2026-12-27T10:00:00Z","lastAt":"2026-12-27T11:30:00Z","messageCount":42,"version":"2.1.229","isSidechain":false,"sizeBytes":204800},{"nativeId":"n-2","projectPath":"C:\\work\\beta","title":null,"startedAt":"2026-12-26T10:00:00Z","lastAt":"2026-12-26T10:05:00Z","messageCount":3,"isSidechain":false,"imported":true},{"nativeId":"n-3","projectPath":"C:\\work\\alpha-big","title":"Гигант","startedAt":"2026-12-01T10:00:00Z","lastAt":"2026-12-20T10:05:00Z","messageCount":5000,"isSidechain":false,"sampled":true,"sizeBytes":83886080}],"importedCount":1}""";

    [Fact]
    public async Task Импорт_СписокПоискУжеИмпортированные_ИмпортСобытие()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ForeignList, List);
            s.On(Methods.ForeignImport, """{"sessionId":"s_imp","eventCount":120,"skippedLines":3,"truncated":false}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var dialog = new ImportDialogViewModel(app.Client!, SynchronousDispatcher.Instance, "claude");
        Assert.False(dialog.IsOpen);
        Assert.False(dialog.ImportCommand.CanExecute);

        await dialog.OpenAsync();
        Assert.True(dialog.IsOpen);
        Assert.False(dialog.IsLoading);
        var parms = PresentationTest.Params(supervisor.Request(Methods.ForeignList), ProtocolJson.Wire.ForeignListParams);
        Assert.Equal(("claude", false), (parms.Harness, parms.IncludeImported));
        Assert.Equal(3, dialog.Items.Count);
        Assert.Equal(1, dialog.ImportedCount);
        var first = dialog.Items[0];
        Assert.Equal(("Рефакторинг", "alpha", "42 реплики", false), (first.Title, first.ProjectName, Formatting.Count(42, "реплика", "реплики", "реплик"), first.Imported));
        Assert.Contains("200 КБ", first.SummaryText);
        Assert.Equal("Без имени", dialog.Items[1].Title); // без title
        Assert.StartsWith("≥ 5000 реплик", dialog.Items[2].SummaryText); // sampled — нижняя граница
        Assert.Same(first, dialog.Selected); // первая строка выделена
        Assert.True(dialog.ImportCommand.CanExecute);
        Assert.Null(dialog.Error);

        dialog.SearchText = "BETA"; // поиск по папке без учёта регистра
        Assert.Equal(["n-2"], dialog.Items.Select(item => item.NativeId).ToArray());
        Assert.Same(dialog.Items[0], dialog.Selected);
        Assert.False(dialog.ImportCommand.CanExecute); // уже импортированная — не предлагаем
        dialog.SearchText = "ничего-такого";
        Assert.False(dialog.HasItems);
        dialog.SearchText = string.Empty;
        Assert.True(dialog.HasItems);

        ForeignImportResult? imported = null;
        dialog.Imported += result => imported = result;
        dialog.Selected = dialog.Items[2];
        await dialog.ImportAsync();
        var import = PresentationTest.Params(supervisor.Request(Methods.ForeignImport), ProtocolJson.Wire.ForeignImportParams);
        Assert.Equal(("claude", "n-3"), (import.Harness, import.NativeId));
        Assert.False(dialog.IsOpen); // закрылся
        Assert.NotNull(imported);
        Assert.Equal(("s_imp", 120, false), (imported!.SessionId, imported.EventCount, imported.Truncated));
    }

    [Fact]
    public async Task Импорт_ОшибкаСписка_ИмпортаИКанала_Текстом()
    {
        var failImport = false;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ForeignList, List);
            s.On(Methods.ForeignImport, request => failImport
                ? FakeSupervisor.Fail(request, -32602, "bad", """{"field":"nativeId","reason":"notFound"}""")
                : FakeSupervisor.Ok(request, """{"sessionId":"s_x","eventCount":1,"skippedLines":0,"truncated":true}"""));
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var dialog = new ImportDialogViewModel(app.Client!, SynchronousDispatcher.Instance, "claude");
        await dialog.OpenAsync();

        failImport = true;
        await dialog.ImportAsync();
        Assert.True(dialog.IsOpen); // ошибка — диалог остаётся
        Assert.Equal("Чужая сессия не найдена в родном хранилище — возможно, файл удалён. Обновите список.", dialog.Error); // nativeId notFound — по-русски
        Assert.True(dialog.ImportCommand.CanExecute); // снова можно

        failImport = false;
        ForeignImportResult? imported = null;
        dialog.Imported += result => imported = result;
        await dialog.ImportAsync();
        Assert.True(imported!.Truncated);
    }

    [Fact]
    public async Task Импорт_СтарыйСупервизорБезForeign_ОшибкаТекстом()
    {
        await using var supervisor = new FakeSupervisor(); // foreign/list не отвечает → -32601
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var dialog = new ImportDialogViewModel(app.Client!, SynchronousDispatcher.Instance, "claude");
        await dialog.OpenAsync();
        Assert.True(dialog.IsOpen);
        Assert.False(dialog.IsLoading);
        Assert.False(dialog.HasItems);
        Assert.NotNull(dialog.Error);
        Assert.False(dialog.ImportCommand.CanExecute);
    }
}
