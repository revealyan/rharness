using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Происхождение имени и переписка (R0.5c, features 2.7): имя бывает из промпта (старт / первое сообщение), унаследованное
/// при resume, от модели (<see cref="AcceptAiTitle"/> — фоновый микрозапрос после первого хода) и ручное (<c>session/rename</c>,
/// <see cref="MarkTitleManual"/>). Ручное автоматическое не перезаписывает; попыток микрозапроса — не больше
/// <see cref="MaxTitleAttempts"/> (первый ход и, если имя всё ещё из промпта, третья реплика). Переписку собирает
/// <see cref="Observe"/> — насос подаёт ему каждое событие сессии, включая реплики человека. Под замком <see cref="_gate"/>.
/// </summary>
public sealed partial class ManagedSession
{
    /// <summary>Микрозапрос имени: после первого хода и ещё раз после третьей реплики, если первый промолчал.</summary>
    public const int MaxTitleAttempts = 2;

    private bool _titleManual;
    private bool _titleFromAi;
    private int _titleAttempts;

    public SessionTranscript Transcript { get; } = new();

    /// <summary>Имя поставил человек — автоматическое его не трогает (колонка <c>title_manual</c>, схема 15).</summary>
    public bool TitleIsManual
    {
        get
        {
            lock (_gate)
            {
                return _titleManual;
            }
        }
    }

    /// <summary>Имя придумала модель — повторно не просим.</summary>
    public bool TitleFromAi
    {
        get
        {
            lock (_gate)
            {
                return _titleFromAi;
            }
        }
    }

    /// <summary>Пора спросить модель: имя не ручное и ещё не от модели, попытки не исчерпаны.</summary>
    public bool NeedsAiTitle
    {
        get
        {
            lock (_gate)
            {
                return !_titleManual && !_titleFromAi && _titleAttempts < MaxTitleAttempts;
            }
        }
    }

    /// <summary>Сколько раз уже просили (0 — ещё ни разу: насос ждёт первого хода).</summary>
    public int TitleAttempts
    {
        get
        {
            lock (_gate)
            {
                return _titleAttempts;
            }
        }
    }

    /// <summary>Счётчик попыток — вызов, который реально идёт к провайдеру; повторных параллельных запросов не бывает.</summary>
    public bool TryBeginTitleAttempt()
    {
        lock (_gate)
        {
            if (_titleManual || _titleFromAi || _titleAttempts >= MaxTitleAttempts)
            {
                return false;
            }

            _titleAttempts++;
            return true;
        }
    }

    /// <summary>Модель придумала имя: принимаем, пока человек не успел переименовать (иначе — false, имя не менялось).</summary>
    public bool AcceptAiTitle(string title)
    {
        lock (_gate)
        {
            if (_titleManual)
            {
                return false;
            }

            _title = title;
            _titleFromAi = true;
            return true;
        }
    }

    /// <summary><c>session/rename</c>: имя от человека — далее только человек его и меняет.</summary>
    public void MarkTitleManual()
    {
        lock (_gate)
        {
            _titleManual = true;
            _titleFromAi = false;
        }
    }

    /// <summary>Перенос (R0.5c): новая сессия — дочка переносимой с готовым именем; харнесу ничего не передаётся (чистый контекст).</summary>
    public void Adopt(string parentId, string title)
    {
        lock (_gate)
        {
            ParentId = parentId;
            _title = title;
            _titleFromAi = true; // «→ старое имя» — не из промпта-саммари, моделе имя придумывать не нужно
        }
    }

    /// <summary>Насос подаёт каждое событие сессии (включая реплики человека) — копится выжимка переписки для имени и саммари.</summary>
    public void Observe(SessionEvent evt)
    {
        lock (_gate)
        {
            Transcript.Apply(evt);
        }
    }
}
