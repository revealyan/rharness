using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// Фейковый источник имён и саммари (R0.5c): запоминает запросы (аккаунт, модель, переписка), отвечает по функции
/// (<see cref="OnTitle"/> по номеру попытки; по умолчанию — «Имя от модели»), может ждать разрешения (<see cref="Gate"/>),
/// чтобы тест переименовал сессию до ответа модели.
/// </summary>
internal sealed class FakeSessionTitler : ISessionTitler
{
    public List<(string AccountId, string? Model, string Transcript)> TitleRequests { get; } = [];

    public List<(string AccountId, string? Model, string Transcript)> SummaryRequests { get; } = [];

    /// <summary>Ответ на n-ю попытку (1-based); null — «Имя от модели».</summary>
    public Func<int, string?>? OnTitle { get; set; }

    public string SummaryAnswer { get; set; } = "Цель: проверить перенос. Сделано: всё. Дальше: ничего. Файлы: нет.";

    /// <summary>Если задан — запрос имени ждёт его завершения (тест решает, когда модель ответит).</summary>
    public TaskCompletionSource<string?>? Gate { get; set; }

    /// <summary>Сколько запросов имени завершено (ответ отдан в менеджер).</summary>
    public int Answered { get; private set; }

    public async Task<string?> SuggestTitleAsync(string accountId, string? sessionModel, string transcript, CancellationToken ct)
    {
        TitleRequests.Add((accountId, sessionModel, transcript));
        string? answer;
        if (Gate is { } gate)
        {
            answer = await gate.Task;
        }
        else
        {
            answer = OnTitle is { } onTitle ? onTitle(TitleRequests.Count) : "Имя от модели";
        }

        Answered++;
        return answer;
    }

    public Task<string?> SummarizeAsync(string accountId, string? sessionModel, string transcript, CancellationToken ct)
    {
        SummaryRequests.Add((accountId, sessionModel, transcript));
        return Task.FromResult<string?>(SummaryAnswer);
    }
}
