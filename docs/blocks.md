# Блоки супервизора и зеркало в UI

Минимум = повторение консольного `cd proj && claude`: харнес запускается **под своим аккаунтом**. Два механизма: аккаунты и процессы. Всё ниже — блоки супервизора; справа — что в UI их отражает.

## Термины

- **Аккаунт** — именованный набор учётных данных одного харнеса (ключ / токен / endpoint / провайдер). Не ours — мы не храним «логин в Claude», мы храним то, чем харнес запускается.
- **Материализация** — превратить аккаунт в то, что получает процесс: env-переменные (+ при необходимости отдельный каталог конфига харнеса). Каждый харнес это делает по-своему.
- **Спека запуска** — всё, что нужно для `spawn`: exe + аргументы машинного режима + env (база + аккаунт + пресет) + cwd.

## Что делает консоль — и что делаем мы

| консоль | у нас |
|---|---|
| `claude` читает `~/.claude/` (токен от `claude login` или `ANTHROPIC_API_KEY`), env прокси, settings.json | то же самое — но **какой** аккаунт/каталог/env использовать, выбираем мы, а не глобальное состояние машины |
| терминал держит процесс | Processes держит дерево процессов харнеса |
| человек читает экран и жмёт y | адаптер читает stream-json, UI показывает кнопки |

## Супервизор — блоки

### 1. Accounts — менеджмент аккаунтов поверх харнесов

| блок | что делает |
|---|---|
| `AccountStore` | метаданные аккаунтов (id, харнес, имя, тип); секреты — в Credential Manager / DPAPI, в UI не приходят никогда |
| `AccountProvider<Харнес>` | по одному на харнес: **detect** (что у харнеса уже есть в его родном конфиге — переиспользуем), **validate** (whoami / микрозапрос), **login** (запуск родного логина), **materialize** (env + каталог конфига) |
| `AccountStatus` | кэш состояния: работает / протух / неизвестно; обновляется validate |

Как материализуют разные харнесы (почему provider — на каждый):

| харнес | где у него аккаунт | наша материализация |
|---|---|---|
| Claude Code | `~/.claude/.credentials.json` (OAuth) или `ANTHROPIC_API_KEY`; прокси — `ANTHROPIC_BASE_URL` + `ANTHROPIC_AUTH_TOKEN` | env; для отдельных аккаунтов — `CLAUDE_CONFIG_DIR` на наш каталог |
| Codex (R0.11a) | `~/.codex/auth.json` (ChatGPT / ключ), `config.toml` (профили; `cli_auth_credentials_store` — файл или keyring) | apiKey-аккаунт: `CODEX_HOME = accounts\<id>\codex\` — наш каталог с `config.toml` (`cli_auth_credentials_store = "file"`, без проверки обновлений, базовая политика; для `zai` — `model_provider = "zai"` и `[model_providers.zai]` с Responses-эндпоинтом `https://api.z.ai/api/v1`, `env_key = "ZAI_API_KEY"`, каталог `models.json` GLM, модель по умолчанию `glm-5.4`) и `auth.json` (`OPENAI_API_KEY`); ключ — env: `openai` → `OPENAI_API_KEY`, `zai` → `ZAI_API_KEY`. native — пока не детектится (только убрать чужие переменные); `anthropic` → `NOT_SUPPORTED codex:anthropic` (авторутинг — развилка). Материализация идёт по харнесу **сессии**, не по полю аккаунта (ответ 9) |

Матрица «харнес × провайдер» (`HarnessProviders`): Claude Code — anthropic · zai · openai; Codex — openai · zai. Пара вне матрицы — `NOT_SUPPORTED {feature: "<harness>:<provider>"}` в `session/start`, `accounts/models` и `accounts/validate`.
| Gemini CLI | OAuth в `~/.gemini/` или `GEMINI_API_KEY` | env; `GEMINI_CLI_HOME`-подобное — уточнить |
| OpenCode / Qwen (ACP) | свои конфиги провайдеров | env + их каталог конфига |

### 2. Harnesses — HarnessManager (ставим сами, изолированно; АДР-005)

