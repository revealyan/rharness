# rharness

Оболочка над CLI-агентскими харнесами (Claude Code и др.) и отдельный супервизор. Два приложения, канал — JSON-RPC 2.0 по stdio. Стек: .NET 10, UI — Avalonia.

## Сборка

Нужен .NET 10 SDK.

```bash
dotnet build Rharness.slnx
dotnet test Rharness.slnx
```

## Запуск

Супервизор (`rharness-supervisor.exe`) читает JSON-RPC из stdin и пишет ответы в stdout:

```bash
printf '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1"}}\n' \
  | ./src/Rharness.Supervisor/bin/Debug/net10.0/rharness-supervisor.exe
```

Оболочка (`rharness.exe`) — пока окно-заглушка:

```bash
./src/Rharness.Desktop/bin/Debug/net10.0/rharness.exe
```

Проекты — в `src/`, тесты — в `tests/`, границы слоёв — в `CLAUDE.md`.
