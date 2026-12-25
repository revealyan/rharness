using Rharness.Client;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation;

/// <summary>
/// «Готово» (features 0.2, 0.3): рабочий аккаунт (<c>status: valid</c>) и его харнес установлен. Пересчитывается при
/// подключении и на каждое изменение в настройках (<see cref="SettingsViewModel.Changed"/>); заодно — что подставить
/// в чипы черновика (установленные харнесы, известные аккаунты).
/// </summary>
public sealed partial class AppViewModel
{
    private sealed record Readiness(bool IsConfigured, string? Reason, string[] InstalledHarnesses, AccountInfo[] Accounts);

    private static async Task<Readiness> ReadinessAsync(SupervisorClient client)
    {
        var accounts = (await client.Accounts.ListAsync().ConfigureAwait(false)).Accounts;
        var harnesses = (await client.Harnesses.StatusAsync().ConfigureAwait(false)).Harnesses;
        var installed = harnesses.Where(harness => harness.State is HarnessState.Installed or HarnessState.InstalledOutdated)
            .Select(harness => harness.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var working = accounts.Where(account => account.Status == AccountStatus.Valid).ToArray();
        var configured = working.Any(account => installed.Contains(account.Harness));
        var reason = accounts.Length == 0
            ? "нет аккаунта"
            : working.Length == 0
                ? "нет рабочего аккаунта — проверьте его"
                : configured ? null : "харнес не установлен";
        return new Readiness(configured, reason, installed.Order(StringComparer.OrdinalIgnoreCase).ToArray(), accounts);
    }

    private void ApplyReadiness(Readiness readiness) => ApplyReadiness(Shell, readiness);

    private void ApplyReadiness(ShellViewModel? shell, Readiness readiness)
    {
        shell?.SetLaunchContext(readiness.InstalledHarnesses, readiness.Accounts);
        IsConfigured = readiness.IsConfigured;
        NotConfiguredReason = readiness.Reason;
    }

    /// <summary>Пересчёт «готово»; выполняющийся пересчёт — <see cref="ReadinessRefresh"/> (тест ждёт его, чтобы не гадать).</summary>
    public Task RefreshReadinessAsync()
    {
        var client = _client;
        if (client is null)
        {
            return Task.CompletedTask;
        }

        return _readinessRefresh = RunAsync(client);

        async Task RunAsync(SupervisorClient current)
        {
            Readiness readiness;
            try
            {
                readiness = await ReadinessAsync(current).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                readiness = new Readiness(false, ErrorText.Describe(e), [], []);
            }

            _dispatcher.Post(() => ApplyReadiness(readiness));
        }
    }

    private void OnSettingsChanged() => _ = RefreshReadinessAsync();
}