| блок | что делает |
|---|---|
| `Catalog` | наш список поддерживаемых харнесов с закреплённой версией и рецептом установки (Claude Code `@anthropic-ai/claude-code@2.1.354`, Codex `@openai/codex@0.180.0` — R0.11a, АДР-007; дальше Gemini CLI, OpenCode, Qwen Code…) |
| `Runtime` | приватный портабельный Node в нашем каталоге — для npm-харнесов; нативные — бинарник; системный Node не нужен |
| `Installer` | ставит в `%LOCALAPPDATA%\rharness-data\harnesses\<имя>\<версия>\` (каталог данных — `%LOCALAPPDATA%\rharness-data`, отдельно от каталога программы `%LOCALAPPDATA%\rharness`, который занимает и сносит Velopack); checksums; прокси/зеркала для загрузок; в PATH не пишем. Ребёнок npm получает закрытый stdin — иначе наследует канал JSON-RPC (найдено живьём, R0.11a) |
| `Versions` | несколько версий рядом, указатель `current`, откат переключением; `DISABLE_AUTOUPDATER=1` в спеке запуска |
| `Capabilities` | что умеет эта версия в машинном режиме — проба при первом запуске версии |

### 3. Processes — менеджмент процессов харнесов

| блок | что делает |
|---|---|
| `RunSpecBuilder` | из (харнес, аккаунт, пресет, проект) → спека: exe, аргументы машинного режима, env, cwd. Флаги до машинного режима — только Claude (`--setting-sources project`, `--mcp-config`, `--add-dir`); для Codex — одни аргументы запуска (`bin/codex.js app-server`), его MCP и навыки — в config.toml позже. Адаптер — по харнесу каталога (`Func<HarnessDefinition, IHarnessAdapter>`: ClaudeAdapter / CodexAdapter) |
| `ProcessRunner` | spawn, **Job Object** (убить харнес = убить его детей — bash-команды и т.п.), прокачка stdin/stdout протокола, stderr → хвост лога |
| `Lifecycle` | handshake-таймаут, жив/умер, код выхода, причина; kill-tree при закрытии; политика перезапуска |
| `ProcessHealth` | возраст последнего события, «молчит N мин», хвост stderr для диагностики |
| `Processes/` (R0.6) | `SystemProcessTable` (ToolHelp: pid, родитель, имя exe) и `SystemPortTable` (IpHelper: слушающие TCP/UDP по владельцу) за интерфейсами `IProcessTable`/`IPortTable`; `ProcessTree` строит дерево потомков харнеса со сверкой startTime; `CpuWindow` считает прирост CPU за 10 с; `ProcessSampler` собирает `ProcessInfo[]` + `PortInfo[]`; подписка `process/watch` — цикл в `SessionManager.Watch`, без подписок таймеров нет |

### 4. Sessions — над процессами

| блок | что делает |
|---|---|
| `SessionManager` | сессия = процесс + поток событий + ожидающий апрув; старт / сообщение / прервать / закрыть; лимит параллельных |
| `ApprovalBroker` | запрос прав от адаптера → запрос в UI → ответ обратно; таймаут |
| `ISessionTitler` → `SessionTitler` + `TitleClient` (R0.5c) | фоновые микрозапросы маленькой модели провайдера аккаунта (Anthropic-совместимый `POST {base}/v1/messages`): имя сессии после первого `turnEnd` (и после третьей реплики, если имя ещё из промпта; ≤ 2 попыток) и саммари для переноса; аккаунт → адрес/ключ (именованный магазин + секреты, native-ключ из env; OAuth — ключа нет, молча); модель — haiku / `glm-4.5-air`; список моделей — кэш 10 мин; любая неудача — молча |
| Перенос (R0.5c, `session/handoff`) | `SessionManager.Handoff`: живая свободная — промпт-саммари харнесу, ждём `turnEnd` (сигнал `ManagedSession.TurnEnded`, до 2 мин), текст хода — саммари; закрытая / умершая / не ответившая — микрозапрос по выжимке переписки (`SessionTranscript`: «Человек: … / Ассистент: …») из базы; → новая сессия в том же проекте с `parentId` и именем «→ старое», старая закрывается |

### 5. Channel — хост `child` и `standalone` (АДР-002/003)
JSON-RPC 2.0, одна строка на кадр; метод `accounts/*`, `harnesses/*`, `env/*`, `session/*`, `process/*`, `files/*`, `git/*`, `mcp/*`, `skills/*`, `supervisor/*`, `storage/*`, `approval/*` (имена — по `docs/protocol.md`).

| блок | что делает |
|---|---|
| `RpcHost` (Host) | цикл канала: чтение кадров → роутер методов → писатель; запрос `approval/request`; EOF / `supervisor/shutdown` → убийство сессий, код 0 |
| `MethodRouter` (Host) | `Register<Params, Result>` по имени метода; ошибка метода — в JSON-RPC error, не в процесс; на каждого клиента standalone — новый роутер (рукопожатие своё) |
| stdio-хост (`child`) | stdin/stdout потомка, запущенного оболочкой; stderr — только лог; EOF на stdin = shutdown |
| `NamedPipeServer` (standalone, R0.5b) | пара однонаправленных пайпов `rharness-supervisor-<SID>.in/.out` (`SupervisorPipeName` в Protocol; `--pipe` / `RHARNESS_PIPE`), по одному клиенту за раз, отключение — не событие; `--idle-timeout` (30 мин без клиентов и живых сессий) → код 0; имя занято → код 0, «уже работает» |
| `SupervisorMethods` (Host) | регистрация всех методов: `Accounts`, `Harnesses`, `Sessions` (start/sendMessage/interrupt/close/list/history/rename/**handoff** R0.5c), `Tasks`, `Processes`, `Files`, `Git`, `Mcp`, `Skills`, `Supervisor`, `Storage`, `Remote` |
| `RemoteServer` (Remote, R0.10a) | телефон по LAN: HTTP-страница + WebSocket, ограниченный роутер, ответвление уведомлений через `RemoteTap` |

## Зеркало в UI

| блок супервизора | экран / элемент оболочки |
|---|---|
| `Harnesses.Discovery` | мастер, шаг 1: таблица харнесов «найден / версия» |
| `AccountProvider.detect` + `AccountStatus` | та же таблица: колонка **аккаунт**: «✓ Claude — рабочий» / «⚠ не залогинен» / «— нет» |
| `AccountProvider.login` | «Добавить аккаунт»: открыть терминал с родной командой логина → «готово» → detect снова |
| `AccountProvider.validate` | кнопка «Проверить» → статус |
| `AccountStore` | **не отражается**: UI знает только id/имя/статус, секреты не пересекают канал |
| `AccountProvider.materialize` | не видно напрямую; в «Новая сессия» — выбор **аккаунта** для харнеса (по умолчанию — последний) |
| `RunSpecBuilder` | «Новая сессия»: проект + харнес + аккаунт + модель → всё это и есть спека |
| `ProcessRunner` / `Lifecycle` | в Сессии: «процесс работает», при падении — «умер, код N» + хвост stderr + «перезапустить»; при закрытии окна — «2 процесса живы → умереть / standalone» |
| `ProcessHealth` | «молчит 10 мин» в списке сессий |
| `Processes/` | панель «Процессы и порты»: дерево харнеса (pid · имя · память · CPU за 10 с), слушающие порты, обновляется по `process/watch` (R0.6) |
| `SessionManager` | сайдбар: список сессий со статусами |
| `ApprovalBroker` | баннер апрува + тост |

## Минимальные версии (повторение консоли как есть)

| механизм | v0 — минимум | v1 |
|---|---|---|
| Accounts | **detect + validate + login-запуск**; один аккаунт на харнес — тот, что уже есть в родном конфиге; env наследуется | именованные аккаунты, материализация через env / отдельный каталог конфига, переключение в один клик, секреты в Credential Manager |
| Processes | спека из (harness, проект), spawn, kill-tree, код выхода | пресеты в спеке, лимиты, restart-политика, health |
