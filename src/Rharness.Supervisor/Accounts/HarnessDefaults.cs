using System.Diagnostics.CodeAnalysis;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>«База» одного харнеса: аккаунт и модель, которые <c>session/start</c> берёт, когда поля не заданы; null — не задано.</summary>
public sealed record HarnessDefaultEntry(string Harness, string? AccountId, string? Model);

/// <summary>
/// База харнесов (features 4.6, R0.8a — аккаунт и модель): <c>defaults.json</c> в каталоге данных, по записи на харнес.
/// <c>session/start</c> без <c>accountId</c>/<c>model</c> читает отсюда (SessionManager). Удаление аккаунта сбрасывает
/// базу харнесов, которые на него указывали (<see cref="ForgetAccount"/>).
/// </summary>
public sealed class HarnessDefaults
{
    private const int FormatVersion = 1;

    private readonly object _gate = new();
    private readonly StateFile<DefaultsDocument> _file;
    private Dictionary<string, HarnessDefaultEntry>? _entries;

    public HarnessDefaults(IFileSystem fileSystem, AccountPaths paths) =>
        _file = new(fileSystem, paths.DefaultsFile, AccountStoreJson.Files.DefaultsDocument, () => new(FormatVersion, []));

    /// <summary>База харнеса или null — не задана.</summary>
    public HarnessDefaultEntry? Get(string harness)
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _entries!.GetValueOrDefault(harness);
        }
    }

    /// <summary>
    /// Задаёт базу: null-поля — сбросить; оба null — записи больше нет. <c>accountId</c> должен существовать —
    /// проверяет вызывающий (<see cref="Host.AccountsMethods"/>): здесь только хранение.
    /// </summary>
    public HarnessDefaultEntry Set(string harness, string? accountId, string? model)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (accountId is null && model is null)
            {
                _entries!.Remove(harness);
                Save();
                return new HarnessDefaultEntry(harness, null, null);
            }

            var entry = new HarnessDefaultEntry(harness, string.IsNullOrWhiteSpace(accountId) ? null : accountId, string.IsNullOrWhiteSpace(model) ? null : model.Trim());
            _entries![harness] = entry;
            Save();
            return entry;
        }
    }

    /// <summary>Аккаунт удалён: база харнесов, указывавшая на него, сбрасывается целиком (модель чужого провайдера не годится).</summary>
    public void ForgetAccount(string accountId)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_entries!.Where(pair => pair.Value.AccountId == accountId).Select(pair => pair.Key).ToArray() is { Length: > 0 } gone)
            {
                foreach (var harness in gone)
                {
                    _entries.Remove(harness);
                }

                Save();
            }
        }
    }

    [MemberNotNull(nameof(_entries))]
    private void EnsureLoaded() => _entries ??= _file.Load().Harnesses.ToDictionary(entry => entry.Harness, StringComparer.OrdinalIgnoreCase);

    private void Save() => _file.Save(new(FormatVersion, [.. _entries!.Values]));
}
