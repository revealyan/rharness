using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>R0.4: <c>userMessage</c> с вложениями в базе — только сведения (имя, mime, размер), данные base64 не хранятся; история отдаёт их.</summary>
public partial class SessionStoreTests
{
    private const string PngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    [Fact]
    public async Task Вложения_ВБазеТолькоСведения_ИсторияОтдаётРепликуСВложениями()
    {
        using var test = Open();
        var (adapter, result) = await test.Setup.StartAsync(ct: Ct);
        await test.Setup.WaitForEventsAsync(1, Ct);

        await test.Setup.Manager.SendMessageAsync(new(result.SessionId, "Что на картинке?", [new Attachment("shot.png", "image/png", 999, PngBase64, "docs/shot.png")]), Ct);
        adapter.Emit(new TurnEndEvent(result.SessionId, 0, default, 5, StopReason.EndTurn));
        await test.Setup.WaitForEventsAsync(3, Ct);

        var stored = test.Store.Events(result.SessionId, 0, 100)[1];
        Assert.Equal(Kinds.UserMessage, stored.Kind);
        Assert.Contains("\"attachments\":[{\"name\":\"shot.png\",\"mime\":\"image/png\",\"sizeBytes\":999,\"path\":\"docs/shot.png\"}]", stored.Json, StringComparison.Ordinal);
        Assert.DoesNotContain("dataBase64", stored.Json, StringComparison.Ordinal);

        var history = await test.Setup.Manager.HistoryAsync(new(result.SessionId), Ct);
        var message = Assert.IsType<UserMessageEvent>(history.Events[1]);
        Assert.Equal(("shot.png", 999L, "docs/shot.png"), (message.Attachments![0].Name, message.Attachments[0].SizeBytes, message.Attachments[0].Path));
    }
}
