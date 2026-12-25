using System.Text.Json;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Files;

/// <summary>
/// Ошибки блоков Files и Git по docs/protocol.md (раздел 6): обработчик бросает <see cref="RpcException"/>, роутер
/// превращает её в ответ <c>error</c> с тем же кодом и <c>data</c>. Английская строка — для лога, оболочка берёт
/// свой текст по коду. Обязательные поля проверяем сами: STJ читает отсутствующую строку как null и не бросает.
/// </summary>
public static class FileErrors
{
    /// <summary>-32602: обязательное поле отсутствует или пусто.</summary>
    public static RpcException Missing(string field) => new(HostErrors.InvalidParams(field, "missing"));

    /// <summary>Проверка обязательного строкового поля (params без него читаются как null; из одних пробелов — тоже «нет»).</summary>
    public static string Require(string? value, string field) => !string.IsNullOrWhiteSpace(value) ? value : throw Missing(field);

    /// <summary>-32602 <c>{field:"path", reason:"invalid"}</c>: путь не разбирается как путь (запрещённые символы и т.п.).</summary>
    public static RpcException InvalidPath(string field, string path) => Invalid(field, "invalid", ("path", path));

    /// <summary>-32602 <c>{field:"path", reason:"outsideProject", path}</c>: абсолютный путь, «..» или симлинк наружу корня.</summary>
    public static RpcException OutsideProject(string path) => Invalid("path", "outsideProject", ("path", path));

    /// <summary>-32602 <c>{field:"path", reason:"isDirectory"}</c>: метод ждёт файл, пришёл каталог.</summary>
    public static RpcException IsDirectory(string path) => Invalid("path", "isDirectory", ("path", path));

    /// <summary>-32009: тот же код, что у session/start — папки нет или это не папка.</summary>
    public static RpcException ProjectNotFound(string projectPath) =>
        Fail(RpcErrorCode.ProjectNotFound, "project not found", ("projectPath", projectPath));

    /// <summary>-32022: файла (или каталога) с таким путём в проекте нет.</summary>
    public static RpcException NotFound(string path) =>
        Fail(RpcErrorCode.FileNotFound, "file not found", ("path", path));

    /// <summary>-32023: файл больше лимита метода (картинки — 10 МБ); текст не ошибка, а <c>truncated</c>.</summary>
    public static RpcException TooLarge(string path, long size, long maxBytes) =>
        Fail(RpcErrorCode.FileTooLarge, "file too large", ("path", path), ("size", size), ("maxBytes", maxBytes));

    private static RpcException Invalid(string field, string reason, params (string Name, string Value)[] extra)
    {
        var data = new JsonObject { ["field"] = field, ["reason"] = reason };
        foreach (var (name, value) in extra)
        {
            data[name] = value;
        }

        return new RpcException(RpcErrorCode.InvalidParams, "Invalid params", HostErrors.Data(data));
    }

    /// <summary><c>data</c> ошибки: null-поля не пишутся (необязательные поля в спецификации помечены <c>?</c>).</summary>
    public static JsonElement Data(params (string Name, object? Value)[] fields)
    {
        var obj = new JsonObject();
        foreach (var (name, value) in fields)
        {
            switch (value)
            {
                case null:
                    break;
                case int number:
                    obj[name] = number;
                    break;
                case long number:
                    obj[name] = number;
                    break;
                case bool flag:
                    obj[name] = flag;
                    break;
                case string text:
                    obj[name] = text;
                    break;
                default:
                    throw new InvalidOperationException($"Поле {name}: тип {value.GetType().Name} не поддерживается.");
            }
        }

        return HostErrors.Data(obj);
    }

    public static RpcException Fail(RpcErrorCode code, string message, params (string Name, object? Value)[] data) =>
        new(code, message, Data(data));
}
