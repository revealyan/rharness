using System.Text.Json;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Remote;

/// <summary>Включение доступа (<c>remote/enable</c>): параметры формы → ответ применяется, статус перечитан (клиенты, счётчик); ошибки — по-человечески.</summary>
public sealed partial class RemoteControlViewModel
{
    private async Task EnableAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _api.EnableAsync(bindToLan: BindToLan, ttlMinutes: SelectedTtl.Minutes, allowStart: AllowStart).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Error = null;
                Apply(result);
            });
            await RefreshAsync().ConfigureAwait(false); // клиенты и счётчик — сразу, не через 5 с опроса
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = DescribeError(e));
        }
        finally
        {
            _dispatcher.Post(() => IsBusy = false);
        }
    }

    /// <summary>Ошибки включения по-человечески: порт занят, срок вне диапазона, не удалось слушать (<c>detail</c> супервизора); прочее — <see cref="ErrorText.Describe"/>.</summary>
    private static string DescribeError(Exception error)
    {
        if (error is not RpcException { Details: { ValueKind: JsonValueKind.Object } details } rpc)
        {
            return ErrorText.Describe(error);
        }

        if (rpc.Is(RpcErrorCode.InvalidParams) && details.TryGetProperty("field", out var field) && field.ValueKind == JsonValueKind.String)
        {
            return field.GetString() switch
            {
                "port" => "Не удалось открыть порт — возможно, он занят. Оставьте выбор супервизору или повторите позже.",
                "ttlMinutes" => "Срок доступа — от 1 минуты до недели; «до выключения» — без ограничения.",
                _ => ErrorText.Describe(error),
            };
        }

        return rpc.Is(RpcErrorCode.InternalServerError) && details.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String
            ? "Не удалось запустить сервер доступа: " + detail.GetString()
            : ErrorText.Describe(error);
    }
}
