namespace Rharness.Supervisor.Harnesses;

/// <summary>Переменные окружения процесса-супервизора.</summary>
public sealed class SystemEnvironmentProvider : IEnvironmentProvider
{
    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);
}
