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

## Упаковка

```bash
pwsh pack/pack.ps1               # ReadyToRun включён; -NoReadyToRun — выключить (быстрее publish, медленнее старт)
```

Нужен PowerShell 7 (`pwsh`): скрипт в UTF-8 без BOM, а Windows PowerShell 5.1 читает такой файл в ANSI и ломает кириллицу.
Скрипт делает `dotnet publish` обоих приложений (`-c Release -r win-x64 --self-contained`, .NET на машине не нужен) в один
каталог `artifacts/rharness/win-x64/` — общие файлы двух публикаций (рантайм, `Rharness.Protocol.dll`) одинаковы, дублирования
нет — и собирает `artifacts/rharness-<версия>-win-x64.zip` (версия — из handshake супервизора, `SupervisorInfo.Version`) с
`README.txt` внутри. На тёплом кэше ~20 с, zip ~53 МБ; в zip одна папка — распаковывать целиком, оба exe и библиотеки лежат рядом.

Для разработки отдельная публикация не нужна: после `dotnet build` `rharness-supervisor.exe` уже лежит рядом с
`rharness.exe` в `src/Rharness.Desktop/bin/Debug/net10.0/` (MSBuild-шаг в `Rharness.Desktop.csproj`; ссылка на сборку
супервизора при этом не появляется — границу держит арх-тест).

## CI и релизы

`.github/workflows/build.yml` — на каждый push в `main` и на каждый pull request (`windows-latest`, .NET 10 SDK):
`dotnet restore` → `dotnet build -c Release` → `dotnet test`. При падении тестов их лог прикрепляется к прогону
артефактом `test-logs`. Секреты не нужны — только штатный `GITHUB_TOKEN`.

Релиз — по тегу `v*` (`.github/workflows/release.yml`):

```bash
git tag v0.1.0 && git push origin v0.1.0
```

Workflow собирает Release, гоняет те же тесты, запускает `pwsh pack/pack.ps1` и создаёт релиз GitHub с
`rharness-<версия>-win-x64.zip` и заметками, собранными автоматически из слитых PR (`--generate-notes`). Версию в имени zip
скрипт берёт из handshake супервизора (`SupervisorInfo.Version`), поэтому тег ставим вида `v<версия>` — соответствие
тега и версии CI не проверяет.
