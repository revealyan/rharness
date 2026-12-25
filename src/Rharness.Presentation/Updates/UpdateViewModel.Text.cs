namespace Rharness.Presentation.Updates;

/// <summary>Вычисляемые признаки и тексты для UI: занятость, карточка сайдбара, статус и надпись кнопки вкладки «О программе».</summary>
public sealed partial class UpdateViewModel
{
    public bool IsBusy => State is UpdateState.Checking or UpdateState.Downloading;

    public bool IsChecking => State == UpdateState.Checking;

    public bool IsDownloading => State == UpdateState.Downloading;

    /// <summary>Карточка в сайдбаре: есть что предложить — скачать или перезапустить.</summary>
    public bool IsAvailable => IsInstalled && State is UpdateState.Available or UpdateState.Downloading or UpdateState.ReadyToRestart;

    /// <summary>Карточка в сайдбаре, коротко: «Доступна версия X» · «Скачивание · N %» · «Версия X готова».</summary>
    public string CardText => ConfirmBeforeRestart
        ? "Живые сессии умрут после перезапуска. Продолжить?"
        : State switch
        {
            UpdateState.Downloading => $"Скачивание · {Progress}%",
            UpdateState.ReadyToRestart => $"Версия {Update?.Version} готова",
            _ => $"Доступна версия {Update?.Version}",
        };

    public string StatusText => State switch
    {
        UpdateState.NotChecked => IsInstalled ? "Обновления не проверялись." : "Запущено не из установленной копии — обновления недоступны.",
        UpdateState.Checking => "Проверяем…",
        UpdateState.UpToDate => "У вас последняя версия.",
        UpdateState.Available => $"Доступна версия {Update?.Version}.",
        UpdateState.Downloading => $"Скачивание · {Progress}%",
        UpdateState.ReadyToRestart => $"Версия {Update?.Version} скачана — готово к перезапуску.",
        _ => "Не получилось.",
    };

    /// <summary>Текст кнопки: «Обновить» → «Скачивание · N %» → «Обновить и перезапустить».</summary>
    public string ActionText => State switch
    {
        UpdateState.Downloading => $"Скачивание · {Progress}%",
        UpdateState.ReadyToRestart => "Обновить и перезапустить",
        _ => "Обновить",
    };
}
