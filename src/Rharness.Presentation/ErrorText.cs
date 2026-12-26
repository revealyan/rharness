using System.Text.Json;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation;

/// <summary>
/// Исключение канала → строка для человека. Английский <c>message</c> ошибки супервизора предназначен логам
/// (docs/protocol.md, раздел 6), оболочка берёт свой текст по коду; сырой текст из <c>data.detail</c>
/// (сеть, зеркало, checksum при установке) показываем как есть — его пишет установщик.
/// </summary>
public static class ErrorText
{
    public static string Describe(Exception? error) => error switch
    {
        null => string.Empty,
        RpcException rpc => Describe(rpc),
        TimeoutException => "Супервизор не ответил вовремя.",
        ChannelClosedException closed => closed.Message,
        SupervisorNotFoundException notFound => notFound.Message,
        OperationCanceledException => "Отменено.",
        _ => error.Message,
    };

    private static string Describe(RpcException error)
    {
        if (error.Is(RpcErrorCode.ProtocolVersionMismatch))
        {
            return error.Message; // уже по-русски, с версиями
        }

        var detail = String(error.Details, "detail");
        if (error.Is(RpcErrorCode.HarnessInstallFailed))
        {
            return detail is null ? "Установка не удалась." : "Установка не удалась: " + detail;
        }

        var text = error.Code switch
        {
            (int)RpcErrorCode.NotInitialized => "Канал с супервизором не инициализирован.",
            (int)RpcErrorCode.MethodNotFound => "Супервизор не умеет этот метод: " + (String(error.Details, "method") ?? "?"),
            (int)RpcErrorCode.InvalidParams => "Неверные параметры запроса.",
            (int)RpcErrorCode.InternalServerError => "Внутренняя ошибка супервизора.",
            (int)RpcErrorCode.HarnessUnknown => "Неизвестный харнес: " + (String(error.Details, "harness") ?? "?"),
            (int)RpcErrorCode.HarnessNotInstalled => "Харнес не установлен.",
            (int)RpcErrorCode.HarnessStartFailed => "Харнес не запустился." + Tail(error, "stderrTail"),
            (int)RpcErrorCode.HandshakeTimeout => "Харнес не прислал init за " + (String(error.Details, "timeoutMs") ?? "?") + " мс.",
            (int)RpcErrorCode.AccountNotFound => "Аккаунт не найден.",
            (int)RpcErrorCode.AccountInvalid => "Аккаунт не рабочий." + (detail is null ? string.Empty : " " + detail),
            (int)RpcErrorCode.ProjectNotFound => "Папка проекта не найдена: " + (String(error.Details, "projectPath") ?? "?"),
            (int)RpcErrorCode.SessionNotFound => "Сессия не найдена — возможно, процесс уже вышел.",
            (int)RpcErrorCode.SessionBusy => "Предыдущий ход ещё идёт.",
            (int)RpcErrorCode.ApprovalNotFound => "Запрос прав уже закрыт.",
            (int)RpcErrorCode.ApprovalExpired => "Просрочено → отказано.",
            (int)RpcErrorCode.NotSupported => "Этот харнес такого не умеет: " + (String(error.Details, "feature") ?? "?"),
            (int)RpcErrorCode.SupervisorBusy => "Супервизор занят другой операцией: " + (String(error.Details, "operation") ?? "?"),
            (int)RpcErrorCode.ProcessDied => "Процесс харнеса умер." + Tail(error, "stderrTail"),
            (int)RpcErrorCode.McpRegistryUnavailable => "Публичный реестр MCP не ответил." + Tail(error, "detail"),
            (int)RpcErrorCode.SkillsRegistryUnavailable => "Индекс навыков не ответил." + Tail(error, "detail"),
            (int)RpcErrorCode.RegistryItemNotFound => "Записи нет в реестре: " + (String(error.Details, "id") ?? "?"),
            (int)RpcErrorCode.McpInvalidSpec => Reason(error, "Негодная спецификация сервера"),
            (int)RpcErrorCode.SkillInstallFailed => Reason(error, "Навык не установился"),
            _ => $"Ошибка супервизора ({error.Code}).",
        };
        return text;
    }

    private static string Tail(RpcException error, string field)
    {
        var tail = String(error.Details, field);
        return tail is null ? string.Empty : " stderr: " + tail;
    }

    /// <summary>Ошибки реестров: <c>{reason, detail}</c> — reason по-русски, detail как есть (пишет супервизор: сеть, архив).</summary>
    private static string Reason(RpcException error, string prefix)
    {
        var reason = String(error.Details, "reason");
        var detail = String(error.Details, "detail");
        var text = reason switch
        {
            "nameTaken" => "имя уже занято",
            "unsupportedTransport" => "такой транспорт не поддерживается",
            "noTransport" => "в записи нет транспорта",
            "unsupportedPackageRegistry" => "реестр пакетов не поддерживается",
            "invalidArchive" => "в архиве нет SKILL.md или он выходит за каталог",
            "network" or "timeout" => "сеть или таймаут",
            "noSource" => "неизвестно, откуда качать",
            "invalidId" => "неверный идентификатор",
            "accessDenied" => "нет доступа к файлу",
            "io" => "ошибка ввода-вывода",
            _ => reason,
        };
        return prefix + (text is null ? "." : ": " + text) + (detail is null ? string.Empty : " — " + detail);
    }

    private static string? String(JsonElement? data, string property)
    {
        if (data is not { ValueKind: JsonValueKind.Object } element || !element.TryGetProperty(property, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }
}
