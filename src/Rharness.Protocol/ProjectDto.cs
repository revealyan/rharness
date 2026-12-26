namespace Rharness.Protocol;

/// <summary>
/// Проекты сайдбара (features 2.2, 2.4; R0.3): папка, которую человек добавил в список явно — группа сайдбара с
/// именем (по умолчанию — имя папки). Сессии привязываются к проекту по <c>projectPath</c> при старте
/// (<c>SessionInfo.ProjectId</c>); «убрать из списка» отвязывает сессии (ProjectId → null), строки остаются.
/// </summary>
/// <param name="Id">Непрозрачный id вида <c>p_…</c>.</param>
/// <param name="Name">Имя группы; ручное или имя папки.</param>
/// <param name="Path">Абсолютный путь к папке проекта (сравнение — без учёта регистра, Windows).</param>
/// <param name="CreatedAt">Когда добавили.</param>
/// <param name="ArchivedAt">Когда убрали из списка; null — в списке. Убранный проект не показывается, тот же путь можно добавить снова.</param>
public sealed record ProjectInfo(string Id, string Name, string Path, DateTime CreatedAt, DateTime? ArchivedAt = null);

/// <summary><c>result</c> запроса <c>project/list</c> — только проекты в списке (не убранные).</summary>
public sealed record ProjectListResult(ProjectInfo[] Projects);

/// <summary>
/// <c>params</c> запроса <c>project/create</c>: папка должна существовать (<c>PROJECT_NOT_FOUND</c>); <see cref="Name"/>
/// нет — имя папки. Путь уже в списке — возвращается существующий проект (идемпотентно).
/// </summary>
public sealed record ProjectCreateParams(string Path, string? Name = null);

/// <summary><c>params</c> запроса <c>project/rename</c>: имя непустое, обрезается и режется до 200 символов.</summary>
public sealed record ProjectRenameParams(string ProjectId, string Name);

/// <summary><c>params</c> запроса <c>project/remove</c>: проект убирается из списка, его сессии отвязываются, но не удаляются.</summary>
public sealed record ProjectRemoveParams(string ProjectId);
