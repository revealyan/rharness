using System.ComponentModel;

namespace Rharness.Client;

/// <summary>Выход потомка: следим за процессом и stderr, закрываем <see cref="IDuplexTransport.Closed"/> с кодом выхода и хвостом stderr.</summary>
public sealed partial class StdioChildTransport
{
    private readonly StderrTail _stderr = new();
    private readonly Task _stderrPump;

    private async Task WatchExitAsync()
    {
        Exception? error = null;
        try
        {
            await _process.WaitForExitAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            error = e;
        }

        // сначала дочитать stderr — хвост нужен целиком; сбой помпы не должен оставлять канал открытым
        try
        {
            await _stderrPump.ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            error ??= e;
        }

        var tail = _stderr.ToString();
        var code = _process.HasExited ? _process.ExitCode : (int?)null;
        _closed.TrySetResult(new TransportClosed(code, tail.Length == 0 ? null : tail, error));
    }

    private async Task PumpStderrAsync()
    {
        var reader = _process.StandardError;
        var buffer = new char[2048];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            _stderr.Append(new string(buffer, 0, read));
        }
    }

    private void KillTree()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // уже вышел или не даёт убить себя — остаётся ждать кода выхода как есть
        }
    }
}
