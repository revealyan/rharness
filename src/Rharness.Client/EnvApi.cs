using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>Метод <c>env/detect</c> (раздел 3): окружение машины — вкладка «Окружение». Тексты («что даёт», подсказка установки) — на стороне супервизора.</summary>
public sealed class EnvApi(RpcConnection connection)
{
    /// <summary>git · docker · podman · node · npm · python · uv · dotnet · gh · bash · powershell — найдено ли, версия, путь.</summary>
    public Task<EnvDetectResult> DetectAsync(CancellationToken ct = default) =>
        connection.CallAsync<EnvDetectResult>(Methods.EnvDetect, ct);
}
