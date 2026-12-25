using System.Text.Json;

namespace Rharness.Protocol;

/// <summary>Решение человека по запросу прав.</summary>
public enum ApprovalDecision { Allow, Deny, AllowForSession, AllowAlways }

/// <summary>Статус апрува в транскрипте: ожидает или закрыт.</summary>
public enum ApprovalStatus { Pending, Resolved }

/// <summary><c>params</c> запроса <c>approval/request</c> (супервизор → оболочка, docs/protocol.md, раздел 5).</summary>
/// <param name="Input">Аргументы инструмента — JSON-объект.</param>
/// <param name="Description">Человекочитаемая строка, её собирает адаптер («Запустить команду: …»).</param>
/// <param name="TimeoutMs">Сколько ждём ответа; по истечении — deny с reason "timeout". Дефолт 300000.</param>
public sealed record ApprovalRequestParams(
    string ApprovalId,
    string SessionId,
    string Tool,
    JsonElement? Input,
    string Description,
    int TimeoutMs);

/// <summary><c>params</c> запроса <c>approval/respond</c> (оболочка → супервизор).</summary>
public sealed record ApprovalRespondParams(string ApprovalId, ApprovalDecision Decision);
