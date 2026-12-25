using System.Collections.ObjectModel;

namespace Rharness.Presentation.Session;

/// <summary>
/// Пункт меню «+ Карточка» (feature 10.4): галочка ⇄ видимость карточки (<see cref="IsChecked"/> двусторонний —
/// карточка, скрытая иначе, снимает галочку); пункты без карточки («Файлы», «Терминал»…) — тусклые с подписью
/// <see cref="Hint"/> («позже»), некликабельные (<see cref="IsAvailable"/> false).
/// </summary>
public sealed class CardMenuItemViewModel(string title, CardViewModelBase? card, string? hint = null) : ViewModelBase
{
    public string Title { get; } = title;

    public string? Hint { get; } = hint;

    public CardViewModelBase? Card { get; } = card;

    public bool IsAvailable => Card is not null;

    public bool IsChecked
    {
        get => Card?.IsVisible ?? false;
        set
        {
            // уведомление придёт от карточки (CardsViewModel слушает IsVisible) — одного раза достаточно
            if (Card is { } visible && visible.IsVisible != value)
            {
                visible.IsVisible = value;
            }
        }
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsChecked));
}

/// <summary>
/// Колонка карточек справа (features 10.4). В сборке 1 — «Изменения» и «Процесс»; состав и порядок задаст меню «+ Карточка»
/// (<see cref="Menu"/>): пункты с галочками показывают/прячут карточку, «Файлы», «Терминал», «Браузер», «Приложение» — позже.
/// Видимость каждой карточки — <see cref="CardViewModelBase.IsVisible"/>.
/// </summary>
public sealed class CardsViewModel : ViewModelBase
{
    public ObservableCollection<CardViewModelBase> Cards { get; } = [];

    public ChangesCardViewModel Changes { get; } = new();

    public ProcessCardViewModel Process { get; } = new();

    /// <summary>Меню «+ Карточка»: сначала реальные карточки, потом заглушки «позже».</summary>
    public IReadOnlyList<CardMenuItemViewModel> Menu { get; }

    public CardsViewModel()
    {
        Cards.Add(Changes);
        Cards.Add(Process);
        Menu =
        [
            Item("Изменения", Changes),
            Item("Процесс", Process),
            new("Файлы", null, "позже"),
            new("Терминал", null, "позже"),
            new("Браузер", null, "позже"),
            new("Приложение", null, "позже"),
        ];
    }

    private CardMenuItemViewModel Item(string title, CardViewModelBase card)
    {
        var item = new CardMenuItemViewModel(title, card);
        card.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CardViewModelBase.IsVisible))
            {
                item.Refresh();
            }
        };
        return item;
    }
}
