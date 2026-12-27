using System.Text;
using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Компактная выжимка переписки для фоновых микрозапросов (R0.5c): имя сессии по первому ходу и саммари для переноса —
/// «Человек: … / Ассистент: …» по обменам, реплики и ответы обрезаны (<see cref="LineLimit"/>), число обменов —
/// <see cref="MaxTurns"/>; инструментами и размышлениями модель-помощник не кормим. Кормится событиями живой сессии
/// (<see cref="ManagedSession.Observe"/>) или событиями из хранилища (закрытая сессия). Потокобезопасность — замок
/// <see cref="ManagedSession"/>, сам класс не синхронизируется.
/// </summary>
public sealed class SessionTranscript
{
    public const int LineLimit = 600;

    public const int MaxTurns = 12;

    private readonly List<string> _lines = [];
    private readonly StringBuilder _assistant = new();
    private bool _assistantOpen;

    /// <summary>Сколько реплик человека увидено — триггер «после 3 реплик» для имени.</summary>
    public int UserMessages { get; private set; }

    /// <summary>Текст последнего закончившегося хода ассистента (склеенные textDelta) — саммари, которое сделал сам харнес;
    /// сбрасывается репликой человека: харнес, умерший посреди хода, оставляет пусто, и перенос идёт к микрозапросу.</summary>
    public string LastTurnText { get; private set; } = string.Empty;

    public void Apply(SessionEvent evt)
    {
        switch (evt)
        {
            case UserMessageEvent user:
                if (string.IsNullOrWhiteSpace(user.Text))
                {
                    break;
                }

                UserMessages++;
                LastTurnText = string.Empty; // новый ход: текст прошлого хода больше не «последний» (умерла, не ответив — пусто)
                if (_lines.Count >= MaxTurns * 2 - 1)
                {
                    break; // лимит обменов: реплика без места под ответ не записывается
                }

                CloseAssistant();
                _lines.Add("Человек: " + Cut(user.Text));
                break;
            case TextDeltaEvent text:
                if (_assistant.Length < LineLimit)
                {
                    _assistantOpen = true;
                    _assistant.Append(text.Text);
                }

                break;
            case TurnEndEvent:
                CloseAssistant();
                break;
            case SessionEndEvent or ProcessStateEvent { State: ProcessState.Exited }:
                CloseAssistant();
                break;
        }
    }

    /// <summary>Переписка строкой: первые <paramref name="turns"/> обменов (по умолчанию все), не длиннее <paramref name="maxChars"/>; пусто — <c>null</c>.</summary>
    public string? Render(int? turns = null, int maxChars = 8000)
    {
        var lines = turns is { } n ? _lines.Take(n * 2) : _lines;
        var text = string.Join('\n', lines);
        return text.Length == 0 ? null : text.Length <= maxChars ? text : text[..maxChars] + "…";
    }

    private void CloseAssistant()
    {
        if (!_assistantOpen)
        {
            return;
        }

        _assistantOpen = false;
        var text = _assistant.ToString().Trim();
        _assistant.Clear();
        if (text.Length == 0 || _lines.Count >= MaxTurns * 2)
        {
            return;
        }

        LastTurnText = text;
        _lines.Add("Ассистент: " + Cut(text));
    }

    private static string Cut(string text)
    {
        var flat = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return flat.Length <= LineLimit ? flat : flat[..LineLimit] + "…";
    }
}
