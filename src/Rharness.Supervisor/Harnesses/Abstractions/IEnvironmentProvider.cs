namespace Rharness.Supervisor.Harnesses;

/// <summary>Окружение процесса-супервизора. Настоящий — <see cref="SystemEnvironmentProvider"/>.</summary>
public interface IEnvironmentProvider
{
    /// <summary>Значение переменной окружения или null, если она не задана.</summary>
    string? GetEnvironmentVariable(string name);
}
