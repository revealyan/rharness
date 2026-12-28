namespace Rharness.Presentation.Notifications;

/// <summary>
/// Общий тост (features 5.4, R0.4): всплывающее сообщение поверх окна, ничего не блокирует, крестик или само гаснет через
/// <see cref="Duration"/>. Один на приложение (переживает переподключение — живёт в <see cref="AppViewModel"/>, в отличие
/// от Shell); следующий тост заменяет предыдущий. Тексты — константы <see cref="ToastTexts"/>. В потоке UI.
/// </summary>
public sealed class ToastViewModel : ViewModelBase
{
    /// <summary>Сколько тост висит сам.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(6);

    private readonly IUiDispatcher _dispatcher;
    private readonly Func<TimeSpan, Task> _delay;
    private string? _text;

    /// <param name="dispatcher">Куда постить автозакрытие; null — синхронно (тесты).</param>
    /// <param name="delay">Ожидание автозакрытия; null — <c>Task.Delay</c> (тесты подставляют управляемое).</param>
    public ToastViewModel(IUiDispatcher? dispatcher = null, Func<TimeSpan, Task>? delay = null)
    {
        _dispatcher = dispatcher ?? SynchronousDispatcher.Instance;
        _delay = delay ?? Task.Delay;
        DismissCommand = new RharnessCommand(Dismiss, () => IsVisible, _dispatcher);
    }

    /// <summary>Текст тоста; null — тоста нет.</summary>
    public string? Text
    {
        get => _text;
        private set
        {
            if (Set(ref _text, value))
            {
                OnPropertyChanged(nameof(IsVisible));
                DismissCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsVisible => Text is not null;

    /// <summary>Закрыть крестиком.</summary>
    public RharnessCommand DismissCommand { get; }

    public void Show(string text)
    {
        Text = text;
        _ = AutoHideAsync(text);
    }

    private async Task AutoHideAsync(string text)
    {
        await _delay(Duration).ConfigureAwait(false);
        _dispatcher.Post(() =>
        {
            if (Text == text)
            {
                Text = null; // за это время не показали другой
            }
        });
    }

    private Task Dismiss()
    {
        Text = null;
        return Task.CompletedTask;
    }
}

/// <summary>Тексты тостов — в одном месте, чтобы писать одинаково.</summary>
public static class ToastTexts
{
    /// <summary>Esc: реплика из очереди супервизора вернулась в инпут (features 1.18).</summary>
    public const string MessageReturned = "Сообщение не успело уйти — возвращено";

    /// <summary>Импорт чужой сессии: файл больше 50 МБ или 20 000 строк — перенесены только последние 2 000 записей (features 2.5).</summary>
    public const string ImportTruncated = "Сессия большая — импортированы только последние 2 000 записей";
}
