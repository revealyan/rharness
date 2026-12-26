using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// Реальный rharness-supervisor.exe в standalone (R0.5b) через <see cref="SupervisorClient.AttachAsync"/>: подключение по паре
/// пайпов, <see cref="SupervisorClient.Mode"/> = standalone (и статус это подтверждает), методы работают; отключение («окно
/// закрыли») — процесс жив; повторное подключение к тому же процессу; <c>supervisor/shutdown</c> по каналу — процесс выходит
/// с кодом 0, клиент видит разрыв без кода выхода. exe лежит рядом с тестами — его копирует ссылка на проект Supervisor.
/// </summary>
public class SupervisorClientAttachTests
{
    private static string ExePath => Path.Combine(AppContext.BaseDirectory, SupervisorLocator.FileName);

    [Fact]
    public async Task ПодключитьСтатусОтключить_ПереподключитьТотЖеPid_ShutdownПоКаналу_Код0()
    {
        Assert.True(File.Exists(ExePath), "собери rharness-supervisor");
        var name = "rharness-client-tests-" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(Path.GetTempPath(), "rharness-tests-" + Guid.NewGuid().ToString("N"));
        using var process = SupervisorLauncher.StartStandalone(ExePath, name, root);

        var client = await SupervisorClient.AttachAsync(name, connectTimeout: ClientTest.Timeout, ct: ClientTest.Ct);
        await using (client)
        {
            Assert.Equal(SupervisorMode.Standalone, client.Mode);
            var status = await client.Lifecycle.StatusAsync(ClientTest.Ct);
            Assert.Equal((SupervisorMode.Standalone, process.Id), (status.Mode, status.Pid));
            Assert.Empty((await client.Sessions.ListAsync(ct: ClientTest.Ct)).Sessions);
        }

        Assert.False(process.HasExited); // окно закрыли — супервизор жив

        var again = await SupervisorClient.AttachAsync(name, ct: ClientTest.Ct);
        await using (again)
        {
            Assert.Equal(process.Id, (await again.Lifecycle.StatusAsync(ClientTest.Ct)).Pid); // тот же процесс
            var bye = await again.Lifecycle.ShutdownAsync(1000, ClientTest.Ct);
            Assert.Equal(0, bye.ExitCode);
        }

        await process.WaitForExitAsync(ClientTest.Ct).WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Equal(0, process.ExitCode);
    }
}
