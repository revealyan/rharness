using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Status;

/// <summary>
/// Одно окно лимита (feature 1.24): израсходовано в процентах (<see cref="UsageWindow.UsedPct"/>, 0–100), когда сбросится и
/// через сколько. Без данных (<see cref="UsedPct"/> null) — прочерк. Перерисовка — другой блок статус-бара, здесь только числа.
/// </summary>
public sealed class LimitWindowViewModel : ViewModelBase
{
    private double? _usedPct;
    private DateTime? _resetsAt;

    public double? UsedPct
    {
        get => _usedPct;
        private set
        {
            if (Set(ref _usedPct, value))
            {
                RaiseChanged(nameof(UsedText), nameof(HasWindow));
            }
        }
    }

    public DateTime? ResetsAt
    {
        get => _resetsAt;
        private set
        {
            if (Set(ref _resetsAt, value))
            {
                RaiseChanged(nameof(ResetsInText), nameof(ResetsText));
            }
        }
    }

    public bool HasWindow => UsedPct is not null;

    /// <summary>«43%» · «—».</summary>
    public string UsedText => UsedPct is { } pct ? Formatting.Percent(pct / 100) : "—";

    /// <summary>«сброс в 14:05» — локальное время.</summary>
    public string ResetsText => ResetsAt is { } at ? "сброс в " + Formatting.Time(at) : string.Empty;

    /// <summary>«через 1 ч 5 мин» · «через 20 мин» · «сейчас» (окно в прошлом — провайдер ещё не обновил).</summary>
    public string ResetsInText => ResetsAt is { } at
        ? at <= DateTime.UtcNow ? "сброс сейчас" : "через " + Formatting.Duration((int)Math.Min((at - DateTime.UtcNow).TotalMilliseconds, int.MaxValue))
        : string.Empty;

    internal void Apply(UsageWindow? window)
    {
        UsedPct = window?.UsedPct;
        ResetsAt = window?.ResetsAt;
    }
}

/// <summary>
/// Лимиты плана аккаунта (features 1.24, 4.37; R0.8c <c>accounts/usage</c>): окна «5 часов» и «неделя», источник (Z.ai по ключу ·
/// Claude по OAuth · нет), ошибка провайдера человекочитаемо. Одно значение на аккаунт для статус-бара: <see cref="RefreshAsync"/>
/// спрашивает супервизора (кэш 5 минут; <c>refresh</c> — мимо), <see cref="Bind"/> подписывается на <c>accounts/usageChanged</c>
/// (фоновый опрос каждые 10 минут, пока у аккаунта есть живая сессия) и шлёт новые окна сюда же. Обновления свойств — через
/// <see cref="IUiDispatcher"/> (ответы приходят в пуле, уведомления — в потоке чтения канала).
/// </summary>
public sealed class LimitsViewModel(string accountId, IUiDispatcher? dispatcher = null) : ViewModelBase
{
    private readonly IUiDispatcher _dispatcher = dispatcher ?? SynchronousDispatcher.Instance;
    private UsageSource _source;
    private string? _error;
    private bool _isLoading;

    public string AccountId { get; } = accountId;

    public LimitWindowViewModel FiveHour { get; } = new();

    public LimitWindowViewModel Weekly { get; } = new();

    public UsageSource Source
    {
        get => _source;
        private set
        {
            if (Set(ref _source, value))
            {
                OnPropertyChanged(nameof(SourceText));
            }
        }
    }

    /// <summary>«Z.ai» · «Claude подписка» · «нет источника».</summary>
    public string SourceText => Source switch
    {
        UsageSource.Zai => "Z.ai",
        UsageSource.Oauth => "Claude подписка",
        _ => "нет источника",
    };

    /// <summary>Почему лимитов нет (сеть, 401, протухший токен) — текстом провайдера/супервизора, без секретов.</summary>
    public string? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                OnPropertyChanged(nameof(SummaryText));
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    public bool HasWindows => FiveHour.HasWindow || Weekly.HasWindow;

    /// <summary>«5 часов 43% · неделя 28%» · текст ошибки · «—».</summary>
    public string SummaryText => HasWindows
        ? string.Join(" · ", new[] { (Label: "5 часов", Window: FiveHour), (Label: "неделя", Window: Weekly) }
            .Where(part => part.Window.HasWindow).Select(part => part.Label + " " + part.Window.UsedText))
        : Error ?? "—";

    /// <summary><c>accounts/usage</c>: результат — в окна; ошибка канала — тоже текстом (виджет не рвётся).</summary>
    public async Task RefreshAsync(SupervisorClient client, bool refresh = false)
    {
        _dispatcher.Post(() => IsLoading = true);
        try
        {
            var usage = await client.Accounts.UsageAsync(AccountId, refresh).ConfigureAwait(false);
            _dispatcher.Post(() => Apply(usage));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
        finally
        {
            _dispatcher.Post(() => IsLoading = false);
        }
    }

    /// <summary>Результат или уведомление: окна, источник, ошибка (пустой <c>error</c> — всё хорошо).</summary>
    public void Apply(AccountsUsageResult usage)
    {
        Source = usage.Source;
        Error = usage.Error;
        FiveHour.Apply(usage.FiveHour);
        Weekly.Apply(usage.Weekly);
        RaiseChanged(nameof(HasWindows), nameof(SummaryText));
    }

    /// <summary>Фоновый опрос супервизора (<c>accounts/usageChanged</c>) — только этот аккаунт; Dispose — отписка.</summary>
    public IDisposable Bind(SupervisorClient client)
    {
        void Handler(AccountsUsageChangedNotification notification)
        {
            if (notification.AccountId == AccountId)
            {
                _dispatcher.Post(() => Apply(notification.Usage));
            }
        }

        client.UsageChanged += Handler;
        return new Subscription(() => client.UsageChanged -= Handler);
    }

    private sealed class Subscription(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
