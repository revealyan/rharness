using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8c — <c>supervisor/*</c> (жизненный цикл, страница «О супервизоре»): <c>status</c> — режим, pid, версия, аптайм,
/// пути, живые сессии; <c>shutdown</c> — закрыть все сессии (как <c>session/close</c> каждой, события уходят в канал
/// до ответа) и выйти с кодом 0 сразу после ответа; <c>restart</c> — честно: в child-режиме перезапускает оболочка;
/// <c>logs/tail</c> — кольцевой буфер лога в памяти (<see cref="RingTextWriter"/>). Регистрация — в CreateRouter.
/// </summary>
public static partial class SupervisorMethods
{
    /// <summary>Сколько ждать закрытия сессий, если <c>graceMs</c> не задан.</summary>
    public const int DefaultShutdownGraceMs = 5000;

    private static void RegisterSupervisor(MethodRouter router, SessionManager sessions, SupervisorLifecycle lifecycle)
    {
        router.Register<EmptyResult, SupervisorStatusResult>(Methods.SupervisorStatus, (_, _) => Task.FromResult(lifecycle.Status()));
        router.Register<SupervisorShutdownParams, SupervisorShutdownResult>(Methods.SupervisorShutdown, (parms, ct) => ShutdownAsync(lifecycle, sessions, parms, ct));
        router.Register<EmptyResult, SupervisorRestartResult>(Methods.SupervisorRestart, (_, _) => Task.FromResult(lifecycle.Restart()));
        router.Register<SupervisorLogsTailParams, SupervisorLogsTailResult>(Methods.SupervisorLogsTail, (parms, _) => Task.FromResult(lifecycle.LogsTail(parms.Lines)));
    }

    /// <summary>
    /// ? решение дочки: <c>graceMs</c> — потолок ожидания закрытия сессий, а не «мягкое» завершение харнеса: закрытие
    /// сессии — kill-tree, как <c>session/close</c> (иного способа попросить харнес выйти в канале нет). Не успели за
    /// <c>graceMs</c> — выходим всё равно: процессы добьёт Job Object при смерти супервизора.
    /// </summary>
    private static async Task<SupervisorShutdownResult> ShutdownAsync(
        SupervisorLifecycle lifecycle,
        SessionManager sessions,
        SupervisorShutdownParams parms,
        CancellationToken ct)
    {
        if (parms.GraceMs is { } given && given < 0)
        {
            throw new RpcException(HostErrors.InvalidParams("graceMs", "negative"));
        }

        var live = sessions.List().Count(s => s.State != SessionState.Exited);
        var closing = sessions.DisposeAsync().AsTask();
        try
        {
            await closing.WaitAsync(TimeSpan.FromMilliseconds(parms.GraceMs ?? DefaultShutdownGraceMs), CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // харнес не убился за отведённое время — не держим выход
        }

        lifecycle.Shutdown.Request(RpcHost.ExitCodeEof);
        return new SupervisorShutdownResult(live, RpcHost.ExitCodeEof);
    }
}
