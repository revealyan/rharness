using System.Diagnostics.CodeAnalysis;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Метаданные именованных аккаунтов (блок Accounts, docs/blocks.md): <c>accounts.json</c> в каталоге данных, без секретов —
/// ключи — <see cref="ISecretStore"/>. Всё в памяти, пишется при каждом изменении атомарно. Native-аккаунты (что нашёл
/// detect) здесь не живут — они в <see cref="Host.AccountCache"/>.
/// </summary>
public sealed class AccountStore
{
    private const int FormatVersion = 1;

    private readonly object _gate = new();
    private readonly StateFile<AccountStoreDocument> _file;
    private List<AccountRecord>? _records;

    public AccountStore(IFileSystem fileSystem, AccountPaths paths) =>
        _file = new(fileSystem, paths.AccountsFile, AccountStoreJson.Files.AccountStoreDocument, () => new(FormatVersion, []));

    public string NewId() => AccountIds.New();

    /// <summary>По времени создания.</summary>
    public IReadOnlyList<AccountRecord> List()
    {
        lock (_gate)
        {
            EnsureLoaded();
            return [.. _records!.OrderBy(record => record.CreatedAt)];
        }
    }

    public AccountRecord? Find(string accountId)
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _records!.FirstOrDefault(record => record.Id == accountId);
        }
    }

    /// <summary>Добавляет запись и пишет файл; id занят — ошибка.</summary>
    public AccountRecord Add(AccountRecord record)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_records!.Any(known => known.Id == record.Id))
            {
                throw new InvalidOperationException($"Аккаунт {record.Id} уже есть.");
            }

            _records.Add(record);
            Save();
            return record;
        }
    }

    /// <summary>Заменяет запись с тем же id и пишет файл; нет такой — ошибка.</summary>
    public AccountRecord Update(AccountRecord record)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var index = _records!.FindIndex(known => known.Id == record.Id);
            if (index < 0)
            {
                throw new KeyNotFoundException($"Аккаунт {record.Id} не найден.");
            }

            _records[index] = record;
            Save();
            return record;
        }
    }

    /// <summary>Удаляет запись и пишет файл; не было — false, файл не тронут.</summary>
    public bool Delete(string accountId)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var removed = _records!.RemoveAll(known => known.Id == accountId) > 0;
            if (removed)
            {
                Save();
            }

            return removed;
        }
    }

    [MemberNotNull(nameof(_records))]
    private void EnsureLoaded() => _records ??= _file.Load().Accounts;

    private void Save() => _file.Save(new(FormatVersion, _records!));
}
