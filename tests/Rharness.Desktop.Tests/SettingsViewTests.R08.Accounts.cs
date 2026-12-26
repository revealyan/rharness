using System.Text.Json;
using Avalonia.Controls;
using Rharness.Desktop.Views.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>R0.8d: настройки · Аккаунты — карточки по кадру v2 «12» (имя, сводка, действия), разворот моделей, форма, «База по умолчанию»; снимки r08-settings-accounts*.</summary>
public sealed partial class SettingsViewTests
{
    private const string TwoKeyAccounts =
        """{"accounts":[{"id":"acc_1","harness":"claude","name":"Мой Z.ai","kind":"apiKey","status":"valid","provider":"zai","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"},{"id":"acc_2","harness":"claude","name":"Claude API","kind":"apiKey","status":"unknown","provider":"anthropic","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"},{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid","detail":"C:\\Users\\me\\.claude\\.credentials.json"}]}""";

    private const string ZaiModels =
        """{"accountId":"acc_1","models":[{"id":"glm-4.6","displayName":"GLM-4.6"},{"id":"glm-4.5-air"},{"id":"glm-4.5v"},{"id":"glm-z1-flash"},{"id":"ft-custom-x"}],"fetchedAt":"2026-12-26T12:00:00.000Z","fromCache":false}""";

    /// <summary>Handshake R0.8 (кнопка «Добавить аккаунт», селекты базы).</summary>
    private static void HandshakeR08(FakeSupervisor fake) => fake.On(Methods.Initialize, request =>
        RpcMessage.Success(request.Id!.Value, JsonDocument.Parse(FakeSupervisor.HandshakeR08).RootElement.Clone()));

    [Fact]
    public async Task R08_Accounts_cards_models_editor_and_defaults_block()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            HandshakeR08(fake);
            fake.On(Methods.AccountsList, TwoKeyAccounts);
            fake.On(Methods.AccountsDetect, TwoKeyAccounts); // подключение ищет аккаунты само
            fake.On(Methods.AccountsModels, ZaiModels);
            fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var tab = app.Settings!.Accounts;
            await Ui.UntilAsync(() => tab.Accounts.Count == 3 && !tab.IsBusy);
            await app.OpenSettings(tab);
            window.UpdateLayout();
            Assert.True(window.Button(tab.NewAccountCommand).IsEffectivelyVisible); // capability accounts.apiKey
            Assert.Equal(3, window.All<AccountCardView>(view => view.IsEffectivelyVisible).Count);
            Assert.NotNull(window.VisibleText("Мой Z.ai"));
            Assert.NotNull(window.VisibleText("claude · API-ключ · Z.ai"));
            Assert.NotNull(window.VisibleText("claude · OAuth · родной конфиг"));
            Assert.True(window.Find<DefaultSessionBlockView>()!.IsEffectivelyVisible); // «База по умолчанию»
            var zai = tab.Accounts[0];
            var oauth = tab.Accounts[2];
            Assert.True(window.Button(zai.EditCommand).IsEffectivelyVisible);
            Assert.True(window.Button(zai.DeleteCommand).IsEffectivelyVisible);
            Assert.Empty(window.All<Button>(button => button.Command == oauth.EditCommand && button.IsEffectivelyVisible)); // native не редактируем
            window.Snapshot("r08-settings-accounts");

            window.Click(window.Button(zai.ToggleModelsCommand)); // «модели» → список сам
            await Ui.UntilAsync(() => zai.AreModelsOpen && zai.Models.HasModels);
            window.UpdateLayout();
            Assert.True(window.Find<AccountModelsView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("glm-4.6"));
            Assert.Empty(window.All<TextBlock>(text => text.Text == "ft-custom-x" && text.IsEffectivelyVisible)); // «другие» — за «показать все»
            window.Click(window.Button(zai.Models.ToggleShowAllCommand));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(zai.Models.ShowAll);
            Assert.NotNull(window.VisibleText("ft-custom-x"));
            window.Snapshot("r08-settings-accounts-models");

            window.Click(window.Button(tab.NewAccountCommand));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(window.Find<AccountEditorView>()!.IsEffectivelyVisible);
            Assert.False(window.Find<AccountCardView>()!.IsEffectivelyVisible); // список скрыт за формой
            Assert.NotNull(window.VisibleText("Новый аккаунт"));
            Assert.True(window.Button(tab.Editor!.ToggleBaseUrlCommand).IsEffectivelyVisible); // «изменить адрес»
            window.Snapshot("r08-settings-accounts-editor");
            window.Click(window.Button(tab.Editor!.CancelCommand));
            await Ui.Flush();
            Assert.Null(tab.Editor);
            window.UpdateLayout();
            Assert.True(window.Find<AccountCardView>()!.IsEffectivelyVisible);
        });
    }
}
