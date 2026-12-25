using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Rharness.Presentation;

/// <summary>
/// База view-model оболочки: <see cref="INotifyPropertyChanged"/> и установка поля с уведомлением только при изменении.
/// Потоки: свойства меняются в потоке UI — события канала приходят в потоке чтения и перебрасываются через
/// <see cref="IUiDispatcher"/>; результаты await — тоже. В тестах dispatcher синхронный, поэтому изменения видны сразу
/// после барьера (запрос-ответ, отправленный после уведомлений).
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Присваивает поле и поднимает <see cref="PropertyChanged"/>, если значение изменилось; true — изменилось.</summary>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>Уведомление о свойстве — по умолчанию о том, из которого вызвано.</summary>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>Уведомление о нескольких вычисляемых свойствах, зависящих от одного изменения.</summary>
    protected void RaiseChanged(params string[] propertyNames)
    {
        foreach (var name in propertyNames)
        {
            OnPropertyChanged(name);
        }
    }
}
