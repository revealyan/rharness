using Avalonia;
using Avalonia.Headless;
using Xunit;

// Тесты идут по очереди (xunit v3: ParallelMode.None): приложение и UI-поток — одни на сборку.
[assembly: Xunit.v3.ParallelizationAttribute(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Rharness.Desktop.Tests;

/// <summary>
/// Headless-сессия Avalonia (пакет Avalonia.Headless, без xunit-хелперов): отдельный UI-поток, приложение — настоящее,
/// с темой «Стекло»; окно показывается и раскладывается как в реальном запуске.
/// </summary>
public static class HeadlessApp
{
    /// <summary>
    /// Каталог данных оболочки для тестов — временный: <c>MainWindow</c> ставит файловые магазины (раскладка, метка
    /// обновлений) по <c>RHARNESS_DATA_DIR</c>, и без этого тест, не передавший свой магазин, писал бы раскладку панелей
    /// владельцу в <c>%LOCALAPPDATA%\rharness-data\shell-layout.json</c> (случилось в R0.6b — починено здесь).
    /// </summary>
    static HeadlessApp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rharness-desktop-tests");
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true); // раскладка прошлого прогона не должна течь в этот
        }

        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("RHARNESS_DATA_DIR", dir);
    }

    /// <summary>Skia (не заглушка рисования): настоящий замер текста и возможность снять кадр окна в PNG. Шрифты — те же
    /// ассеты, что и в окне (StekloFonts: Inter + JetBrains Mono), иначе снимки рисовались бы системным Segoe UI.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .WithStekloFonts();
}

/// <summary>
/// База headless-теста. Сессия — одна на сборку (PerAssembly): пересоздание приложения на тест после снятого кадра
/// ломает шрифтовые сервисы. Тест создаёт окно внутри <see cref="OnUiAsync"/> и закрывает его там же.
/// Исключение внутри действия ловится на месте и пробрасывается в тест: непойманное рвёт UI-поток сессии.
/// </summary>
public abstract partial class HeadlessTest
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private static readonly Lazy<HeadlessUnitTestSession> Shared = new(() =>
        HeadlessUnitTestSession.StartNew(typeof(HeadlessApp), AvaloniaTestIsolationLevel.PerAssembly));

    private readonly record struct Outcome<T>(T? Value, Exception? Error);

    /// <summary>Выполняет действие в UI-потоке и ждёт результат; внутри — окно, подключение, проверки.</summary>
    protected async Task<T> OnUiAsync<T>(Func<Task<T>> action)
    {
        var outcome = await Shared.Value.Dispatch(async () =>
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
        if (outcome.Error is { } failure)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw(); // с исходным стеком
        }

        return outcome.Value!;
    }

    protected Task OnUiAsync(Func<Task> action) => OnUiAsync(async () =>
    {
        await action();
        return true;
    });
}
