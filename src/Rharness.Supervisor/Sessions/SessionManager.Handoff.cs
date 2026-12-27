using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>Перенос (R0.5c): новая сессия — дочка <see cref="ParentId"/> с готовым именем <see cref="Title"/> («→ старое»).</summary>
public sealed record Adoption(string ParentId, string Title);

/// <summary>
/// «Перенос» сессии (features 7.3, развилка 4 закрыта): <c>session/handoff</c> = новая сессия в том же проекте под тем же
/// аккаунтом и моделью с чистым контекстом и саммари предыдущей вместо истории; <c>parentId</c> = старая, имя «→ старое».
/// Развилка 12 закрыта: в R0.5 — только тот же харнес (Claude → Claude), иной → <c>NOT_SUPPORTED handoff:&lt;harness&gt;</c> (Codex — R0.11).
/// </summary>
public sealed partial class SessionManager
{
    /// <summary>Промпт живой сессии: сам харнес делает саммари одним ходом (виден в её транскрипте).</summary>
    public const string HandoffSummaryPrompt =
        "Сделай краткое саммари этой сессии для передачи в новую сессию с чистым контекстом: цель (что хотел человек), что сделано, что делать дальше, ключевые файлы и решения. Только саммари текстом, без инструментов и вопросов.";

    /// <summary>Первый промпт новой сессии: имя старой в кавычках-ёлочках и саммари.</summary>
    public const string HandoffStartPrompt = "Продолжаешь сессию «{0}»: {1}";

    /// <summary>Потолок ожидания хода-саммари живой сессии; истёк — ошибка, старая сессия не тронута.</summary>
    public static readonly TimeSpan HandoffSummaryTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Сколько событий из базы кормится в саммари закрытой (страница истории 500 × 4: начало сессии важнее хвоста).</summary>
    public const int HandoffHistoryLimit = 2000;

    /// <summary>Без микрозапроса (выключен, сеть, OAuth без ключа) новая сессия получает фрагмент переписки такой длины.</summary>
    public const int HandoffExcerptLimit = 4000;

    /// <summary>Безымянной старой сессии — такое имя в промпте и «→ …».</summary>
    public const string UntitledName = "Без имени";

    /// <summary>Имя новой сессии — стрелка + имя старой; у уже перенесённой («→ …») стрелку снимаем, чтобы цепочка не росла («→ → …»).</summary>
    public const string TitleArrow = "→ ";

    /// <summary>Имя старой для промпта и «→ …»: без своей стрелки, безымянной — «Без имени».</summary>
    public static string HandoffSourceName(string? oldTitle) =>
        oldTitle is { } t && t.StartsWith(TitleArrow, StringComparison.Ordinal) ? t[TitleArrow.Length..] : oldTitle ?? UntitledName;

    public async Task<SessionStartResult> HandoffAsync(SessionHandoffParams parms, CancellationToken ct)
    {
        var sessionId = SessionErrors.Require(parms.SessionId, "sessionId");
        var live = FindLive(sessionId);
        var record = live?.Record() ?? store.Find(sessionId) ?? throw SessionErrors.SessionNotFound(sessionId);
        var harness = string.IsNullOrEmpty(parms.TargetHarness) ? record.Harness : parms.TargetHarness;
        if (!string.Equals(harness, record.Harness, StringComparison.Ordinal))
        {
            throw SessionErrors.NotSupported("handoff:" + harness);
        }

        // (а) саммари: живая — сам харнес одним ходом; закрытая, умершая или не ответившая текстом — микрозапрос по переписке
        var transcript = live?.Transcript.Render() ?? TranscriptFromStore(sessionId)?.Render();
        var summary = live is { IsExited: false } ? await SummaryFromHarnessAsync(live, ct).ConfigureAwait(false) : null;
        summary ??= await SummaryFromTranscriptAsync(record.AccountId, record.Model, transcript, ct).ConfigureAwait(false);

        // (б) новая сессия — тот же харнес, проект, аккаунт, модель и режим прав; parentId = старая; первой репликой — саммари
        var oldTitle = HandoffSourceName(record.Title);
        var start = new SessionStartParams(record.Harness, record.ProjectPath, record.AccountId, record.Model, record.PermissionMode,
            Prompt: string.Format(HandoffStartPrompt, oldTitle, summary));
        var result = await StartCoreAsync(start, new Adoption(sessionId, TitleArrow + oldTitle), ct).ConfigureAwait(false);

        // старая закрывается (если жива) — события processState/sessionEnd уйдут в канал до ответа; провал старта её не тронул бы
        if (live is not null && !live.IsExited)
        {
            await CloseAsync(new SessionCloseParams(sessionId), ct).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Живая и свободная: промпт-саммари уходит харнесу, ждём <c>turnEnd</c> (сигнал — после отправки: ход уже начался), текст хода — саммари.</summary>
    private async Task<string?> SummaryFromHarnessAsync(ManagedSession live, CancellationToken ct)
    {
        if (live.State is SessionState.Running or SessionState.Waiting)
        {
            throw SessionErrors.SessionBusy(live.SessionId); // ход идёт — сначала interrupt; иначе промпт-саммари встал бы в очередь
        }

        // не через SendMessageAsync: у безымянной старой сессии промпт-саммари не станет именем
        var entry = await SendToHarnessAsync(live, new UserInput(HandoffSummaryPrompt), DateTime.UtcNow, ct).ConfigureAwait(false);
        if (entry.Access != SendAccess.Sent)
        {
            if (entry.Access == SendAccess.Died)
            {
                throw Died(live);
            }

            throw SessionErrors.SessionBusy(live.SessionId); // ход начался в интервале между проверкой и отправкой
        }

        try
        {
            await live.TurnEnded.WaitAsync(HandoffSummaryTimeout, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new RpcException(HostErrors.InternalError(
                $"Харнес не закончил ход-саммари за {HandoffSummaryTimeout.TotalSeconds:N0} с — перенести не получилось, сессия не тронута."));
        }

        // пусто — процесс умер в середине хода или ответил только инструментами: пусть саммари сделает микрозапрос
        return live.Transcript.LastTurnText is { Length: > 0 } text ? text : null;
    }

    /// <summary>Микрозапрос по переписке (тот же <see cref="ISessionTitler"/>, что имя); не вышло — фрагмент переписки, чтобы перенос работал и без сети.</summary>
    private async Task<string> SummaryFromTranscriptAsync(string accountId, string? model, string? transcript, CancellationToken ct)
    {
        if (titler is not null && transcript is { } text)
        {
            try
            {
                if ((await titler.SummarizeAsync(accountId, model, text, ct).ConfigureAwait(false))?.Trim() is { Length: > 0 } summary)
                {
                    return summary;
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // сеть, 401, пустой ответ — фрагмент
            }
        }

        return transcript is { } t
            ? "Саммари сделать не удалось — фрагмент переписки:\n" + (t.Length <= HandoffExcerptLimit ? t : t[..HandoffExcerptLimit] + "…")
            : "Переписки не было.";
    }

    /// <summary>Переписка закрытой сессии из базы — тем же <see cref="SessionTranscript"/>, что живая.</summary>
    private SessionTranscript? TranscriptFromStore(string sessionId)
    {
        var transcript = new SessionTranscript();
        var any = false;
        foreach (var row in store.Events(sessionId, 0, HandoffHistoryLimit))
        {
            transcript.Apply((SessionEvent)JsonSerializer.Deserialize(row.Json, ProtocolJson.Wire.SessionEvent)!);
            any = true;
        }

        return any ? transcript : null;
    }
}
