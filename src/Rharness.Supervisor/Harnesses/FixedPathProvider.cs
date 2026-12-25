namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Корень rharness задан явно (<c>--root</c>): живые пробы и standalone без записи в <c>%LOCALAPPDATA%</c>.
/// Продукт без аргументов берёт <see cref="LocalAppDataPathProvider"/>.
/// </summary>
public sealed class FixedPathProvider(string root) : IPathProvider
{
    public string Root { get; } = root;
}
