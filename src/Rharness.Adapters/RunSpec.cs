using Rharness.Protocol;

namespace Rharness.Adapters;

/// <summary>
/// Спека запуска харнеса (docs/blocks.md, «Термины»: всё, что нужно для spawn) — только то, что нужно адаптеру,
/// без типов супервизора. Её собирает RunSpecBuilder из харнеса, аккаунта, пресета и проекта.
/// </summary>
/// <param name="SessionId">Наш id сессии — попадает в конверт каждого события.</param>
/// <param name="ExePath">Исполняемый файл харнеса (для npm-харнеса — приватный node).</param>
/// <param name="Arguments">Аргументы до флагов машинного режима (например, путь к cli.js); адаптер дописывает свои.</param>
/// <param name="WorkingDirectory">cwd процесса = папка проекта.</param>
/// <param name="Environment">Оверлей поверх унаследованных переменных (база + аккаунт); null — убрать переменную.</param>
/// <param name="Prompt">Первый ход; адаптер отправляет его сразу при запуске (Claude Code присылает init только с началом хода).</param>
/// <param name="Model">Имя модели, как его понимает харнес; null — дефолт харнеса.</param>
/// <param name="PermissionMode">Режим прав; null — дефолт харнеса.</param>
/// <param name="ResumeId">Id сессии харнеса (не наш!) для продолжения — Claude Code: <c>--resume &lt;id&gt;</c>; адаптер без
/// возможности <c>resume</c> его не принимает (супервизор проверяет по <c>Capabilities</c> до запуска → NOT_SUPPORTED).</param>
/// <param name="PromptAttachments">R0.4: вложения к первому ходу (<see cref="Prompt"/> может быть пустым при непустом списке).</param>
public sealed record RunSpec(
    string SessionId,
    string ExePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment,
    string? Prompt = null,
    string? Model = null,
    PermissionMode? PermissionMode = null,
    string? ResumeId = null,
    IReadOnlyList<Attachment>? PromptAttachments = null);
