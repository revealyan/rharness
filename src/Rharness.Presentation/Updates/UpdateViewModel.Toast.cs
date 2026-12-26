using System.Windows.Input;

namespace Rharness.Presentation.Updates;

/// <summary>
/// Тост обновления — всплывающее сообщение поверх окна (ничего не блокирует): текст, необязательная кнопка действия
/// («Обновить» у «Пришла обнова X»), закрытие крестиком или само через <see cref="ToastDuration"/>. В потоке UI.
/// </summary>
public sealed partial class UpdateViewModel
{
    /// <summary>Сколько тост висит сам (feature 5.4 «уведомления» — общие тосты позже, R0.4).</summary>
    public static readonly TimeSpan ToastDuration = TimeSpan.FromSeconds(8);

    private string? _toastText;
    private string? _toastActionText;
    private ICommand? _toastAction;

    /// <summary>Текст тоста; null — тоста нет.</summary>
    public string? ToastText
    {
        get => _toastText;
        private set
        {
            if (Set(ref _toastText, value))
            {
                RaiseChanged(nameof(IsToastVisible));
                DismissToastCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Надпись кнопки действия («Обновить»); null — кнопки нет (тост «Обновлено до X»).</summary>
    public string? ToastActionText
    {
        get => _toastActionText;
        private set => Set(ref _toastActionText, value);
    }

    /// <summary>Команда кнопки действия — та же <see cref="UpdateCommand"/>, что и на карточке (с вопросом при живых сессиях).</summary>
    public ICommand? ToastAction
    {
        get => _toastAction;
        private set => Set(ref _toastAction, value);
    }

    public bool IsToastVisible => ToastText is not null;

    private void ShowToast(string text, string? actionText = null, ICommand? action = null)
    {
        ToastText = text;
        ToastActionText = actionText;
        ToastAction = action;
        _ = AutoHideToastAsync(text);
    }

    private void DismissToast()
    {
        ToastText = null;
        ToastActionText = null;
        ToastAction = null;
    }

    /// <summary>Через <see cref="ToastDuration"/> закрывает, только если за это время не показали другой тост.</summary>
    private async Task AutoHideToastAsync(string text)
    {
        await _delay(ToastDuration).ConfigureAwait(false);
        _dispatcher.Post(() =>
        {
            if (ToastText == text)
            {
                DismissToast();
            }
        });
    }
}
