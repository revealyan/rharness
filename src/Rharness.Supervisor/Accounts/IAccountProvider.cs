namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Аккаунты одного харнеса (блок Accounts, docs/blocks.md): detect — что уже есть в родном конфиге, validate —
/// микрозапрос, login — родной вход в отдельном окне, materialize — env для спеки запуска. По одному провайдеру
/// на харнес; секреты наружу не выходят — только ссылки и маски.
/// </summary>
public interface IAccountProvider
{
    /// <summary>Ид харнеса на проводе (для Claude Code — <c>claude</c>).</summary>
    string Harness { get; }

    /// <summary>Читает родной конфиг и окружение прямо сейчас; пусто — «не залогинен → Войти».</summary>
    Task<IReadOnlyList<AccountInfo>> DetectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Микрозапрос: ключ жив, вход не протух. Не бросает — любая причина (сеть, таймаут, харнес не установлен)
    /// становится <see cref="AccountStatus.Unknown"/> с пояснением.
    /// </summary>
    Task<AccountValidation> ValidateAsync(AccountInfo account, CancellationToken cancellationToken = default);

    /// <summary>Открывает родной вход в новом окне терминала, ждёт, пока человек его закроет, делает повторный detect.</summary>
    Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Переменные окружения для спеки запуска под этим аккаунтом; накладываются поверх унаследованных,
    /// null — убрать переменную. Ничего не хранит: секрет читается из источника в момент вызова.
    /// </summary>
    IReadOnlyDictionary<string, string?> Materialize(AccountInfo account);
}
