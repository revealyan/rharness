using System.Globalization;

namespace Rharness.Protocol;

/// <summary>
/// Сборщик хунка unified diff (вторая половина <see cref="UnifiedDiff"/>).
/// </summary>
public static partial class UnifiedDiff
{
    /// <summary>Хунок в сборке: раздаёт номера строк и знает, когда счётчики исчерпаны (тогда строки файла кончились).</summary>
    private sealed class HunkBuilder
    {
        private readonly List<DiffHunk> _hunks;

        private readonly List<DiffLine> _lines = [];

        private int _oldNumber;

        private int _newNumber;

        private int _oldLeft;

        private int _newLeft;

        private HunkBuilder(List<DiffHunk> hunks, int oldStart, int oldCount, int newStart, int newCount)
        {
            _hunks = hunks;
            OldStart = oldStart;
            OldCount = oldCount;
            NewStart = newStart;
            NewCount = newCount;
            _oldNumber = oldStart;
            _newNumber = newStart;
            _oldLeft = oldCount;
            _newLeft = newCount;
        }

        public int OldStart { get; }

        public int OldCount { get; }

        public int NewStart { get; }

        public int NewCount { get; }

        public static HunkBuilder Start(string header, List<DiffHunk> hunks)
        {
            // @@ -l[,s] +l[,s] @@ …
            var parts = header.Split(' ');
            var (oldStart, oldCount) = Range(parts[1][1..]);
            var (newStart, newCount) = Range(parts[2][1..]);
            return new HunkBuilder(hunks, oldStart, oldCount, newStart, newCount);
        }

        /// <summary>Строка принадлежит хунку — добавляет её; иначе false (счётчики исчерпаны или строка служебная) и хунок сброшен.
        /// Маркер «\» приходит после последней строки, когда счётчики уже исчерпаны, — поэтому сброс ленивый.</summary>
        public bool TryAdd(string line, out DiffLine diffLine)
        {
            if (line.StartsWith('\\'))
            {
                diffLine = new DiffLine(DiffLineKind.NoNewline, NoNewlineMarker, null, null);
            }
            else if (line.Length == 0 && (_oldLeft > 0 || _newLeft > 0))
            {
                diffLine = Take(DiffLineKind.Ctx, string.Empty); // контекстная пустая строка, потерявшая ведущий пробел
            }
            else if (line.Length > 0 && line[0] == '+' && _newLeft > 0)
            {
                diffLine = Take(DiffLineKind.Add, line[1..]);
            }
            else if (line.Length > 0 && line[0] == '-' && _oldLeft > 0)
            {
                diffLine = Take(DiffLineKind.Del, line[1..]);
            }
            else if (line.Length > 0 && line[0] == ' ' && _oldLeft > 0 && _newLeft > 0)
            {
                diffLine = Take(DiffLineKind.Ctx, line[1..]);
            }
            else
            {
                Flush();
                diffLine = null!;
                return false;
            }

            _lines.Add(diffLine);
            return true;
        }

        private DiffLine Take(DiffLineKind kind, string text)
        {
            int? old = null, @new = null;
            if (kind != DiffLineKind.Add)
            {
                old = _oldNumber++;
                _oldLeft--;
            }

            if (kind != DiffLineKind.Del)
            {
                @new = _newNumber++;
                _newLeft--;
            }

            return new DiffLine(kind, text, old, @new);
        }

        /// <summary>Собирает накопленные строки в хунок файла; повторно (без строк) — ничего.</summary>
        public void Flush()
        {
            if (_lines.Count > 0)
            {
                _hunks.Add(new DiffHunk(OldStart, OldCount, NewStart, NewCount, [.. _lines]));
                _lines.Clear();
            }
        }

        private static (int Start, int Count) Range(string spec)
        {
            var comma = spec.IndexOf(',');
            return comma < 0
                ? (int.Parse(spec, CultureInfo.InvariantCulture), 1)
                : (int.Parse(spec.AsSpan(0, comma), CultureInfo.InvariantCulture), int.Parse(spec.AsSpan(comma + 1), CultureInfo.InvariantCulture));
        }
    }
}
