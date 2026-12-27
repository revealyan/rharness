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
public sealed class SwitchableTextWriter(TextWriter? log = null, Action<string>? tap = null) : TextWriter
{
    private volatile TextWriter? _target;
    private readonly Action<string>? _tap = tap; // ответвление готовых кадров (RemoteHub телефона, R0.10a)
    private readonly StringBuilder _stash = new(); // накопитель неполных кадров для ответвления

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

    public override void WriteLine(string? value)
    {
        _target?.WriteLine(value);
        _tap?.Invoke(value ?? string.Empty);
    }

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

        if (_tap is { } tap)
        {
            Tap(value);
        }
    }

    /// <summary>Ответвляет готовые кадры (строки без перевода строки) тому, кто слушает исходящий поток; остаток — в накопитель.</summary>
    private void Tap(ReadOnlyMemory<char> value)
    {
        lock (_stash)
        {
            _stash.Append(value);
            while (FindNewline(_stash, out var end))
            {
                var line = _stash.ToString(0, end);
                _stash.Remove(0, end + 1);
                _tap!(line);
            }
        }
    }

    private static bool FindNewline(StringBuilder builder, out int index)
    {
        for (var i = 0; i < builder.Length; i++)
        {
            if (builder[i] == '\n')
            {
                index = i;
                return true;
            }
        }

        index = -1;
        return false;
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
