using System.IO;
using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// <see cref="SwitchableTextWriter"/> (R0.5b): кадры идут текущей цели, без цели — отбрасываются, обрыв трубы — в лог, не наружу
/// (и в асинхронной записи); через <see cref="RpcWriter"/> — без перемешивания.
/// </summary>
public class SwitchableTextWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class BrokenWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteAsync(ReadOnlyMemory<char> value, CancellationToken ct = default) =>
            Task.FromException(new IOException("труба оборвана"));

        public override Task FlushAsync() => Task.CompletedTask;
    }

    [Fact]
    public async Task КадрыИдутТекущейЦели_ПереключениеНаЛету()
    {
        var first = new StringWriter();
        var second = new StringWriter();
        var output = new SwitchableTextWriter { Target = first };
        var writer = new RpcWriter(output);

        await writer.WriteAsync(RpcMessage.Request(1, Methods.SessionList, RpcMessage.EmptyObject), Ct);
        output.Target = second;
        await writer.WriteAsync(RpcMessage.Request(2, Methods.SessionList, RpcMessage.EmptyObject), Ct);

        Assert.Equal(1, RpcFraming.DecodeAll(first.ToString()).Single().Id);
        Assert.Equal(2, RpcFraming.DecodeAll(second.ToString()).Single().Id);
    }

    [Fact]
    public async Task БезЦели_КадрОтбрасывается_БезИсключения()
    {
        var output = new SwitchableTextWriter();
        await output.WriteAsync("{\"x\":1}\n".AsMemory(), Ct);
        await output.FlushAsync();
        output.Write("синхронно тоже");
        Assert.Null(output.Target);
    }

    [Fact]
    public async Task ОбрывТрубы_ВЛог_НеНаружу()
    {
        var log = new StringWriter();
        var output = new SwitchableTextWriter(log) { Target = new BrokenWriter() };
        var writer = new RpcWriter(output);

        await writer.WriteAsync(RpcMessage.Request(1, Methods.SessionList, RpcMessage.EmptyObject), Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct); // не бросает и не висит
        Assert.Contains("канал закрыт", log.ToString());
    }
}
