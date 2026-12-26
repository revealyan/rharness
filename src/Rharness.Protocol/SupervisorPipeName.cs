using System.Security.Principal;

namespace Rharness.Protocol;

/// <summary>
/// Адрес канала в режиме <c>standalone</c> (АДР-002, R0.5b): именованный пайп Windows, <b>один на пользователя</b> —
/// <c>\\.\pipe\rharness-supervisor-&lt;SID&gt;</c>. Супервизор слушает его (<c>rharness-supervisor --standalone</c>),
/// оболочка подключается; второй экземпляр с тем же именем видит занятый пайп и сразу выходит с кодом 0 («уже работает»).
/// Здесь, в Protocol, — потому что имя нужно обеим сторонам, а супервизор и клиент не ссылаются друг на друга.
/// </summary>
public static class SupervisorPipeName
{
    /// <summary>Начало имени без суффикса пользователя.</summary>
    public const string Prefix = "rharness-supervisor-";

    /// <summary>
    /// Переопределение имени переменной окружения — как <c>RHARNESS_DATA_DIR</c> для каталога: живые проверки и тесты
    /// не цепляются к работающему супервизору владельца. Супервизору то же имя даёт ключ <c>--pipe</c>.
    /// </summary>
    public const string OverrideVariable = "RHARNESS_PIPE";

    /// <summary>Потолок длины имени пайпа (Windows).</summary>
    public const int MaxLength = 256;

    /// <summary>Имя по умолчанию: переменная окружения, иначе префикс + идентификатор пользователя.</summary>
    public static string Default => FromOverride(Environment.GetEnvironmentVariable(OverrideVariable));

    /// <summary><paramref name="name"/> — если задано (не пусто), иначе имя по умолчанию для текущего пользователя.</summary>
    public static string FromOverride(string? name) => string.IsNullOrWhiteSpace(name) ? Prefix + UserSuffix() : name;

    /// <summary>Годится для имени пайпа: не пустое, без обратных слэшей (в имени пайпа это разделитель) и управляющих символов, не длиннее <see cref="MaxLength"/>.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Length <= MaxLength
        && !name.Contains('\\')
        && !name.Any(char.IsControl);

    /// <summary>SID пользователя на Windows (одинаковый у всех его процессов, даже с другим именем входа); не Windows — имя пользователя.</summary>
    private static string UserSuffix() =>
        OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName : Environment.UserName;
}
