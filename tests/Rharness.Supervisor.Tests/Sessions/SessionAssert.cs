using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Помощники проверок блока Sessions: ошибка роутера из задачи, вид события.</summary>
internal static class SessionAssert
{
    /// <summary>Задача должна упасть <see cref="RpcException"/> — возвращает её ошибку.</summary>
    public static async Task<RpcError> ErrorOf(Task task)
    {
        try
        {
            await task;
        }
        catch (RpcException e)
        {
            return e.Error;
        }

        throw new InvalidOperationException("ожидалась RpcException");
    }

    public static Task<RpcError> ErrorOf<T>(Task<T> task) => ErrorOf((Task)task);

    /// <summary>Ждёт событие нужного вида и возвращает его.</summary>
    public static async Task<T> WaitForAsync<T>(SessionsTestSetup setup, int atLeast, CancellationToken ct = default)
        where T : SessionEvent =>
        (await setup.WaitForEventsAsync(atLeast, ct)).OfType<T>().Last();
}
