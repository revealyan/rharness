using System.Net;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Скачивание архива навыка в файл каталога данных: таймаут 2 мин, лимит 50 МБ (больше — <see cref="InvalidDataException"/>),
/// код не 2xx — <see cref="HttpRequestException"/>, как обрыв сети.
/// </summary>
internal static class SkillDownloader
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    public const long MaximumBytes = 50L * 1024 * 1024;

    public static async Task DownloadAsync(IFileSystem fileSystem, Func<HttpClient> http, string url, string archive, CancellationToken ct)
    {
        using var client = http();
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limited.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("user-agent", "rharness");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limited.Token);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(limited.Token);
        using var output = fileSystem.OpenWrite(archive);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, limited.Token)) > 0)
        {
            total += read;
            if (total > MaximumBytes)
            {
                throw new InvalidDataException($"архив больше {MaximumBytes / 1024 / 1024} МБ");
            }

            output.Write(buffer, 0, read);
        }
    }
}
