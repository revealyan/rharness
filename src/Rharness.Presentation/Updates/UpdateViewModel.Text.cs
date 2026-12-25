namespace Rharness.Presentation.Updates;

/// <summary>Тексты для UI: карточка сайдбара, вопрос при живых сессиях, статус и надпись кнопки вкладки «О программе».</summary>
public sealed partial class UpdateViewModel
{
    /// <summary>Карточка в сайдбаре: «Пришла обнова X» · «Скачивается X · N %» · «Не получилось скачать X»; при живых сессиях — вопрос.</summary>
    public string CardText => ConfirmBeforeRestart
        ? ConfirmText
        : State switch
        {
            UpdateState.Downloading => $"Скачивается {Update?.Version} · {Progress}%",
            UpdateState.DownloadFailed => $"Не получилось скачать {Update?.Version}",
            _ => $"Пришла обнова {Update?.Version}",
        };

    /// <summary>«Живых сессий: N — при обновлении они будут закрыты. Обновить?» (режим child: сессии умирают с супервизором, АДР-002).</summary>
    public string ConfirmText => $"Живых сессий: {LiveSessionsAtConfirm} — при обновлении они будут закрыты. Обновить?";

    /// <summary>Вкладке «О программе» кнопка «Обновить» нужна и при отложенной карточке («напомнить позже» — только про карточку).</summary>
    public bool HasUpdate => IsInstalled && Update is not null
        && State is UpdateState.Available or UpdateState.Downloading or UpdateState.ReadyToRestart or UpdateState.DownloadFailed;

    public string StatusText => State switch
    {
        UpdateState.NotChecked => IsInstalled ? "Обновления не проверялись." : "Запущено не из установленной копии — обновления недоступны.",
        UpdateState.Checking => "Проверяем…",
        UpdateState.UpToDate => Settings.SkippedVersion is { } skipped && Update?.Version == skipped
            ? $"У вас последняя версия. Версия {skipped} пропущена — до следующей."
            : "У вас последняя версия.",
        UpdateState.Available => $"Доступна версия {Update?.Version} — скачиваем…",
        UpdateState.Downloading => $"Скачивание · {Progress}%",
        UpdateState.ReadyToRestart => IsPostponed
            ? $"Версия {Update?.Version} скачана — напомним через день."
            : $"Версия {Update?.Version} скачана — готово к перезапуску.",
        UpdateState.DownloadFailed => $"Не получилось скачать версию {Update?.Version}.",
        _ => "Не получилось проверить обновления.",
    };

    /// <summary>Текст кнопки: «Обновить» → «Скачивание · N %» → «Обновить»; после сбоя загрузки — «Повторить».</summary>
    public string ActionText => State switch
    {
        UpdateState.Downloading => $"Скачивание · {Progress}%",
        UpdateState.DownloadFailed => "Повторить",
        _ => "Обновить",
    };
}
