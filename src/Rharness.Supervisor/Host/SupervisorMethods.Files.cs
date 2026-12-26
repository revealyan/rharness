using Rharness.Protocol;
using Rharness.Supervisor.Files;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Регистрация <c>files/*</c> в реестре методов (R0.7, раздел 11 протокола): блок <see cref="FilesMethods"/> подключён —
/// настоящие обработчики; не подключён — методы известны, но отвечают NOT_SUPPORTED.
/// </summary>
public static partial class SupervisorMethods
{
    public static readonly string[] FilesMethodNames =
    [
        Methods.FilesTree, Methods.FilesRead, Methods.FilesImage, Methods.FilesWatch, Methods.FilesUnwatch,
    ];

    public static void RegisterFiles(this MethodRouter router, FilesMethods files)
    {
        router.Register<FilesTreeParams, FilesTreeResult>(Methods.FilesTree, files.TreeAsync);
        router.Register<FilesReadParams, FilesReadResult>(Methods.FilesRead, files.ReadAsync);
        router.Register<FilesImageParams, FilesImageResult>(Methods.FilesImage, files.ImageAsync);
        router.Register<FilesWatchParams, EmptyResult>(Methods.FilesWatch, files.WatchAsync);
        router.Register<FilesUnwatchParams, EmptyResult>(Methods.FilesUnwatch, files.UnwatchAsync);
    }

    public static void RegisterFilesStubs(this MethodRouter router)
    {
        foreach (var method in FilesMethodNames)
        {
            router.RegisterNotSupported(method);
        }
    }
}
