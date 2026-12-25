using Avalonia;
using Avalonia.Headless;
using Xunit;

// Тесты идут по очереди (xunit v3: ParallelMode.None): Application.Current — статический, две headless-сессии в одном процессе не дружат.
[assembly: Xunit.v3.ParallelizationAttribute(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Rharness.Desktop.Tests;

/// <summary>
/// Headless-сессия Avalonia (пакет Avalonia.Headless, без xunit-хелперов): отдельный UI-поток на тест, приложение —
/// настоящее, с темой «Стекло»; окно показывается и раскладывается как в реальном запуске.
/// </summary>
public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).WithInterFont();
}

/// <summary>
/// База headless-теста: сессия на тест (PerTest — своё приложение и диспетчер), всё — в одном <see cref="OnUiAsync"/>,
/// иначе каждое обращение создаст новое приложение. Исключение внутри действия ловится на месте и пробрасывается
/// в тест: непойманное рвёт UI-поток сессии, и её Dispose висит.
/// </summary>
public abstract class HeadlessTest : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    private readonly record struct Outcome<T>(T? Value, Exception? Error);

    /// <summary>Выполняет действие в UI-потоке и ждёт результат; внутри — окно, подключение, проверки.</summary>
    protected async Task<T> OnUiAsync<T>(Func<Task<T>> action)
    {
        var outcome = await _session.Dispatch(async () =>
        {
            try
            {
                return new Outcome<T>(await action(), null);
            }
            catch (Exception error)
            {
                return new Outcome<T>(default, error);
            }
        }, TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        return outcome.Error is { } failure ? throw failure : outcome.Value!;
    }

    protected Task OnUiAsync(Func<Task> action) => OnUiAsync(async () =>
    {
        await action();
        return true;
    });

    public void Dispose() => Task.Run(_session.Dispose).Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken); // не дольше: убитый UI-поток не отвечает
}
