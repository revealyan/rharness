# rharness — инструкции для агента

Оболочка над CLI-агентскими харнесами (Claude Code и др.): человек работает в окне сессии, а всё остальное — «настроить и запустить».

## Начало работы

Прочитай по порядку: `memory/MEMORY.md` (статус и факты машины) → `docs/decisions.md` (журнал решений) → `docs/ROADMAP.md` (план сборок; текущая задача — там). АДР — в `docs/adr/`, блоки супервизора — `docs/blocks.md`, реестр фич — `docs/features.md`.

## Два приложения

| exe | что это | проект |
|---|---|---|
| `rharness-supervisor.exe` | супервизор: ставит харнесы, аккаунты, процессы, сессии | `src/Rharness.Supervisor` |
| `rharness.exe` | оболочка человека на Avalonia | `src/Rharness.Desktop` |

Общаются **только** JSON-RPC 2.0 по stdio (UTF-8, строка на сообщение; АДР-002/003). Режима «внутри одного процесса» нет и не должно быть: оболочка не ссылается на супервизор на уровне сборок — это проверяет арх-тест.

## Слои и границы (АДР-004)

```
Protocol → Client → Presentation → Desktop        (оболочка)
Supervisor → Adapters → Adapters.Claude           (супервизор), всё зависят от Protocol
```

- `Protocol` — wire-контракт канала; не ссылается ни на один проект rharness.
- Avalonia упоминается только в `Desktop`.
- Правила закреплены тестами в `tests/Rharness.ArchTests` (NetArchTest, по одному тесту на правило). Добавил ссылку между проектами — прогони `dotnet test`; красный тест означает нарушенную границу, а не «почини тест».
- C# код — с nullable, предупреждения = ошибки, JSON — только source-gen (отражение выключено на уровне runtime-конфигурации).

## Команды

```bash
dotnet build Rharness.slnx            # собрать всё
dotnet test Rharness.slnx             # все тесты (режим Microsoft.Testing.Platform включён в global.json)
dotnet test --project tests/Rharness.ArchTests/Rharness.ArchTests.csproj   # только арх-тесты

# супервизор: канал stdio, проверка handshake
printf '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}\n' | ./src/Rharness.Supervisor/bin/Debug/net10.0/rharness-supervisor.exe

# оболочка
./src/Rharness.Desktop/bin/Debug/net10.0/rharness.exe
```

Версии пакетов — централизованно в `Directory.Packages.props` (оба флага CPM: на SDK 10.0.3xx одного `ManagePackageVersionsCentrally` мало — NU1015). Общие настройки проектов — `Directory.Build.props`, для тестов — `tests/Directory.Build.props`.

Особенности тестов: xunit v3 работает через Microsoft.Testing.Platform — на SDK 10 это единственный поддерживаемый режим `dotnet test`; проект без единого теста считается ошибкой (код 8 «Zero tests ran»), поэтому в каждом тест-проекте есть хотя бы заглушка.

## Правила

- Комментарии, документация, сообщения коммитов — **по-русски**; файлы — **UTF-8 без BOM**.
- **Ничего сверх** `docs/features.md`: экран существует, только если он про сессию или про возможность её запустить («один центр»). Неясно — не добавляй, спроси владельца.
- Мелкие коммиты, каждый собирается. Никаких тихих решений: развилку, которую решил сам, опиши в отчёте.
- Процесс: план → ок владельца → код → разбор. Не смотреть на codecode / perimeter при проектировании.
- Бюджет ресурсов (АДР-004), проверяется smoke-тестом: десктоп ≤150 МБ и 0% CPU в простое, супервизор ≤50 МБ.
