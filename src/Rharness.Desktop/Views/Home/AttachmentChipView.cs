using Avalonia;
using Avalonia.Controls;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Чип вложения: DataContext — <see cref="AttachmentItemViewModel"/> (композер: с «✕») или <see cref="AttachmentInfo"/>
/// (транскрипт: только показать). Тексты для XAML выставляет здесь — оба типа не имеют общего интерфейса.
/// <see cref="IsRemovable"/> — false для транскрипта (крестик скрыт и без команды).
/// </summary>
public partial class AttachmentChipView : UserControl
{
    public static readonly StyledProperty<string> FileNameProperty = AvaloniaProperty.Register<AttachmentChipView, string>(nameof(FileName));

    public static readonly StyledProperty<string> SizeTextProperty = AvaloniaProperty.Register<AttachmentChipView, string>(nameof(SizeText));

    public static readonly StyledProperty<bool> IsImageProperty = AvaloniaProperty.Register<AttachmentChipView, bool>(nameof(IsImage));

    public static readonly StyledProperty<bool> IsRemovableProperty = AvaloniaProperty.Register<AttachmentChipView, bool>(nameof(IsRemovable), true);

    public string FileName { get => GetValue(FileNameProperty); private set => SetValue(FileNameProperty, value); }

    public string SizeText { get => GetValue(SizeTextProperty); private set => SetValue(SizeTextProperty, value); }

    public bool IsImage { get => GetValue(IsImageProperty); private set => SetValue(IsImageProperty, value); }

    /// <summary>Показывать «✕» (композер); в транскрипте — false.</summary>
    public bool IsRemovable { get => GetValue(IsRemovableProperty); set => SetValue(IsRemovableProperty, value); }

    public AttachmentChipView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Apply();
    }

    private void Apply()
    {
        switch (DataContext)
        {
            case AttachmentItemViewModel item:
                FileName = item.Name;
                SizeText = item.SizeText;
                IsImage = item.IsImage;
                break;
            case AttachmentInfo info:
                FileName = info.Name;
                SizeText = Formatting.Bytes(info.SizeBytes);
                IsImage = AttachmentFiles.IsImage(info.Mime);
                break;
        }
    }
}
