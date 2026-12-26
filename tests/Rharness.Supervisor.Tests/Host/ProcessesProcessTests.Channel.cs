using System.Diagnostics;
using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Читатель канала живого супервизора для ProcessesProcessTests: запрос-ответ по id, уведомления разбираются (события — union, снимки — DTO).</summary>
public sealed partial class ProcessesProcessTests
{
    /// <summary>Читатель канала супервизора: запрос-ответ по id, уведомления разбираются; чтение под семафором — по строке за раз.</summary>
    private sealed class Channel(Process process)
    {
        private readonly SemaphoreSlim _read = new(1, 1);

        private long _nextId = 100;

        private List<ProcessSnapshotNotification> _snapshots = [];

        public IReadOnlyList<ProcessSnapshotNotification> Snapshots => _snapshots;

        public async Task<RpcMessage> CallAsync(string method, string parms)
        {
            var id = Interlocked.Increment(ref _nextId);
            await process.StandardInput.WriteLineAsync($$"""{"jsonrpc":"2.0","id":{{id}},"method":"{{method}}","params":{{parms}}}""");
            var response = await ReadUntilAsync(m => m.Id == id);
            Assert.True(response.Error is null, $"{method}: {response.Error}");
            return response;
        }

        public async Task<SessionEvent> UntilEventAsync(Func<SessionEvent, bool> match) =>
            await ReadUntilAsync(m => m.Method == Methods.SessionEvent && m.Params is { } p && match(p.Deserialize(ProtocolJson.Wire.SessionEvent)!)) is { Params: { } evt }
                ? evt.Deserialize(ProtocolJson.Wire.SessionEvent)!
                : throw new InvalidOperationException("не событие");

        public async Task<ProcessSnapshotNotification> UntilSnapshotAsync()
        {
            var count = _snapshots.Count;
            await ReadUntilAsync(_ => _snapshots.Count > count);
            return _snapshots[^1];
        }

        private async Task<RpcMessage> ReadUntilAsync(Func<RpcMessage, bool> match)
        {
            while (true)
            {
                var message = await NextAsync();
                if (message.Id is null && message.Method is not null)
                {
                    Collect(message);
                }

                if (match(message))
                {
                    return message;
                }
            }
        }

        private void Collect(RpcMessage notification)
        {
            if (notification.Method == Methods.ProcessSnapshot)
            {
                _snapshots.Add(notification.Params!.Value.Deserialize(ProtocolJson.Wire.ProcessSnapshotNotification)!);
            }
        }

        private async Task<RpcMessage> NextAsync()
        {
            await _read.WaitAsync(TestContext.Current.CancellationToken);
            try
            {
                var line = await process.StandardOutput.ReadLineAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken)
                    ?? throw new IOException("супервизор закрыл stdout");
                return RpcFraming.Decode(line)!;
            }
            finally
            {
                _read.Release();
            }
        }
    }
}
