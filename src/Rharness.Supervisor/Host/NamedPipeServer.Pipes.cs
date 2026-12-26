using System.IO.Pipes;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Пара слушающих пайпов одного адреса standalone (R0.5b): <see cref="Inbound"/> — <c>.in</c>, клиент → супервизор
/// (<see cref="PipeDirection.In"/> у сервера), <see cref="Outbound"/> — <c>.out</c>, супервизор → клиент
/// (<see cref="PipeDirection.Out"/>). По одному экземпляру на имя и только текущему пользователю. Занимается
/// <see cref="NamedPipeServer.Listen"/> до всего остального (Program — до базы): второй экземпляр с тем же именем
/// получает занятые имена и выходит с кодом 0, не тронув базу. После отключения клиента пара выбрасывается — следующий
/// клиент получает новые трубы.
/// </summary>
public sealed partial class NamedPipeServer
{
    /// <summary>Пара пайпов, уже слушающих своего клиента.</summary>
    public sealed class Pipes(string baseName, NamedPipeServerStream inbound, NamedPipeServerStream outbound) : IDisposable
    {
        /// <summary>Базовое имя адреса (<c>rharness-supervisor-&lt;SID&gt;</c> или <c>--pipe</c>).</summary>
        public string BaseName { get; } = baseName;

        /// <summary><c>.in</c>: читаем кадры клиента.</summary>
        public NamedPipeServerStream Inbound { get; } = inbound;

        /// <summary><c>.out</c>: пишем кадры клиенту.</summary>
        public NamedPipeServerStream Outbound { get; } = outbound;

        public void Dispose()
        {
            try
            {
                Inbound.Dispose();
            }
            finally
            {
                Outbound.Dispose();
            }
        }
    }

    /// <summary>
    /// Слушает оба пайпа адреса <paramref name="baseName"/>. Имя занято другим процессом (все экземпляры заняты или доступ
    /// запрещён) — <see cref="UnauthorizedAccessException"/> или <see cref="IOException"/>, это <see cref="IsAlreadyRunning"/>.
    /// </summary>
    public static Pipes Listen(string baseName)
    {
        var inbound = Create(SupervisorPipeName.Inbound(baseName), PipeDirection.In);
        try
        {
            return new Pipes(baseName, inbound, Create(SupervisorPipeName.Outbound(baseName), PipeDirection.Out));
        }
        catch
        {
            inbound.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Буферы пайпа (в обе стороны). Обязательный явный размер: с размером по умолчанию (0) на этой машине (Win 11 26300)
    /// запись в серверный пайп не завершается, пока клиент не прочтёт данные — исходящего буфера как будто нет;
    /// при закрытии дескриптора непрочитанное терялось. С 64 КБ запись завершается сразу, кадр переживает закрытие
    /// (репро 2026-12-26, R0.5b). Клиент, переставший читать, блокирует писателя после 64 КБ — как stdout потомка.
    /// </summary>
    public const int PipeBufferBytes = 64 * 1024;

    private static NamedPipeServerStream Create(string name, PipeDirection direction) =>
        new(name, direction, maxNumberOfServerInstances: 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, PipeBufferBytes, PipeBufferBytes);
}
