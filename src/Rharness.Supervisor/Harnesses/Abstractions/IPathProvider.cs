namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Домашние пути rharness. Корень — <c>%LOCALAPPDATA%\rharness</c> (настоящий — <see cref="LocalAppDataPathProvider"/>);
/// в тестах подменяется временным каталогом. Раскладку внутри корня знают блоки: <c>runtime\node\&lt;версия&gt;\</c>
/// у <see cref="HarnessRuntime"/>, <c>harnesses\&lt;имя&gt;\&lt;версия&gt;\</c> у <see cref="HarnessVersions"/>.
/// </summary>
public interface IPathProvider
{
    /// <summary>Корневой каталог rharness.</summary>
    string Root { get; }
}
