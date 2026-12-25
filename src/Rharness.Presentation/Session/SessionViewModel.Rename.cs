namespace Rharness.Presentation.Session;

/// <summary>
/// Переименование (features 2.7, ручное имя): <see cref="BeginRenameCommand"/> открывает правку (<see cref="IsRenaming"/>,
/// текст — <see cref="TitleEditText"/>, двусторонний биндинг), <see cref="RenameCommand"/> шлёт <c>session/rename</c>,
/// <see cref="CancelRenameCommand"/> закрывает правку. Имя хранится у супервизора; строку сайдбара обновляет
/// <see cref="TitleChanged"/>.
/// </summary>
public sealed partial class SessionViewModel
{
    private bool _isRenaming;
    private string _titleEditText = string.Empty;

    /// <summary>Правка имени открыта: view показывает поле вместо заголовка.</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        private set
        {
            if (Set(ref _isRenaming, value))
            {
                RaiseCommands();
            }
        }
    }

    /// <summary>Текст поля правки; после правки — новое имя.</summary>
    public string TitleEditText
    {
        get => _titleEditText;
        set
        {
            if (Set(ref _titleEditText, value))
            {
                RenameCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanRename => !IsDraft && !IsRenaming;

    public bool CanRenameCommit => IsRenaming && !string.IsNullOrWhiteSpace(TitleEditText);

    private void BeginRename()
    {
        TitleEditText = Title ?? string.Empty;
        IsRenaming = true;
    }

    /// <summary><c>session/rename</c>; успех — имя в сессии и строке сайдбара, правка закрыта; ошибка — под полем.</summary>
    public async Task RenameAsync(string title)
    {
        var trimmed = title.Trim();
        if (trimmed.Length == 0 || SessionId is not { } id)
        {
            return;
        }

        Composer.Error = null;
        try
        {
            await _client.Sessions.RenameAsync(id, trimmed).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Title = trimmed;
                _titleIsFallback = false;
                IsRenaming = false;
                TitleChanged?.Invoke(this);
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Composer.Error = ErrorText.Describe(e));
        }
    }
}
