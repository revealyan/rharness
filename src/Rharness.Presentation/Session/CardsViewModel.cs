using System.Collections.ObjectModel;

namespace Rharness.Presentation.Session;

/// <summary>
/// Колонка карточек справа (features 10.4). В сборке 1 — только «Изменения» и «Процесс»; остальные (Файлы, Терминал,
/// Браузер, Приложение, Контекст) и меню «Добавить карточку» с порядком — v1. Видимость каждой карточки — <see cref="CardViewModelBase.IsVisible"/>.
/// </summary>
public sealed class CardsViewModel : ViewModelBase
{
    public ObservableCollection<CardViewModelBase> Cards { get; } = [];

    public ChangesCardViewModel Changes { get; } = new();

    public ProcessCardViewModel Process { get; } = new();

    public CardsViewModel()
    {
        Cards.Add(Changes);
        Cards.Add(Process);
    }
}
