using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Помощники проверок блока Sessions: ошибка роутера из задачи, ожидание кадра запроса.</summary>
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

    /// <summary>Ждёт, пока в канале появится <paramref name="count"/>-й исходящий запрос (approval/request), и возвращает его.</summary>
    public static async Task<RpcMessage> WaitForRequestAsync(SessionsTestSetup setup, int count, CancellationToken ct)
    {
        await setup.WaitUntilAsync(() => setup.Requests().Count >= count, ct);
        return setup.Requests()[count - 1];
    }
}
