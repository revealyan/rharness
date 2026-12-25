using Avalonia;
using Avalonia.Media;

namespace Rharness.Desktop;

/// <summary>
/// Шрифты «Стекла» (Perimeter v2: Inter + JetBrains Mono) — файлы в <c>Assets/Fonts</c> (Inter 4.1 и JetBrains Mono 2.304,
/// обе OFL — лицензии рядом с файлами), подключены как AvaloniaResource. Семейство задаётся адресом папки ассетов и именем
/// внутри файла: Avalonia сканирует папку и подбирает начертание по FontWeight (Regular / Medium / SemiBold / Bold).
/// То же — в headless-тестах, поэтому снимки рисуются тем же шрифтом, что и окно. Ключи — в Themes/Steklo.axaml.
/// </summary>
public static class StekloFonts
{
    /// <summary>Inter — весь интерфейс (шкала: title 17 SemiBold · subtitle 15 Medium · body 15/14 · meta 13 · caption 11).</summary>
    public const string Inter = "avares://rharness/Assets/Fonts#Inter";

    /// <summary>JetBrains Mono — код, пути, дифф, токены.</summary>
    public const string Mono = "avares://rharness/Assets/Fonts#JetBrains Mono";

    /// <summary>Inter — семейство по умолчанию для всего, что не указало шрифт (Fluent-темы, попапы, системные контролы).</summary>
    public static AppBuilder WithStekloFonts(this AppBuilder builder) =>
        builder.With(new FontManagerOptions { DefaultFamilyName = Inter, FontFallbacks = [new FontFallback { FontFamily = Inter }] });
}
