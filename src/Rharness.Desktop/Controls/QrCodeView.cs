using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Net.Codecrete.QrCodeGenerator;

namespace Rharness.Desktop.Controls;

/// <summary>
/// QR-код текста (<see cref="Text"/>, обычно url с токеном) — векторной геометрией по матрице модулей
/// (Net.Codecrete.QrCodeGenerator, R0.10b): чётко в любом масштабе, без растровых библиотек. Белая подложка с тихой зоной
/// 4 модуля — обязательна для считывания на тёмной теме. <see cref="ModuleCount"/> — сторона в модулях (0 — текста нет);
/// для тестов и диагностики. Перекодирует при смене текста.
/// </summary>
public sealed class QrCodeView : Control
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<QrCodeView, string?>(nameof(Text));

    private const int QuietZone = 4;
    private static readonly IBrush Light = new SolidColorBrush(Colors.White);
    private static readonly IBrush Dark = new SolidColorBrush(Color.Parse("#FF111111"));
    private bool[][] _modules = [];

    public QrCodeView()
    {
        Focusable = false;
    }

    /// <summary>Что кодируем; пусто — ничего не рисуется.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Сторона кода в модулях без тихой зоны; 0 — текста нет.</summary>
    public int ModuleCount => _modules.Length;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            Encode(change.GetNewValue<string?>());
            InvalidateVisual();
        }
    }

    private void Encode(string? text)
    {
        _modules = [];
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var code = QrCode.EncodeText(text, QrCode.Ecc.Medium);
        var size = code.Size;
        _modules = new bool[size][];
        for (var y = 0; y < size; y++)
        {
            var row = new bool[size];
            for (var x = 0; x < size; x++)
            {
                row[x] = code.GetModule(x, y);
            }

            _modules[y] = row;
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = _modules.Length;
        if (size == 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        // квадрат по меньшей стороне; единица = один модуль
        var units = size + QuietZone * 2;
        var unit = Math.Floor(Math.Min(Bounds.Width, Bounds.Height) / units);
        if (unit <= 0)
        {
            return;
        }

        var side = unit * units;
        var left = Math.Floor((Bounds.Width - side) / 2);
        var top = Math.Floor((Bounds.Height - side) / 2);
        context.FillRectangle(Light, new Rect(left, top, side, side), 8f);
        context.DrawGeometry(Dark, null, Build(left + QuietZone * unit, top + QuietZone * unit, unit));
    }

    /// <summary>Тёмные модули — прямоугольниками: подряд идущие в строке склеены (меньше фигур, чем модулей).</summary>
    private StreamGeometry Build(double originX, double originY, double unit)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        var size = _modules.Length;
        for (var y = 0; y < size; y++)
        {
            var row = _modules[y];
            var x = 0;
            while (x < size)
            {
                if (!row[x])
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < size && row[x])
                {
                    x++;
                }

                var rect = new Rect(originX + start * unit, originY + y * unit, (x - start) * unit, unit);
                ctx.SetFillRule(FillRule.NonZero);
                ctx.BeginFigure(rect.TopLeft, true);
                ctx.LineTo(rect.TopRight);
                ctx.LineTo(rect.BottomRight);
                ctx.LineTo(rect.BottomLeft);
                ctx.EndFigure(true);
            }
        }

        return geometry;
    }
}
