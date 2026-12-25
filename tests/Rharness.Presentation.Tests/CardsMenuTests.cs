using System.ComponentModel;
using Rharness.Presentation.Session;

namespace Rharness.Presentation.Tests;

/// <summary>«+ Карточка» (feature 10.4): галочки реально переключают видимость карточек; «позже» — некликабельные.</summary>
public class CardsMenuTests
{
    [Fact]
    public void МенюКарточек_ГалочкиПереключаютВидимость_ЗаглушкиНедоступны()
    {
        var cards = new CardsViewModel();
        Assert.Equal(["Изменения", "Процесс", "Файлы", "Терминал", "Браузер", "Приложение"], cards.Menu.Select(item => item.Title).ToArray());

        var changes = cards.Menu[0];
        Assert.True(changes.IsAvailable);
        Assert.True(changes.IsChecked); // обе карточки видны по умолчанию
        var raised = 0;
        changes.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CardMenuItemViewModel.IsChecked))
            {
                raised++;
            }
        };

        changes.IsChecked = false; // сняли галочку в меню
        Assert.False(cards.Changes.IsVisible);
        Assert.False(changes.IsChecked);
        cards.Changes.IsVisible = true; // скрыли/показали иначе — галочка следует
        Assert.True(changes.IsChecked);
        Assert.Equal(2, raised);

        var files = cards.Menu[2];
        Assert.Equal(("позже", false, false), (files.Hint, files.IsAvailable, files.IsChecked));
        files.IsChecked = true; // некликабельный: ничего не меняется
        Assert.False(files.IsChecked);
        Assert.Equal(2, cards.Cards.Count); // заглушки в колонку не попадают
    }
}
