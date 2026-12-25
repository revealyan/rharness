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

Установщик и пакеты обновления — `pack/release.ps1` (Velopack, ниже):

```bash
pwsh pack/release.ps1                                           # publish + vpk pack → artifacts/velopack/
pwsh pack/release.ps1 -PackDir artifacts/rharness/win-x64        # после pack.ps1 — без повторной публикации (так делает CI)
```

`vpk` — локальный tool (`dotnet new tool-manifest` → `.config/dotnet-tools.json`, версия совпадает с пакетом `Velopack`);
`release.ps1` сам делает `dotnet tool restore`.

## Установка и обновления

Способ распространения — [Velopack](https://velopack.io) (решение 2026-12-25, `docs/decisions.md`): один инструмент даёт установщик,
деинсталлятор и автообновление из GitHub Releases. Zip (`pack/pack.ps1`) остаётся для ручной установки и как запасной путь.

**Что куда ставится.** `rharness-win-Setup.exe` — one-click установщик без прав администратора: распаковывает приложение в
`%LOCALAPPDATA%\rharness\` (`current\` — файлы, `Update.exe` — обновлятор, корневой `rharness.exe` — стабильная точка запуска для ярлыка),
создаёт ярлык в «Пуске» (рабочий стол — параметр `-Shortcuts Desktop,StartMenuRoot` у `release.ps1`), запись в «Программы и компоненты»,
запускает приложение. Оба exe (`rharness.exe` и `rharness-supervisor.exe`) едут в одном пакете — супервизор обновляется вместе с оболочкой.

**Данные — отдельно.** `%LOCALAPPDATA%\rharness-data\` (харнесы, runtime, метка проверки обновлений) не трогается ни установкой,
ни обновлением, ни удалением: Velopack при обновлении заменяет `current\` целиком, при удалении сносит `%LOCALAPPDATA%\rharness\`.
Удалить начисто — «Удалить программу» в Windows и, по желанию, удалить `rharness-data`.

**Обновления.** При старте (в фоне, не чаще раза в день) и по кнопке «Проверить обновления» (Настройки → «О программе») оболочка
читает `releases.win.json` из релизов GitHub (`revealyan/rharness`, стабильные); если есть новая версия — карточка внизу сайдбара
«Доступна версия X → Обновить»: скачивается дельта (только изменённые файлы; если дельт нет — полный пакет), затем «Обновить и перезапустить»
— Velopack заменяет `current\` и перезапускает приложение. Живые сессии при этом умрут (супервизор — потомок оболочки), поэтому перед
перезапуском показывается вопрос «Продолжить / Позже». Локально обновление можно проверить без GitHub: переменная окружения
`RHARNESS_UPDATE_SOURCE` = каталог релизов (`artifacts/velopack`) или http-адрес ленты.

**SmartScreen.** Подписи кода нет: при первом запуске `rharness-win-Setup.exe` Windows SmartScreen покажет «Windows защитила ваш компьютер»
→ «Подробнее» → «Выполнить в любом случае». То же может появиться для `Update.exe`. Сертификат для подписи — когда будет.

**Без подписи.** Иконка приложения — `src/Rharness.Desktop/Assets/rharness.ico` (тёмный скруглённый квадрат с «r» акцентом, в стиле
значка Perimeter v2): окно (`Icon` в `MainWindow.axaml`), exe (`ApplicationIcon`), `Setup.exe` и ярлык (`--icon` в `release.ps1`).

`.github/workflows/build.yml` — на каждый push в `main` и на каждый pull request (`windows-latest`, .NET 10 SDK):
`dotnet restore` → `dotnet build -c Release` → `dotnet test`. При падении тестов их лог прикрепляется к прогону
артефактом `test-logs`. Секреты не нужны — только штатный `GITHUB_TOKEN`.

Релиз — по тегу `v*` (`.github/workflows/release.yml`); в релизе `rharness-<версия>-win-x64.zip`, `rharness-win-Setup.exe` и пакеты обновления:

```bash
git tag v0.1.0 && git push origin v0.1.0
```

Workflow собирает Release, гоняет те же тесты, запускает `pwsh pack/pack.ps1` (zip) и `pwsh pack/release.ps1 -PackDir … -FetchPrevious`
(Velopack: Setup.exe, полный пакет, дельта от предыдущего релиза GitHub, `RELEASES`, `releases.win.json`, `assets.win.json`) и создаёт
релиз GitHub со всеми этими файлами и заметками, собранными автоматически из слитых PR (`--generate-notes`). Версию в именах скрипты
берут из handshake супервизора (`SupervisorInfo.Version`), поэтому тег ставим вида `v<версия>` — соответствие тега и версии CI не проверяет.
