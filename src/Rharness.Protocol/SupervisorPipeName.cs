using System.Security.Principal;

namespace Rharness.Protocol;

/// <summary>
/// Адрес канала в режиме <c>standalone</c> (АДР-002, R0.5b): <b>пара</b> именованных пайпов Windows, один адрес на
/// пользователя — базовое имя <c>rharness-supervisor-&lt;SID&gt;</c> и два суффикса: <c>.in</c> (оболочка → супервизор,
/// у супервизора <c>PipeDirection.In</c>) и <c>.out</c> (супервизор → оболочка, <c>PipeDirection.Out</c>). Два
/// однонаправленных пайпа вместо одного дуплексного (решение головной сессии): на каждом дескрипторе ровно одна операция.
/// Супервизор слушает оба (<c>rharness-supervisor --standalone</c>), оболочка открывает их в порядке <c>.in</c>, затем
/// <c>.out</c>; второй экземпляр с тем же именем видит занятые имена и сразу выходит с кодом 0 («уже работает»).
/// Здесь, в Protocol, — потому что имена нужны обеим сторонам, а супервизор и клиент не ссылаются друг на друга.
/// </summary>
public static class SupervisorPipeName
{
    /// <summary>Начало имени без суффикса пользователя.</summary>
    public const string Prefix = "rharness-supervisor-";

    /// <summary>Суффикс пайпа «оболочка → супервизор».</summary>
    public const string InboundSuffix = ".in";

    /// <summary>Суффикс пайпа «супервизор → оболочка».</summary>
    public const string OutboundSuffix = ".out";

    /// <summary>
    /// Переопределение имени переменной окружения — как <c>RHARNESS_DATA_DIR</c> для каталога: живые проверки и тесты
    /// не цепляются к работающему супервизору владельца. Супервизору то же имя даёт ключ <c>--pipe</c>.
    /// </summary>
    public const string OverrideVariable = "RHARNESS_PIPE";

    /// <summary>Потолок длины имени пайпа (Windows), с суффиксом.</summary>
    public const int MaxLength = 256;

    /// <summary>Базовое имя по умолчанию: переменная окружения, иначе префикс + идентификатор пользователя.</summary>
    public static string Default => Resolve(null);

    /// <summary>
    /// Адрес канала: явное <paramref name="name"/> (<c>--pipe</c>), иначе переменная окружения <see cref="OverrideVariable"/>,
    /// иначе один на пользователя. Так и супервизор, и оболочка (подключение, запуск) приходят к одному имени; негодное значение
    /// переменной — ошибка, а не тихой откат на пользовательский пайп (иначе живая проверка цеплялась бы к настоящему супервизору).
    /// </summary>
    public static string Resolve(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        var environment = Environment.GetEnvironmentVariable(OverrideVariable);
        if (string.IsNullOrWhiteSpace(environment))
        {
            return Prefix + UserSuffix();
        }

        return IsValid(environment)
            ? environment
            : throw new ArgumentException($"Недопустимое имя пайпа в {OverrideVariable}: {environment}", nameof(name));
    }

    /// <summary>Пайп «оболочка → супервизор».</summary>
    public static string Inbound(string baseName) => baseName + InboundSuffix;

    /// <summary>Пайп «супервизор → оболочка».</summary>
    public static string Outbound(string baseName) => baseName + OutboundSuffix;

    /// <summary>Годится для базового имени: не пустое, без обратных слэшей (в имени пайпа это разделитель) и управляющих символов, с суффиксом не длиннее <see cref="MaxLength"/>.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Length + OutboundSuffix.Length <= MaxLength
        && !name.Contains('\\')
        && !name.Any(char.IsControl);

    /// <summary>SID пользователя на Windows (одинаковый у всех его процессов, даже с другим именем входа); не Windows — имя пользователя.</summary>
    private static string UserSuffix() =>
        OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName : Environment.UserName;
}
