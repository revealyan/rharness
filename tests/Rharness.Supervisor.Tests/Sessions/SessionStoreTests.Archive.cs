using Rharness.Protocol;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Архив (R0.3) на настоящем SQLite: закрытая строка скрывается из списка, с <c>includeArchived</c> — возвращается с
/// <c>archived: true</c>, история архивной читается; живую в архив не берём; незнакомая — SESSION_NOT_FOUND.</summary>
public partial class SessionStoreTests
{
    [Fact]
    public async Task Архив_СкрываетИзСписка_ВозвращаетсяСIncludeArchived_ИсторияЧитается()
    {
        var (id, events) = await RunAndCloseAsync();
        using var test = Open(); // новый менеджер — сессия известна только хранилищу
        await using var manager = test.Setup.Manager;
        Assert.False(manager.List().Single().ToInfo().Archived);

        await manager.ArchiveAsync(new(id, true), Ct);
        Assert.Empty(manager.List());
        Assert.NotNull(test.Store.Find(id)!.ArchivedAt);
        var archived = Assert.Single(manager.List(includeArchived: true));
        Assert.True(archived.ToInfo().Archived);
        Assert.Equal(SessionState.Exited, archived.State);
        var history = await manager.HistoryAsync(new(id), Ct); // история архивной читается
        Assert.Equal(events.Select(e => e.Kind), history.Events.Select(e => e.Kind));

        await manager.ArchiveAsync(new(id, false), Ct);
        var restored = Assert.Single(manager.List());
        Assert.False(restored.ToInfo().Archived);
        Assert.Null(test.Store.Find(id)!.ArchivedAt);
    }

    [Fact]
    public async Task Архив_ЖивуюНельзя_Незнакомая_SessionNotFound()
    {
        using var test = Open();
        var (_, live) = await test.Setup.StartAsync(prompt: "живая", ct: Ct);
        await using var manager = test.Setup.Manager;

        var alive = await SessionAssert.ErrorOf(manager.ArchiveAsync(new(live.SessionId, true), Ct));
        Assert.Equal((int)RpcErrorCode.InvalidParams, alive.Code);
        Assert.Contains("\"reason\":\"live\"", alive.Data!.Value.GetRawText());

        var unknown = await SessionAssert.ErrorOf(manager.ArchiveAsync(new("s_nope", true), Ct));
        Assert.Equal((int)RpcErrorCode.SessionNotFound, unknown.Code);
    }
}
