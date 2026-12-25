using System.Text.Json;
using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Метаданные именованных аккаунтов: создать / список / найти / изменить / удалить; файл без секрета; переживает перезапуск; битый файл — ошибка.</summary>
public class AccountStoreTests
{
    [Fact]
    public void Добавить_СписокПоВремениСоздания_НайтиПоИд()
    {
        var setup = new KeyAccountsTestSetup();
        var older = setup.AddKey(AccountProvider.Anthropic, createdAt: new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc));
        var newer = setup.AddKey(AccountProvider.Zai, baseUrl: "https://gw.example/anthropic", createdAt: new DateTime(2026, 12, 26, 11, 0, 0, DateTimeKind.Utc));

        var listed = setup.Store.List();

        Assert.Equal([older.Id, newer.Id], listed.Select(record => record.Id).ToArray());
        Assert.StartsWith("acc_", older.Id);
        Assert.Equal(AccountProvider.Zai, setup.Store.Find(newer.Id)!.Provider);
        Assert.Null(setup.Store.Find("acc_nope"));
    }

    [Fact]
    public void Файл_МетаданныеБезСекрета_ПереживаетПерезапуск_АтомарнаяЗаписьБезTmp()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Openai, name: "Мой OpenAI");

        var json = setup.AccountsJson;
        Assert.DoesNotContain(KeyAccountsTestSetup.Secret, json); // секрет — не в метаданных
        Assert.Contains("\"provider\":\"Openai\"", json);
        Assert.Contains("\"name\":\"Мой OpenAI\"", json);
        Assert.False(setup.FileSystem.FileExists(setup.Paths.AccountsFile + AtomicFile.TemporarySuffix));

        var reloaded = new AccountStore(setup.FileSystem, setup.Paths); // «перезапуск супервизора» — тот же каталог данных
        Assert.Equal(record, reloaded.Find(record.Id));
    }

    [Fact]
    public void Изменить_ЗаменяяетЗапись_ПишетФайл()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Anthropic);

        var updated = setup.Store.Update(record with { Name = "Рабочий", Status = AccountStatus.Valid, LastValidatedAt = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc) });

        Assert.Equal("Рабочий", setup.Store.Find(record.Id)!.Name);
        Assert.Equal(AccountStatus.Valid, updated.Status);
        Assert.Contains("\"status\":\"Valid\"", setup.AccountsJson);
        Assert.Throws<KeyNotFoundException>(() => setup.Store.Update(record with { Id = "acc_nope" }));
    }

    [Fact]
    public void Удалить_ЗаписьУходит_ФайлПереписан_ПовторноНеОшибка()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Zai);

        Assert.True(setup.Store.Delete(record.Id));
        Assert.Empty(setup.Store.List());
        Assert.Equal("""{"version":1,"accounts":[]}""", setup.AccountsJson);
        Assert.False(setup.Store.Delete(record.Id));
    }

    [Fact]
    public void ДубликатИд_Ошибка()
    {
        var setup = new KeyAccountsTestSetup();
        var record = setup.AddKey(AccountProvider.Anthropic);

        Assert.Throws<InvalidOperationException>(() => setup.Store.Add(record with { Name = "ещё" }));
        Assert.Single(setup.Store.List());
    }

    [Fact]
    public void БитыйФайл_ОшибкаСИменем_АНеПустойСписок()
    {
        var setup = new KeyAccountsTestSetup();
        setup.FileSystem.WriteAllText(setup.Paths.AccountsFile, "{ не json");

        var error = Assert.Throws<InvalidDataException>(() => setup.Store.List());
        Assert.Contains("accounts.json", error.Message);
    }
}

/// <summary>База харнесов: задать / прочитать / сбросить; оба null — записи нет; удаление аккаунта сбрасывает базу.</summary>
public class HarnessDefaultsTests
{
    [Fact]
    public void ЗадатьПрочитатьСбросить()
    {
        var setup = new KeyAccountsTestSetup();
        Assert.Null(setup.Defaults.Get("claude"));

        setup.Defaults.Set("claude", "acc_1", " glm-4.6 ");

        Assert.Equal(new HarnessDefaultEntry("claude", "acc_1", "glm-4.6"), setup.Defaults.Get("claude"));
        Assert.Equal("""{"version":1,"harnesses":[{"harness":"claude","accountId":"acc_1","model":"glm-4.6"}]}""", setup.FileSystem.ReadAllText(setup.Paths.DefaultsFile));
        Assert.Equal("acc_1", new HarnessDefaults(setup.FileSystem, setup.Paths).Get("CLAUDE")!.AccountId); // переживает перезапуск, харнес — без регистра

        setup.Defaults.Set("claude", null, null);
        Assert.Null(setup.Defaults.Get("claude"));
        Assert.Equal("""{"version":1,"harnesses":[]}""", setup.FileSystem.ReadAllText(setup.Paths.DefaultsFile));
    }

    [Fact]
    public void СбросТолькоМодели_АккаунтОстаётся()
    {
        var setup = new KeyAccountsTestSetup();
        setup.Defaults.Set("claude", "acc_1", "glm-4.6");

        var entry = setup.Defaults.Set("claude", "acc_1", null);

        Assert.Equal(new HarnessDefaultEntry("claude", "acc_1", null), entry);
        Assert.Null(setup.Defaults.Get("claude")!.Model);
    }

    [Fact]
    public void УдалениеАккаунта_СбрасываетБазуХарнесовНаНего_ДругиеНеТрогает()
    {
        var setup = new KeyAccountsTestSetup();
        setup.Defaults.Set("claude", "acc_1", "glm-4.6");
        setup.Defaults.Set("codex", "acc_1", null);
        setup.Defaults.Set("gemini", "acc_2", "gemini-3");

        setup.Defaults.ForgetAccount("acc_1");

        Assert.Null(setup.Defaults.Get("claude"));
        Assert.Null(setup.Defaults.Get("codex"));
        Assert.Equal("acc_2", setup.Defaults.Get("gemini")!.AccountId);
        Assert.DoesNotContain("acc_1", setup.FileSystem.ReadAllText(setup.Paths.DefaultsFile));
    }
}
