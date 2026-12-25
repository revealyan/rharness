namespace Rharness.Client;

/// <summary>
/// Чем закончился транспорт: код выхода потомка (null — не процесс или не дождаться), хвост stderr (последние 4 КБ),
/// исключение — если канал оборвался из-за ошибки I/O, а не EOF. Диагностика падения супервизора — по ним.
/// </summary>
public sealed record TransportClosed(int? ExitCode = null, string? StderrTail = null, Exception? Error = null);

/// <summary>
/// Транспорт канала «оболочка ↔ супервизор» (АДР-002/003): строки туда/обратно, асинхронный; кадр — одна JSON-строка
/// от <see cref="Rharness.Protocol.RpcFraming"/>. Реализации: <see cref="StdioChildTransport"/> (stdio потомка),
/// <see cref="InMemoryTransport"/> (фейк для тестов). Собирать/разбирать кадры здесь не умеет — это дело
/// <see cref="RpcConnection"/>.
/// </summary>
public interface IDuplexTransport : IAsyncDisposable
{
    /// <summary>Пишет кадр целиком (с конечным <c>\n</c>); завершение задачи = кадр отдан потоку. Потокобезопасен: кадры не перемешиваются.</summary>
    Task WriteAsync(string frame, CancellationToken ct = default);

    /// <summary>Читает кадры без <c>\n</c> до конца потока; конец перечисления = канал закрыт.</summary>
    IAsyncEnumerable<string> ReadAsync(CancellationToken ct = default);

    /// <summary>Завершается, когда поток закрылся (EOF, крах процесса, <see cref="DisposeAsync"/>).</summary>
    Task<TransportClosed> Closed { get; }
}
