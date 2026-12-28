using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Rharness.Client;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Фиктивный супервизор R0.11b: каталог claude + codex, аккаунты обоих харнесов, база по харнесу; вспомогательные поиска.</summary>
public sealed partial class HarnessSwitchViewTests : HeadlessTest
{
    private const string Catalog =
        """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354"},{"name":"codex","title":"Codex","version":"0.50.0"}]}""";

    private const string CodexNotInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"notInstalled","capabilities":[]}]}""";

    private const string CodexInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"installed","installedVersion":"0.50.0","path":"C:\\h\\codex.cmd","capabilities":["fileEdit"]}]}""";

    private const string MixedAccounts =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"},{"id":"zai-codex","harness":"codex","name":"Z.ai (codex)","kind":"apiKey","status":"valid"}]}""";

    private const string MixedList =
        """{"sessions":[{"sessionId":"s_claude","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T09:00:00.000Z","title":"План","projectId":"p_1"},{"sessionId":"s_codex","harness":"codex","accountId":"zai-codex","projectPath":"C:\\work\\app","model":"gpt-5-codex","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T10:00:00.000Z","title":"Codex сессия","projectId":"p_1"}]}""";

    private const string OneProject =
        """{"projects":[{"id":"p_1","name":"Мой app","path":"C:\\work\\app","createdAt":"2026-12-26T08:00:00.000Z"}]}""";

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static T Params<T>(RpcMessage request, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, type)!;

    private static string HarnessOf(RpcMessage request) => Params<DefaultsGetParams>(request, ProtocolJson.Wire.DefaultsGetParams).Harness;

    private static FakeSupervisor Supervisor(Action<FakeSupervisor> extra) => SessionScenario.Supervisor(fake =>
    {
        fake.On(Methods.HarnessesCatalog, Catalog);
        fake.On(Methods.AccountsList, MixedAccounts);
        fake.On(Methods.DefaultsGet, request => RpcMessage.Success(request.Id!.Value, Element(HarnessOf(request) == "codex"
            ? """{"harness":"codex","accountId":"zai-codex","model":"gpt-5-codex"}"""
            : """{"harness":"claude"}""")));
        extra(fake);
    });

    private static ChoiceChip HarnessChip(Visual composer) =>
        (ChoiceChip)composer.Find<Chip>(chip => chip.DataContext is ChipViewModel { Label: "Харнес" })!;
}
