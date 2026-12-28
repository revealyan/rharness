using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Просмотр файла в панели «Файлы»: вид по расширению, чтение текста/картинки, «открыть внешним».</summary>
public sealed partial class FilesViewModel
{
    /// <summary>
    /// Показать файл под деревом: текст/Markdown — <c>files/read</c>, картинка — <c>files/image</c>, PDF/видео/бинарные —
    /// сразу без чтения (вид предложит «Открыть внешним»). Ответ применяется только если человек ещё не выбрал другой файл.
    /// </summary>
    public async Task ShowPreviewAsync(FileNodeViewModel node)
    {
        var kind = FileKinds.KindOf(node.Path);
        var preview = new FilePreviewViewModel(node.Path, kind) { Size = node.Size ?? 0 };
        Preview = preview;
        if (!preview.NeedsContent)
        {
            return;
        }

        preview.BeginLoad();
        if (_client is null || _projectPath() is not { Length: > 0 } project)
        {
            preview.Fail("Папка проекта не выбрана.");
            return;
        }

        try
        {
            if (kind == FilePreviewKind.Image)
            {
                var image = await _client.Files.ImageAsync(project, node.Path).ConfigureAwait(false);
                _dispatcher.Post(() =>
                {
                    if (ReferenceEquals(Preview, preview))
                    {
                        preview.ApplyImage(image.Base64, image.Mime);
                    }
                });
                return;
            }

            var read = await _client.Files.ReadAsync(project, node.Path).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (ReferenceEquals(Preview, preview))
                {
                    preview.ApplyText(read);
                }
            });
        }
        catch (Exception e)
        {
            var message = DescribeRead(e, node.Path);
            _dispatcher.Post(() =>
            {
                if (ReferenceEquals(Preview, preview))
                {
                    preview.Fail(message);
                }
            });
        }
    }

    /// <summary>Внешнее приложение: узел дерева или просмотр — вид (Desktop) открывает <c>explorer</c>/<c>Process.Start</c>.</summary>
    public void OpenExternal(string path)
    {
        if (_projectPath() is { Length: > 0 } project)
        {
            _openExternal?.Invoke(project, path);
        }
    }

    /// <summary>Ошибка чтения по-русски: файл исчез, больше лимита, нет прав; остальное — <see cref="ErrorText"/>.</summary>
    internal static string DescribeRead(Exception e, string path)
    {
        if (e is RpcException rpc)
        {
            if (rpc.Is(RpcErrorCode.FileNotFound))
            {
                return "Файл исчез: " + path;
            }

            if (rpc.Is(RpcErrorCode.FileTooLarge))
            {
                return "Файл больше 10 МБ — по каналу не передаётся.";
            }
        }

        return ErrorText.Describe(e);
    }
}
