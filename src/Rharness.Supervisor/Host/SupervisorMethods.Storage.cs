using Rharness.Protocol;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8c — <c>storage/*</c> (архив и хранение, features 4.39): статистика базы, чистка закрытых старше N дней, экспорт
/// сессии в JSONL, вакуум, очистка всего, кроме живых (с <c>confirm</c>). Блок — <see cref="StorageAdmin"/> из composition
/// root; без него — заглушки NOT_SUPPORTED (реестр в тестах). Регистрация — в CreateRouter.
/// </summary>
public static partial class SupervisorMethods
{
    public static readonly string[] StorageMethodNames =
    [
        Methods.StorageStats, Methods.StoragePrune, Methods.StorageExport, Methods.StorageVacuum, Methods.StorageClear,
    ];

    private static void RegisterStorage(MethodRouter router, StorageAdmin? admin)
    {
        if (admin is null)
        {
            foreach (var method in StorageMethodNames)
            {
                router.RegisterNotSupported(method);
            }

            return;
        }

        router.Register<EmptyResult, StorageStatsResult>(Methods.StorageStats, (_, _) => Task.FromResult(admin.Stats()));
        router.Register<StoragePruneParams, StoragePruneResult>(Methods.StoragePrune, (parms, _) => Task.FromResult(admin.Prune(parms)));
        router.Register<StorageExportParams, StorageExportResult>(Methods.StorageExport, (parms, _) => Task.FromResult(admin.Export(parms.SessionId)));
        router.Register<EmptyResult, EmptyResult>(Methods.StorageVacuum, (_, _) => Task.FromResult(admin.Vacuum()));
        router.Register<StorageClearParams, StorageClearResult>(Methods.StorageClear, (parms, _) => Task.FromResult(admin.Clear(parms)));
    }
}
