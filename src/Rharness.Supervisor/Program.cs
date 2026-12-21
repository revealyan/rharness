using System.Text;
using Rharness.Supervisor;

// Хост child (АДР-002): канал — stdio; одна JSON-строка (UTF-8, \n) на сообщение (АДР-003).
// Читаем и пишем сырые потоки, чтобы не зависеть от кодовой страницы консоли Windows.
using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};

var handler = new HandshakeHandler();
string? line;
while ((line = stdin.ReadLine()) is not null)
{
    if (handler.Handle(line) is { } response)
    {
        stdout.WriteLine(response);
    }
}

return 0;
