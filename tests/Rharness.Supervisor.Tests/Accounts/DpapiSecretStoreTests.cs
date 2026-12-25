using System.Runtime.Versioning;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Настоящий DPAPI: ключ шифруется при записи, расшифровывается тем же пользователем; файла нет — null; битый файл — null. Только Windows.</summary>
public class DpapiSecretStoreTests
{
    [Fact]
    [SupportedOSPlatform("windows")]
    public void ЗаписьЧтениеУдаление_НастоящийФайл()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // DPAPI есть только на Windows — на других ОС нужна своя реализация ISecretStore
        }

        var root = Path.Combine(Path.GetTempPath(), "rharness-tests", "secrets-" + Guid.NewGuid().ToString("N"));
        var fileSystem = new SystemFileSystem();
        var store = new DpapiSecretStore(fileSystem, root);
        try
        {
            const string secret = "sk-ant-api03-ABCDEFGHIJKLMNOPQRSTUVWXYZ0123";

            store.Set("acc_1", secret);

            var path = Path.Combine(root, "acc_1.bin");
            Assert.True(fileSystem.FileExists(path));
            var cipher = File.ReadAllBytes(path);
            Assert.DoesNotContain(secret, System.Text.Encoding.UTF8.GetString(cipher)); // на диске — не открытый текст
            Assert.True(store.Exists("acc_1"));
            Assert.Equal(secret, store.Get("acc_1"));
            Assert.Null(store.Get("acc_2"));

            store.Delete("acc_1");
            Assert.False(store.Exists("acc_1"));
            Assert.Null(store.Get("acc_1"));
            store.Delete("acc_1"); // идемпотентно
        }
        finally
        {
            fileSystem.DeleteDirectory(root);
        }
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void БитыйФайл_Null_АНеИсключение()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), "rharness-tests", "secrets-" + Guid.NewGuid().ToString("N"));
        var fileSystem = new SystemFileSystem();
        fileSystem.CreateDirectory(root);
        fileSystem.WriteAllText(Path.Combine(root, "acc_1.bin"), "не шифротекст");
        try
        {
            Assert.Null(new DpapiSecretStore(fileSystem, root).Get("acc_1"));
        }
        finally
        {
            fileSystem.DeleteDirectory(root);
        }
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("acc\\1")]
    [InlineData("")]
    [SupportedOSPlatform("windows")]
    public void НедопустимыйИд_Ошибка_ДоФайловойСистемы(string accountId)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new DpapiSecretStore(new SystemFileSystem(), Path.GetTempPath());
        Assert.Throws<ArgumentException>(() => store.Get(accountId));
        Assert.Throws<ArgumentException>(() => store.Set(accountId, "x"));
    }
}
