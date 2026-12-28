using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Settings;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.12c — полировка настроек (v2 «12 · Настройки»): пункт навигации 40 px с отступом 12 и иконкой 16 в своей колонке, заголовок
/// «НАСТРОЙКИ» на линии иконок, выбранное — белое 10 %; форма — подпись meta 13 dim над полем 34 с фоном (`.field`), селект — поле
/// «Стекла» с текстом обычного начертания.
/// </summary>
public sealed partial class SettingsViewTests
{
    [Fact]
    public async Task R12c_Navigation_item_40px_icon_column_and_header_on_icon_line()
    {
        var supervisor = new FakeSupervisor();
        await using var _ = supervisor;
        await SettingsAsync(supervisor, (app, window) =>
        {
            window.UpdateLayout();
            var tabs = app.Settings!.Tabs;
            var nav = window.Find<ListBox>(list => ReferenceEquals(list.ItemsSource, tabs))!;
            var items = nav.All<ListBoxItem>().Where(item => item.IsEffectivelyVisible).ToList();
            Assert.Equal(tabs.Count, items.Count);

            var first = items[0];
            Assert.Equal(40, first.Bounds.Height); // высота пункта (было 36)
            Assert.Equal(new Thickness(12, 0), first.Padding); // отступ 12
            var icon = first.Find<StekloIcon>()!;
            Assert.Equal(16, icon.Bounds.Width);
            var label = first.Find<TextBlock>(block => block.Text == tabs[0].Title)!;
            var iconX = icon.TranslatePoint(default, first)!.Value.X;
            Assert.Equal(iconX + 16 + 12, label.TranslatePoint(default, first)!.Value.X, 1); // иконка 16 в колонке, подпись через 12
            Assert.Equal(14, label.FontSize); // Medium 14 (базовый стиль TextBlock даёт 15 — в шаблоне явно)

            // зазор между пунктами 4 (Margin 8,2)
            var y0 = items[0].TranslatePoint(default, window)!.Value.Y;
            var y1 = items[1].TranslatePoint(default, window)!.Value.Y;
            Assert.Equal(44, y1 - y0, 1);

            // заголовок «НАСТРОЙКИ» — meta 13 на линии иконок пунктов
            var header = window.Find<TextBlock>(block => block.Text == "НАСТРОЙКИ")!;
            Assert.Equal(icon.TranslatePoint(default, window)!.Value.X, header.TranslatePoint(default, window)!.Value.X, 1);
            Assert.Equal(13, header.FontSize);

            // выбранное — заливка белое 10 % и рамка-линия (не системный синий Fluent)
            var selected = items.Single(item => ReferenceEquals(item.DataContext, app.Settings.SelectedTab));
            var presenter = selected.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            var fill = Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background);
            Assert.Equal(0x1A, fill.Color.A);
            Assert.Equal(0xFF, fill.Color.R);
            var line = Assert.IsAssignableFrom<ISolidColorBrush>(presenter.BorderBrush);
            Assert.Equal(0x2B, line.Color.A);
            window.Snapshot("r12c-settings-nav");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task R12c_Form_label_above_field_select_is_steklo_field()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            HandshakeR08(fake);
            fake.On(Methods.AccountsList, TwoKeyAccounts);
            fake.On(Methods.AccountsDetect, TwoKeyAccounts);
            fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var tab = app.Settings!.Accounts;
            await Ui.UntilAsync(() => tab.Accounts.Count == 3 && !tab.IsBusy);
            await app.OpenSettings(tab);
            window.UpdateLayout();
            window.Snapshot("r12c-accounts"); // карточки-строки, «База по умолчанию» — поля справа
            window.Click(window.Button(tab.NewAccountCommand));
            await Ui.Flush();
            window.UpdateLayout();
            var form = window.Find<AccountEditorView>()!;
            Assert.True(form.IsEffectivelyVisible);

            // подпись «Имя» — meta 13 dim; поле — под ней через 6, высота 34, с фоном «Стекла» (было прозрачное — невидимое)
            var label = form.Find<TextBlock>(block => block.Text == "Имя")!;
            Assert.Equal(13, label.FontSize);
            var field = form.Find<TextBox>(box => ReferenceEquals(box.DataContext, tab.Editor) && box.Watermark == "как назвать аккаунт")!;
            var labelBottom = label.TranslatePoint(new Point(0, label.Bounds.Height), form)!.Value.Y;
            var fieldTop = field.TranslatePoint(default, form)!.Value.Y;
            Assert.InRange(fieldTop - labelBottom, 4, 6);
            Assert.Equal(34, field.Bounds.Height);
            var fill = Assert.IsAssignableFrom<ISolidColorBrush>(field.Background);
            Assert.NotEqual(Colors.Transparent, fill.Color);
            Assert.Equal(0x28, fill.Color.R);

            // селект провайдера — под подписью «Провайдер», 32 px, тот же фон, текст 15 обычного начертания
            var providerLabel = form.Find<TextBlock>(block => block.Text == "Провайдер")!;
            var combo = form.Find<ComboBox>(box => ReferenceEquals(box.ItemsSource, AccountEditorViewModel.Providers))!;
            var providerBottom = providerLabel.TranslatePoint(new Point(0, providerLabel.Bounds.Height), form)!.Value.Y;
            Assert.InRange(combo.TranslatePoint(default, form)!.Value.Y - providerBottom, 4, 6);
            Assert.Equal(32, combo.Bounds.Height);
            var comboText = combo.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == "Anthropic");
            Assert.Equal(FontWeight.Normal, comboText.FontWeight);
            Assert.Equal(15, comboText.FontSize);
            window.Snapshot("r12c-accounts-editor");
        });
    }

    /// <summary>Кадры «Общие» и «О программе» (с обновлятором) для разбора R0.12c: чекбокс «Стекла», подписи meta/label, шапка display.</summary>
    [Fact]
    public async Task R12c_General_and_about_tabs_snapshots()
    {
        var supervisor = new FakeSupervisor();
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var settings = app.Settings!;
            await app.OpenSettings(settings.General);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Супервизор")); // карточка режима — шаблон инлайном в SettingsView
            var check = window.Find<CheckBox>(box => box.IsEffectivelyVisible)!;
            Assert.Equal(14, check.FontSize);
            Assert.Equal(28, window.All<TextBlock>(block => block.Text == settings.General.Title).Max(block => block.FontSize)); // display
            window.Snapshot("r12c-general");

            await app.OpenSettings(settings.About);
            window.UpdateLayout();
            Assert.True(window.Find<AboutTabView>()!.IsEffectivelyVisible);
            Assert.Equal(28, window.All<TextBlock>(block => block.Text == settings.About.Title).Max(block => block.FontSize));
            window.Snapshot("r12c-about");
        }, updater: new StubUpdater());
    }
}
