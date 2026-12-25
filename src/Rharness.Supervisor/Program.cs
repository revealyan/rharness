using System.Text;
using Rharness.Supervisor.Host;

// Хост child (АДР-002): канал — stdio; одна JSON-строка (UTF-8, \n) на сообщение (АДР-003).
// Читаем и пишем сырые потоки, чтобы не зависеть от кодовой страницы консоли Windows; stderr — только лог.
// Composition root без DI-контейнера: один писатель канала, исходящие вызовы, роутер с реестром методов, хост.
// Конец stdin → код 0 (сессии убьёт Job Object — задача 8, здесь hook после RunAsync); -32001 → код 3.
using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};

// stderr — только лог; UTF-8, чтобы кириллица в логе не зависела от кодовой страницы консоли
using var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};

var writer = new RpcWriter(stdout);
var outbound = new OutboundCalls(writer);
var router = SupervisorMethods.CreateRouter(client =>
    stderr.WriteLine($"rharness-supervisor: initialize от {client?.Name ?? "?"} {client?.Version ?? "?"}"));

var host = new RpcHost(stdin, writer, router, outbound, stderr);
return await host.RunAsync();
