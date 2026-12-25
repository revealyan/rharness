using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Процессы не запускает: запоминает запросы, отвечает заготовленным результатом.</summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    public List<ProcessRequest> Requests { get; } = [];

    /// <summary>Что ответить; null — успех без вывода.</summary>
    public Func<ProcessRequest, Task<ProcessResult>>? OnRun { get; set; }

    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return OnRun?.Invoke(request) ?? Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));
    }

    /// <summary>Отвечает неудачей с заданным кодом и выводом.</summary>
    public void FailWith(int exitCode, string output) =>
        OnRun = _ => Task.FromResult(new ProcessResult(exitCode, string.Empty, output));
}
