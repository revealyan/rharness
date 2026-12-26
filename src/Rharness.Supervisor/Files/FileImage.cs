using Rharness.Protocol;

namespace Rharness.Supervisor.Files;

/// <summary>
/// <c>files/image</c>: файл целиком в base64 (до <see cref="MaxBytes"/> — 10 МБ, без ресайза: подходящего инструмента
/// в зависимостях нет, <c>maxWidth</c> принят, но не действует) с MIME по расширению и размерами из заголовка.
/// Картинка больше лимита — -32023 FILE_TOO_LARGE: по каналу такие не ходят.
/// </summary>
public static class FileImage
{
    public const long MaxBytes = 10L * 1024 * 1024;

    public static async Task<FilesImageResult> ReadAsync(string fullPath, string path, CancellationToken ct)
    {
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, useAsync: true);
        var size = stream.Length;
        if (size > MaxBytes)
        {
            throw FileErrors.TooLarge(path, size, MaxBytes);
        }

        var data = new byte[size];
        await stream.ReadExactlyAsync(data, ct).ConfigureAwait(false);
        var dimensions = ImageDimensions.Read(data);
        return new FilesImageResult(
            FileTypes.MimeOf(path),
            Convert.ToBase64String(data),
            dimensions?.Width,
            dimensions?.Height);
    }
}
