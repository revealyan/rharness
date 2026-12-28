using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Композер: промпт-бокс с рядом чипов = спека запуска (features 10.1): харнес · аккаунт · проект · ветка/worktree ·
/// права · модель · усилие. Чипы «Ветка» и «Усилие» в сборке 1 показаны, но выключены — в <c>SessionStartParams</c> полей нет.
/// Команды (Отправить / Прервать / Правка на лету) — у <see cref="SessionViewModel"/>, ему нужен id сессии.
/// </summary>
public sealed partial class ComposerViewModel : ViewModelBase
{
    private string _text = string.Empty;
    private string? _error;

    public ComposerViewModel()
    {
        Project = new TextChipViewModel("Проект", hint: "Папка проекта — станет рабочей папкой харнеса");
        WatchAttachments(); // R0.4: вложения меняют CanSend
        Harness = new ChoiceChipViewModel<string>("Харнес");
        Account = new ChoiceChipViewModel<string>("Аккаунт");
        Branch = new ChoiceChipViewModel<string>("Ветка", isEnabled: false, hint: "В сборке 1 ветки и worktree не поддерживаются");
        Permission = new ChoiceChipViewModel<PermissionMode>("Права");
        Model = new TextChipViewModel("Модель", hint: "Пусто — модель харнеса по умолчанию");
        Effort = new ChoiceChipViewModel<string>("Усилие", isEnabled: false, hint: "В сборке 1 в протоколе нет поля усилия");
        Permission.SetOptions(Modes, PermissionMode.Default);
        foreach (var chip in Chips)
        {
            chip.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ChipViewModel.ValueText))
                {
                    SpecChanged?.Invoke(this);
                }
            };
        }

        // R0.11b: смена харнеса — аккаунты и модель этого харнеса; серый «не установлен → Установить» — событие наружу
        Harness.SelectionChanged += _ => ApplyHarness();
        Harness.OptionActivated += (_, option) => HarnessInstallRequested?.Invoke(option.Value);
    }

    /// <summary>Режимы прав чипа: значение спеки и заголовок.</summary>
    public static IReadOnlyList<ChipOption<PermissionMode>> Modes { get; } =
    [
        new(PermissionMode.Default, "по умолчанию"),
        new(PermissionMode.AcceptEdits, "правки разрешены"),
        new(PermissionMode.Plan, "план"),
        new(PermissionMode.BypassPermissions, "без вопросов"),
    ];

    public TextChipViewModel Project { get; }

    public ChoiceChipViewModel<string> Harness { get; }

    public ChoiceChipViewModel<string> Account { get; }

    public ChoiceChipViewModel<string> Branch { get; }

    public ChoiceChipViewModel<PermissionMode> Permission { get; }

    public TextChipViewModel Model { get; }

    public ChoiceChipViewModel<string> Effort { get; }

    /// <summary>Текст промпта; многострочный.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (Set(ref _text, value))
            {
                OnPropertyChanged(nameof(CanSend));
                TextChanged?.Invoke(this);
            }
        }
    }

    /// <summary>Ошибка отправки/прерывания — красной строкой под полем.</summary>
    public string? Error
    {
        get => _error;
        set => Set(ref _error, value);
    }

    /// <summary>Есть текст или хоть одно вложение (картинка без подписи — тоже сообщение, R0.4).</summary>
    public bool CanSend => !string.IsNullOrWhiteSpace(Text) || HasAttachments;

    /// <summary>Текст изменился — сессия пересчитывает CanExecute команд.</summary>
    public event Action<ComposerViewModel>? TextChanged;

    /// <summary>Любой чип изменил значение (проект, харнес, аккаунт, права…) — условие черновика другое, команды пересчитываются.</summary>
    public event Action<ComposerViewModel>? SpecChanged;

    /// <summary>Все чипы одним списком — для ряда чипов в view.</summary>
    public IReadOnlyList<ChipViewModel> Chips =>
    [Harness, Account, Project, Branch, Permission, Model, Effort];

    /// <summary>Спека запуска из чипов; промпт и вложения добавляет сессия.</summary>
    public SessionStartParams BuildSpec(string? prompt, IReadOnlyList<Attachment>? attachments = null) => new(
        Harness.SelectedValue ?? string.Empty,
        Project.Value.Trim(),
        Account.SelectedValue ?? string.Empty,
        string.IsNullOrWhiteSpace(Model.Value) ? null : Model.Value.Trim(),
        Permission.Selected?.Value,
        prompt,
        Attachments: attachments as Attachment[] ?? attachments?.ToArray());

    /// <summary>Init-сообщение харнеса (результат <c>session/start</c>): модель и права, как их понял харнес; cwd.</summary>
    public void ApplyStart(SessionStartResult start)
    {
        Model.Value = start.Model;
        Permission.Selected = Permission.TypedOptions.FirstOrDefault(option => option.Value == start.PermissionMode);
        Project.Value = start.Cwd;
    }

    /// <summary>Сессия запущена: спека уже ушла, чипы только показывают её.</summary>
    public void Lock()
    {
        foreach (var chip in Chips)
        {
            chip.IsEnabled = false;
        }
    }
}
