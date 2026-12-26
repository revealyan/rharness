using System.Text;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Писатель канала standalone (R0.5b), который умеет менять цель: всё, что идёт через единственный <see cref="RpcWriter"/>
/// (ответы хоста, уведомления и запросы <see cref="OutboundCalls"/>), попадает в <c>.out</c>-поток <b>текущего</b>
/// подключённого клиента. Клиенты идут по очереди — цель переключается при подключении. Пока клиента нет (окно закрыто,
/// сессии работают в фоне) кадры молча отбрасываются: события всё равно пишутся в базу, оболочка при переподключении читает
/// историю; запрос <c>approval/request</c> без клиента ждёт своего таймаута → deny, как при не ответившей оболочке.
/// Обрыв трубы (клиент отключился посреди записи) не бросает наружу — соединение закроет цикл чтения хоста; в лог — строкой.
/// </summary>
public sealed class SwitchableTextWriter(TextWriter? log = null) : TextWriter
{
    private volatile TextWriter? _target;

    /// <summary>Кому пишем сейчас; null — клиента нет, кадры отбрасываются.</summary>
    public TextWriter? Target
    {
        get => _target;
        set => _target = value;
    }

    public override Encoding Encoding => _target?.Encoding ?? new UTF8Encoding(false);

    public override void Write(char value) => _target?.Write(value);

    public override void Write(string? value) => _target?.Write(value);

    public override void Write(char[] buffer, int index, int count) => _target?.Write(buffer, index, count);

    public override void WriteLine(string? value) => _target?.WriteLine(value);

    public override void WriteLine() => _target?.WriteLine();

    /// <summary>
    /// Все асинхронные записи — сюда и идут по-настоящему асинхронно: цель — <c>.out</c>-поток клиента, который никто не
    /// читает (чтение идёт с <c>.in</c>), поэтому записи во время висящего чтения больше не зависают. Кадры идут под
    /// семафором <see cref="RpcWriter"/> — без перемешивания; обрыв трубы гасим в лог.
    /// </summary>
    public override Task WriteAsync(string? value) => WriteAsync(value.AsMemory(), default);

    public override Task WriteAsync(char[] buffer, int index, int count) => WriteAsync(buffer.AsMemory(index, count), default);

    public override Task WriteAsync(char value) => WriteAsync(new ReadOnlyMemory<char>([value]), default);

    public override async Task WriteAsync(ReadOnlyMemory<char> value, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_target is not { } target)
        {
            return;
        }

        try
        {
            await target.WriteAsync(value, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            Log($"канал закрыт — кадр не отправлен: {e.GetType().Name}");
        }
    }

    public override async Task FlushAsync()
    {
        try
        {
            if (_target is { } target)
            {
                await target.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            Log($"канал закрыт — сброс не удался: {e.GetType().Name}");
        }
    }

    private void Log(string message) => log?.WriteLine($"rharness-supervisor: {message}");
}
