namespace Rharness.Presentation;

/// <summary>
/// <see cref="IProgress{T}"/> без пересылки в другой контекст: вызывает обработчика в потоке, откуда пришёл отчёт
/// (для <c>HarnessesApi.InstallAsync</c> это поток чтения канала). Базовый <see cref="Progress{T}"/> без
/// SynchronizationContext разбрасывает отчёты по пулу потоков и теряет их порядок; здесь порядок сохраняется,
/// а переброску в UI-поток делает сам view-model через <see cref="IUiDispatcher"/>.
/// </summary>
public sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
