using System.Diagnostics;
using System.Text;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Новое окно терминала. Без UseShellExecute: с ним .NET запрещает задавать окружение, а нам нужно подставить
/// приватный Node в PATH и убрать env-ключи. Окно создаёт <c>cmd.exe /c start "" /wait …</c> (start открывает новую
/// консоль), <c>/wait</c> держит нас, пока человек не закроет окно. Для .cmd-обёртки start оставляет окно открытым —
/// результат входа видно, а закрытие окна означает «готово».
/// Запускающая команда сидит без окна и с перехваченными потоками: stdin и stdout супервизора — канал JSON-RPC,
/// команде они не достаются.
/// </summary>
public sealed class TerminalLoginWindow : ILoginWindow
{
    /// <summary>Хвост stderr запускающей команды — если окно не открылось, причина будет здесь.</summary>
    public const int TailLength = 500;

    public async Task<LoginWindowResult> RunAsync(
        string fileName,
        string arguments,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var (name, value) in environment)
        {
            if (value is null)
            {
                info.Environment.Remove(name);
            }
            else
            {
                info.Environment[name] = value;
            }
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Не удалось запустить {fileName}.");
        // stdin супервизора — входной поток JSON-RPC: команде он не достаётся, читатель сразу получает EOF.
        process.StandardInput.Close();
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        var error = (await stderr).Trim();
        if (error.Length == 0)
        {
            error = (await stdout).Trim();
        }

        return new LoginWindowResult(process.ExitCode, error.Length > TailLength ? error[^TailLength..] : error);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс уже ушёл — ничего убивать.
        }
    }
}
