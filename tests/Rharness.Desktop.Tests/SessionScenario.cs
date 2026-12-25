using Avalonia.Controls;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// Сценарий сессии для headless-тестов главной: супервизор «всё готово» (Claude установлен, рабочий аккаунт,
/// <c>session/start</c> → s_1, методы сессии отвечают пусто), черновик с проектом, кадры от имени харнеса.
/// </summary>
internal static class SessionScenario
{
    public const string StartS1 =
        """{"sessionId":"s_1","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"acceptEdits","capabilities":["thinking","usage","fileEdit","command","approval","interrupt"]}""";

    public const string OAuthValid =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"oauth","source":"config","status":"valid"}]}""";

    /// <summary>Второй установленный харнес — чтобы у чипа «Харнес» было из чего выбирать.</summary>
    public const string TwoHarnessesInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"installed","installedVersion":"0.40","path":"C:\\h\\codex.cmd","capabilities":[]}]}""";

    /// <summary>Правка src/App.cs: одна строка заменена, одна добавлена (JSON-экранированные переводы строк — как на проводе).</summary>
    public const string AppCsDiff =
        "--- a/src/App.cs\n+++ b/src/App.cs\n@@ -6,4 +6,5 @@\n using System;\n-\tvar old = 1;\n+\tvar old = 2;\n+\tvar added = 3;\n";

    public const string NotesDiff = "--- a/notes.md\n+++ b/notes.md\n@@ -1,2 +1,4 @@\n # Заметки\n+\n+## Новое\n";

    public static FakeSupervisor Supervisor(Action<FakeSupervisor>? extra = null) => new(fake =>
    {
        fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        fake.On(Methods.AccountsList, OAuthValid);
        fake.On(Methods.SessionStart, StartS1);
        fake.On(Methods.SessionSendMessage, "{}");
        fake.On(Methods.SessionInterrupt, "{}");
        fake.On(Methods.SessionClose, "{}");
        fake.On(Methods.ApprovalRespond, "{}");
        extra?.Invoke(fake);
    });

    /// <summary>Черновик с проектом — как если бы человек вписал путь в чип (без проекта CanSend черновика false).</summary>
    public static SessionViewModel DraftWithProject(AppViewModel app)
    {
        var draft = app.Shell!.NewSession();
        draft.Composer.Project.Value = @"C:\work\app";
        return draft;
    }

    /// <summary>Стартовать черновик первым промптом и дождаться применения init-ответа.</summary>
    public static async Task<SessionViewModel> StartedAsync(AppViewModel app, TopLevel window, string prompt = "Привет")
    {
        var session = DraftWithProject(app);
        session.Composer.Text = prompt;
        window.UpdateLayout();
        await session.SendCommand.ExecuteAsync();
        await Ui.SettleAsync(app);
        Assert.Equal("s_1", session.SessionId);
        return session;
    }
}
