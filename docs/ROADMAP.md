# ROADMAP — rharness

Статус и план сборок. Решения и открытые развилки — в `decisions.md`, АДР — в `adr/`, реестр фич — `features.md`, разбор референсов — `references.md`. Эталон главного окна — Figma, кадр H «Стекло» (`31:2`).

## Сборка 1 — «поставил → настроил → первый ответ в окне → можно работать»

Цель: человек поставил два exe, открыл оболочку — «ничего не настроено → го в настройки»; в настройках нашёлся аккаунт, доустановился Claude Code, показалось окружение; главная «Стекло»: сайдбар сессий, чат на всю высоту, композер с чипами, колонка карточек; новая сессия → промпт → ответ застримился → инструмент спросил права — ответил кнопкой. Закрыл оболочку — сессии умерли (АДР-002).

Есть: один аккаунт на харнес — тот, что уже в родном конфиге; изолированная установка Claude Code (+ приватный Node); обнаружение окружения; карточки «Изменения» и «Процесс»; терминал — если успеем.
Нет: хранилища и истории, resume, ACP, Codex, редактора env/пресетов, стоимости, браузера (развилка WebView), уведомлений, standalone, установщика (сборка 1 — zip с двумя exe).

| # | задача | сборка | готово, когда |
|---|---|---|---|
| 0 | инициализация: `Rharness.slnx`, проекты по АДР-004 (`Protocol` → `Client` → `Presentation` → `Desktop`; `Supervisor` + `Adapters` + `Adapters.Claude`), `Directory.Build.props` (TWaE, nullable, source-gen JSON), CLAUDE.md проекта, арх-тесты границ; **два приложения**: `rharness-supervisor.exe` и `rharness.exe` | все | `rharness-supervisor` отвечает на `initialize` по stdio |
| 1 | Protocol: `initialize`; `accounts/detect` · `accounts/validate` · `accounts/login`; `harnesses/catalog` · `harnesses/install` · `harnesses/status` (прогресс — уведомлением); `env/detect`; `session/start` · `session/sendMessage` · `session/interrupt` · `session/list`; `approval/request` → `approval/respond`; уведомление `session/event` | Protocol | roundtrip-тесты на фикстурах |
| 2 | Supervisor, хост `child`: NDJSON stdin/stdout, роутер методов, JSON-RPC-ошибки, `initialize`-handshake | Supervisor | echo-клиент проходит handshake |
| 3 | `IHarnessAdapter` + `Capabilities`; ядро нормализованной модели событий (текст · размышление · инструмент · дифф · апрув · usage · ошибка) | Adapters | фикстуры событий → модель, тесты |
| 4 | адаптер Claude native: `claude --input-format stream-json --output-format stream-json --permission-prompt-tool stdio`, `--verbose`; апрувы через control-запросы; interrupt; `--resume` не нужен | Adapters.Claude | тесты на записанных событиях + живая сессия |
| 5 | HarnessManager минимум: `Catalog` (Claude Code, закреплённая версия), `Runtime` (приватный портабельный Node), `Installer` (в `%LOCALAPPDATA%\rharness\harnesses\<имя>\<версия>\`, checksum, прогресс, ошибки сети — сырым текстом), `DISABLE_AUTOUPDATER=1` | Supervisor | чистая машина без claude → «Установить» → установлен и находится |
| 6 | Accounts минимум: `AccountProvider.Claude` — detect (`~/.claude`, `ANTHROPIC_API_KEY`), validate (микрозапрос), login (запуск родного логина в отдельном терминале, ловим «готово»), materialize (env; прокси наследуются). Секреты не храним — только ссылка на родной конфиг | Supervisor | есть логин → «рабочий»; нет → «не залогинен → Войти» |
| 7 | `env/detect`: git · docker · podman · node · npm · python · uv · dotnet · gh · bash · PowerShell — версия, путь, «что даёт» | Supervisor | вкладка Окружение заполняется |
| 8 | Sessions в памяти + `ApprovalBroker` (запрос к оболочке, таймаут); `ProcessRunner` с Job Object, `Lifecycle` (жив / умер / код), `ProcessHealth` (возраст события, хвост stderr) | Supervisor | апрув доходит и возвращается; падение харнеса видно |
| 9 | Client: найти `rharness-supervisor.exe` рядом с оболочкой (или путь из настроек), спавнить как потомка, диспетчер JSON-RPC, типизированный API | Client | тесты на фиктивном супервизоре |
| 10 | Presentation: `FirstRunViewModel` (баннер), `SettingsViewModel` (вкладки Аккаунты · Харнесы · Окружение), `ShellViewModel` (сайдбар «проект › сессии», новая сессия), `SessionViewModel` (транскрипт: текст · размышление · группа шагов · дифф · апрув-карточка; композер с чипами), `CardsViewModel` (Изменения · Процесс) — всё тестируется без UI | Presentation | тесты без UI |
| 11 | Desktop «Стекло»: токены (палитра H), базовые контролы (chip, card, button, pill), экраны «Первый запуск» · «Настройки» · «Главное окно», рендер транскрипта, карточка апрува, композер, анимации появления | Desktop | руками: сценарий сборки 1 целиком |
| 12 | упаковка: zip с `rharness.exe` + `rharness-supervisor.exe`, self-contained win-x64; запуск с машины без .NET | — | оболочка стартует, находит супервизора, открывается «ничего не настроено» |
| 13 | разбор + smoke-тест ресурсов (бюджет АДР-004) | — | разбор написан, бюджет держится |
| 14 | CI: GitHub Actions — сборка и тесты на push/PR, релиз по тегу `v*` | — | workflow зелёный, релиз с zip появляется по тегу |
| 15 | установка и обновление (Velopack, решение 2026-12-25): установщик per-user, ярлыки, деинсталлятор; авто-обновление дельтами из GitHub Releases — проверка при старте и кнопкой, применение с перезапуском; предупреждение при живых сессиях; CI публикует артефакты Velopack | — | `rharness-setup.exe` ставится и снимается, обновление с `v0.1.0` на `v0.1.1` проходит через карточку «Обновить» |

Попутно (не блокирует): перекрасить мокапы A–G и I в «Стекло», чтобы секция «Эталоны» была в одном стиле.

## Сборка 2 — «хранилище, реестр, ещё харнесы, рабочие карточки»

План пишется после разбора сборки 1. Ожидаемое: хранилище транскрипта (развилка 4); терминал, «Файлы», «Контекст»; браузер (развилка WebView); Codex native и generic-адаптер ACP (OpenCode, Qwen Code, Gemini); проба capabilities; редактор пресетов/env и именованные аккаунты с секретами в Credential Manager; политика апрувов (развилка 7); resume и история; несколько сессий параллельно; стоимость; установщик.

## Дальше

Переживание перезапуска (9), единица работы и worktree (8), удалённый доступ (10), мобильный клиент (11).
