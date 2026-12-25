using System.Net;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Tests.Harnesses;

/// <summary>Собирает отчёты прогресса синхронно, в порядке поступления.</summary>
public sealed class RecordingProgress : IProgress<InstallProgress>
{
    public List<InstallProgress> Reports { get; } = [];

    public InstallStep[] Steps => Reports.Select(r => r.Step).ToArray();

    public void Report(InstallProgress value) => Reports.Add(value);
}

/// <summary>Http не ходит: запоминает адреса, отвечает заготовкой — потоком байт или ошибкой.</summary>
public sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    public List<string> RequestedUrls { get; } = [];

    /// <summary>Отдаёт байты как тело ответа 200 с объявленной длиной.</summary>
    public static FakeHttpMessageHandler ReturningBytes(byte[] body) => new(_ =>
    {
        var content = new StreamContent(new MemoryStream(body, writable: false));
        content.Headers.ContentLength = body.Length;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    });

    /// <summary>Каждый запрос падает исключением — как обрыв сети.</summary>
    public static FakeHttpMessageHandler Throwing(Exception exception) => new(_ => Task.FromException<HttpResponseMessage>(exception));

    /// <summary>Клиент на этом обработчике; сам обработчик остаётся живым, чтобы читать RequestedUrls.</summary>
    public HttpClient CreateClient() => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestedUrls.Add(request.RequestUri!.ToString());
        return send(request);
    }
}
