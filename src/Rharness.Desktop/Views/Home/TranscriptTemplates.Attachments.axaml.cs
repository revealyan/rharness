using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Словарь шаблонов реплики человека и ответа с вложениями (R0.4). Avalonia ищет DataTemplate по типу только в
/// DataTemplates логического дерева (и в Application.DataTemplates), ресурсы она не смотрит — поэтому словарь
/// имеет класс, а TranscriptView переносит его шаблоны в свои DataTemplates одной строкой.
/// </summary>
public partial class TranscriptTemplatesAttachments : ResourceDictionary
{
    public TranscriptTemplatesAttachments() => AvaloniaXamlLoader.Load(this);
}
