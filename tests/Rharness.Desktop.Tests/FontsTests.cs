using Avalonia.Controls;
using Avalonia.Media;
using Rharness.Desktop;

namespace Rharness.Desktop.Tests;

/// <summary>
/// Шрифты «Стекла» грузятся из ассетов сборки (StekloFonts): Inter — по умолчанию для всего (иначе рисуется системный Segoe UI —
/// так было в сборке 1), начертания подбираются по весу, кириллица есть; JetBrains Mono — для кода. Проверяется и замер: ширина
/// строки в Inter отличается от Segoe UI, значит окно реально рисует Inter.
/// </summary>
public sealed class FontsTests : HeadlessTest
{
    [Fact]
    public Task Inter_is_process_default_with_weights_and_cyrillic_and_mono_loads() => OnUiAsync(() =>
    {
        var manager = FontManager.Current;
        Assert.Equal(StekloFonts.Inter, manager.DefaultFontFamily.ToString()); // семейство — из папки ассетов, не системное

        Assert.True(manager.TryGetGlyphTypeface(new Typeface(StekloFonts.Inter, FontStyle.Normal, FontWeight.Medium), out var medium));
        Assert.StartsWith("Inter", medium!.FamilyName); // имя начертания: «Inter Medium»
        Assert.Equal(FontWeight.Medium, medium.Weight);
        Assert.True(medium.TryGetGlyph('я', out _)); // кириллица — русский UI
        Assert.True(manager.TryGetGlyphTypeface(new Typeface(StekloFonts.Inter, FontStyle.Normal, FontWeight.SemiBold), out var semiBold));
        Assert.Equal(FontWeight.SemiBold, semiBold!.Weight);

        Assert.True(manager.TryGetGlyphTypeface(new Typeface(StekloFonts.Mono), out var mono));
        Assert.StartsWith("JetBrains Mono", mono!.FamilyName);

        double Width(FontFamily? family)
        {
            var block = new TextBlock { Text = "Новая сессия Привет OAuth 12345", FontSize = 15, FontFamily = family! };
            var window = new Window { Width = 800, Height = 300, Content = block };
            window.Show();
            window.UpdateLayout();
            var width = block.DesiredSize.Width;
            window.Close();
            return width;
        }

        var implicitWidth = Width(null); // без шрифта — дефолт процесса
        Assert.Equal(Width(new FontFamily(StekloFonts.Inter)), implicitWidth);
        Assert.NotEqual(Width(new FontFamily("Segoe UI")), implicitWidth);
        return Task.FromResult(true);
    });
}
