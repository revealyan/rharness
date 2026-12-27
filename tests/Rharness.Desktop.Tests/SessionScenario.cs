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
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""";

    /// <summary>Второй установленный харнес — чтобы у чипа «Харнес» было из чего выбирать.</summary>
    public const string TwoHarnessesInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"installed","installedVersion":"0.40","path":"C:\\h\\codex.cmd","capabilities":[]}]}""";

    /// <summary>Правка src/App.cs: одна строка заменена, одна добавлена. Сырая строка: \n и \t — JSON-эскейпы, как на проводе.</summary>
    public const string AppCsDiff =
        """--- a/src/App.cs\n+++ b/src/App.cs\n@@ -6,4 +6,5 @@\n using System;\n-\tvar old = 1;\n+\tvar old = 2;\n+\tvar added = 3;\n""";

    public const string NotesDiff =
        """--- a/notes.md\n+++ b/notes.md\n@@ -1,2 +1,4 @@\n # Заметки\n+\n+## Новое\n""";

    public static FakeSupervisor Supervisor(Action<FakeSupervisor>? extra = null) => new(fake =>
    {
        fake.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        fake.On(Methods.AccountsList, OAuthValid);
        fake.On(Methods.SessionStart, StartS1);
        fake.On(Methods.SessionSendMessage, "{}");
        fake.On(Methods.SessionInterrupt, "{}");
        fake.On(Methods.SessionClose, "{}");
        fake.On(Methods.ApprovalRespond, "{}");
        fake.On(Methods.SessionTasks, """{"tasks":[]}"""); // стикер задач — пуст (R0.6b)
        fake.On(Methods.ProcessList, """{"processes":[]}"""); // панель процессов — без дерева
        fake.On(Methods.PortsList, """{"ports":[]}""");
        fake.On(Methods.ProcessWatch, "{}");
        fake.On(Methods.ProcessUnwatch, "{}");
        extra?.Invoke(fake);
    });

    /// <summary>Черновик с проектом — как если бы человек вписал путь в чип (без проекта CanSend черновика false).</summary>
    public static SessionViewModel DraftWithProject(AppViewModel app)
    {
        var draft = app.Shell!.NewSession();
        draft.Composer.Project.Value = @"C:\work\app";
        return draft;
    }

    /// <summary>Стартовать черновик первым промптом и дождаться применения init-ответа — как в окне: клик по кнопке отправки.</summary>
    public static async Task<SessionViewModel> StartedAsync(AppViewModel app, TopLevel window, string prompt = "Привет")
    {
        var session = DraftWithProject(app);
        session.Composer.Text = prompt;
        window.UpdateLayout();
        ClickSend(window, session);
        await Ui.UntilAsync(() => session.SessionId == "s_1");
        await Ui.SettleAsync(app);
        return session;
    }

    /// <summary>
    /// Отправка как в окне — клик по привязанной кнопке. Через ICommand.Execute команда идёт fire-and-forget: её
    /// RaiseCanExecuteChanged после await приходит из пула потоков, и ожидание ExecuteAsync в UI-потоке падает
    /// (ошибка Presentation, в отчёте); кнопка от такого вызова лишь не обновится в тот момент.
    /// </summary>
    public static void ClickSend(TopLevel window, SessionViewModel session) => window.Click(window.Button(session.SendCommand));
}
