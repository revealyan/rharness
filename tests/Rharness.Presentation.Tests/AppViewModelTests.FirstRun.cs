using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Баг-лист 8: первый запуск из коробки — аккаунты обнаруживаются при подключении, баннер видит реальное состояние.</summary>
public partial class AppViewModelTests
{
    [Fact]
    public async Task Подключение_СамоЗапускаетDetect_БаннерПоРеальномуСостоянию()
    {
        // супервизор знает аккаунты только после detect (кэш пуст, пока его не попросили)
        var detected = false;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsList, request => FakeSupervisor.Ok(request, detected ? SettingsViewModelTests.Accounts : """{"accounts":[]}"""));
            s.On(Methods.AccountsDetect, request =>
            {
                detected = true;
                return FakeSupervisor.Ok(request, SettingsViewModelTests.Accounts);
            });
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        });

        await using var app = await PresentationTest.ConnectAsync(supervisor);

        Assert.Equal(1, supervisor.Count(Methods.AccountsDetect)); // сами, без кнопки «Обнаружить»
        Assert.Equal(2, app.Settings!.Accounts.Accounts.Count);
        Assert.StartsWith("Найдено: 2", app.Settings.Accounts.StatusText);
        Assert.Null(app.Settings.Accounts.Error);
        Assert.True(app.IsConfigured); // аккаунт рабочий, харнес установлен — баннера первого запуска нет
        Assert.False(app.ShowFirstRunBanner);
        Assert.Equal(2, app.Shell!.NewSession().Composer.Account.TypedOptions.Count); // и в чип черновика
    }
}
