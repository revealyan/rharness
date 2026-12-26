using Avalonia.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Settings;
using Rharness.Presentation.Updates;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Фиктивный обновлятор: проверка возвращает 0.1.1, загрузка мгновенная, перезапуск считает вызовы.</summary>
internal sealed class StubUpdater : IUpdater
{
    public bool IsInstalled { get; set; } = true;

    public string CurrentVersion => "0.1.0";

    public AvailableUpdate? PendingUpdate => null;

    public int Restarts { get; private set; }

    public Task<AvailableUpdate?> CheckAsync(CancellationToken ct = default) => Task.FromResult<AvailableUpdate?>(new AvailableUpdate("0.1.1"));

    public Task DownloadAsync(AvailableUpdate update, IProgress<int> progress, CancellationToken ct = default)
    {
        progress.Report(100);
        return Task.CompletedTask;
    }

    public void ApplyAndRestart() => Restarts++;
}

/// <summary>Помощники тестов обновления в окне: видимые кнопки по команде, тексты, видимость карточки и тоста (несёт корневой Border).</summary>
public sealed partial class UpdateViewTests
{
    private const string OneSession =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","lastEventAt":"2026-12-21T14:00:00.000Z"}]}""";

    private IReadOnlyList<Button> VisibleButtons(Avalonia.Controls.Window window, System.Windows.Input.ICommand command) =>
        window.All<Button>(button => button.Command == command && button.IsEffectivelyVisible);

    private static IReadOnlyList<TextBlock> VisibleTexts(Avalonia.Controls.Window window, string text) =>
        window.All<TextBlock>(block => block.IsEffectivelyVisible && block.Text == text);

    /// <summary>Сам UserControl карточки/тоста всегда в дереве — видимость несёт его корневой Border (класс card).</summary>
    private static bool CardVisible(Avalonia.Controls.Window window) =>
        window.Find<UpdateCardView>()!.Find<Border>(border => border.Classes.Contains("card"))!.IsEffectivelyVisible;

    private static bool ToastVisible(Avalonia.Controls.Window window) =>
        window.Find<UpdateToastView>()!.Find<Border>(border => border.Classes.Contains("card"))!.IsEffectivelyVisible;

    private static Button AboutButton(Avalonia.Controls.Window window, System.Windows.Input.ICommand command) =>
        Assert.Single(window.Find<AboutTabView>()!.All<Button>(button => button.Command == command && button.IsEffectivelyVisible));
}
