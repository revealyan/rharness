# Протокол канала «оболочка ↔ супервизор»

Спецификация задач 1–2 сборки 1 (`ROADMAP.md`): что летает по каналу A. Решения — АДР-002/003, блоки — `blocks.md`. Пометка `? решение дочери:` — выбор проектировщика, владелец вправе перевернуть. Доменные термины при первом употреблении — в скобках.

## 1. Рамка

- Транспорт — один из двух (АДР-002), задаёт супервизор аргументом `--standalone`; оболочка узнаёт режим из `supervisor/status` (`mode`, раздел 13) и по своей настройке (`SupervisorMode`: standalone по умолчанию, откат на child при ошибке пайпов):
  - **`child`** — stdin/stdout супервизора, которого запустила оболочка (без аргументов). **stderr — только лог**, никогда не протокол. EOF на stdin → супервизор убивает все сессии (Job Object) и выходит с кодом 0.
  - **`standalone`** (R0.5b) — супервизор запущен сам (`rharness-supervisor --standalone`) и слушает **пару однонаправленных именованных пайпов Windows**: базовое имя `rharness-supervisor-<SID>` (один на пользователя; `<SID>` — идентификатор пользователя Windows), суффиксы `.in` (оболочка → супервизор) и `.out` (супервизор → оболочка). Кадрирование то же — строка JSON на кадр. Оболочка открывает `.in`, затем `.out` (супервизор ждёт пару 5 с, иначе сброс и слушает заново); по одному клиенту за раз — второй ждёт в Connect. Второй экземпляр супервизора с тем же именем видит занятые имена и выходит с кодом 0, не тронув базу («уже работает»). Отключение оболочки — не событие для процесса: сессии живут, следующий клиент переподключается (рукопожатие у каждого своё, `initialize` заново). Пара однонаправленных пайпов вместо одного дуплексного — решение R0.5b (docs/decisions.md): на Win 11 26300 запись в дуплексный пайп не завершалась, пока висит асинхронное чтение того же пайпа; буферы заданы явно (64 КБ) — с размером по умолчанию запись серверного конца не завершалась, пока клиент не прочтёт.
  - **`--pipe <имя>`** супервизора и переменная окружения **`RHARNESS_PIPE`** (действует на обе стороны) — другое базовое имя пайпа: живые проверки и тесты не цепляются к работающему супервизору владельца; негодное значение — ошибка запуска, не тихой откат на пользовательский пайп.
  - **`--idle-timeout <мин>`** (standalone; по умолчанию 30) — сколько жить без подключённого клиента и без живых сессий, затем корректный выход с кодом 0.
- Кадрирование: **одна JSON-строка (UTF-8 без BOM, конец `\n`) — одно сообщение**. Переводы строк внутри строк JSON экранируются (`\n`); сырых `\n` внутри сообщения нет. Пустые строки игнорируются.
- JSON-RPC 2.0: каждый объект несёт `"jsonrpc":"2.0"`. Четыре вида объекта: запрос (`id` + `method` + `params`), уведомление (`method` + `params`, без `id`), результат (`id` + `result`), ошибка (`id` + `error`).
- Роли. **Оболочка — инициатор** методов `accounts/*`, `harnesses/*`, `env/*`, `session/*`, `process/*`, `ports/*`, `approval/respond`, `files/*`, `git/*`, `mcp/*`, `skills/*`, `supervisor/*`, `storage/*`, `remote/*`. **Супервизор — инициатор** запросов `approval/request` и всех уведомлений (`session/event`, `session/tasksChanged`, `session/userMessageReturned`, `session/renamed`, `process/snapshot`, `harnesses/installProgress`, `accounts/loginFinished`, `files/changed`, `accounts/usageChanged`). Диспетчер входящих запросов есть у обеих сторон.
- `id` — целое число, уникальное среди незакрытых запросов отправителя; счётчики сторон независимы, ответ сопоставляется только со своими исходящими запросами. `? решение дочери: числа, не строки — проще логировать и сравнивать`
- **Batch запрещён**: массив вместо объекта → `-32600`. **Порядок ответов не гарантировен** — долгий `harnesses/install` не блокирует `session/sendMessage`. Единственная гарантия порядка — уведомления `session/event` одной сессии идут по возрастанию `seq` без пропусков (пропуск = потеря транспортом, оболочка переподключается).
- Время — строки ISO-8601 UTC (`2026-12-21T14:00:00.123Z`); длительности — целые мс; размеры — целые байты.
- `sessionId`, `approvalId`, `accountId`, `loginId` — непрозрачные строки; оболочка их не разбирает.
- Регистр имён методов и полей — camelCase, как сериализует `JsonSerializerDefaults.Web`.
- Неизвестный метод: запрос → `-32601`, уведомление → молча игнорируется. Неизвестные поля объектa получатель игнорирует (так добавляются минорные расширения).
- Конец работы супервизора убивает все его сессии (Job Object) и гасит сервер remote control (раздел 15) — подключения телефона закрываются: в `child` — EOF на stdin (код 0), в `standalone` — `supervisor/shutdown` (раздел 13; с ответом до выхода) или таймаут простоя.

## 2. Handshake `initialize`

Первое сообщение оболочки — запрос `initialize`. Пока ответ не получен, супервизор отвечает на всё остальное `-32000 NOT_INITIALIZED`.

```json
{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1","clientInfo":{"name":"rharness","version":"0.1.0"}}}
{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive"]}}
```

| поле | значение |
|---|---|
| `protocolVersion` | строка `"1"`. Несовпадение → ошибка `-32001 PROTOCOL_VERSION_MISMATCH`, `data: {"supported":["1"]}`; после ответа супервизор закрывает канал (exit 3) |
| `supervisorVersion` | семвер `rharness-supervisor` |
| `encoding` | пока только `"json"` (АДР-003) |
| `capabilities` | возможности **супервизора** (уровень протокола): `harnesses.install` · `accounts.login` · `env.detect` · `approval.interactive` (будет присылать `approval/request`) · `accounts.apiKey` (R0.8a: `accounts/create|update|delete|models`) · `defaults` (R0.8a: `defaults/get|set`) · `supervisor.lifecycle` (R0.8c: `supervisor/status|shutdown|restart|logs/tail`) · `storage.admin` (R0.8c: `storage/stats|prune|export|vacuum|clear`) · `accounts.usage` (R0.8c: `accounts/usage` + уведомление `accounts/usageChanged`) · `remote.control` (R0.10a: `remote/status|enable|disable|revoke`, раздел 15) · `session.handoff` (R0.5c: `session/handoff` + уведомление `session/renamed`). Возможности **харнеса** — не здесь: в `harnesses/status` и в результате `session/start` |
| `clientInfo` | имя и версия оболочки, только для лога |
| `supervisorName` | R0.3: имя машины, на которой работает супервизор — таб «Машины» в сайдбаре (features 2.1); null — «Этот компьютер» (до удалённых супервизоров, R0.10) |

Повторный `initialize` на открытом канале допустим, ответ тот же (идемпотентен). `? решение дочери: повторный initialize идемпотентен — проще для переподключения в standalone`

## 3. Методы сборки 1

Общее: `params` — объект (может быть `{}`); `result` — объект (`{}`, если возвращать нечего); ошибки — раздел 6. Имена — как в задаче 1 ROADMAP; упоминания `sessions/*`, `harness/*` в `blocks.md` и АДР-003 — те же ресурсы.

### accounts/* — аккаунты (учётные данные, которыми запускается харнес)

Два вида аккаунтов (features 4.1–4.13, R0.8a): **native** — то, что нашёл detect в родном конфиге харнеса (`~/.claude`, env), живёт в кэше супервизора; **apiKey** — именованный аккаунт с нашим ключом провайдера (Anthropic · Z.ai · OpenAI), живёт в `accounts.json` каталога данных, ключ — в секретах (DPAPI). `accounts/list` отдаёт оба вида.

| метод | params | result | ошибки |
|---|---|---|---|
| `accounts/detect` | `{harness}` | `{accounts: AccountInfo[]}` — читает родной конфиг и env **сейчас**; пусто = «не залогинен → Войти» | `HARNESS_UNKNOWN` |
| `accounts/list` | `{}` | `{accounts: AccountInfo[]}` — native (кэш; пусто, пока не вызван detect) + apiKey (accounts.json) | — |
| `accounts/validate` | `{accountId}` | `{status, detail?, checkedAt}` — native: микрозапрос установленным харнесом / env-ключом; apiKey: `GET {base}/v1/models?limit=1` провайдеру — 200 `valid`, 401/403 `invalid`, иначе и сеть `error`; итог — в кэш / метаданные | `ACCOUNT_NOT_FOUND`, `HARNESS_NOT_INSTALLED` (native) |
| `accounts/login` | `{harness}` | `{loginId}` — сразу; родной логин открывается в отдельном терминале. Окончание — уведомлением | `HARNESS_UNKNOWN`, `HARNESS_NOT_INSTALLED`, `SUPERVISOR_BUSY` |
| `accounts/create` | `{name, harness, kind, provider?, apiKey?, baseUrl?}` | `{account: AccountInfo}` — `kind: "apiKey"` требует `provider` и `apiKey`; `kind: "native"` — родной конфиг харнеса под именем, без провайдера и ключа | `INVALID_PARAMS` (`name`, `provider`, `apiKey`, `baseUrl`), `HARNESS_UNKNOWN` |
| `accounts/update` | `{accountId, name?, baseUrl?, apiKey?}` | `{account: AccountInfo}` — null — не менять; `baseUrl: ""` — стандартный для провайдера; `apiKey` — заменить ключ. Смена ключа или адреса сбрасывает кэш моделей | `ACCOUNT_NOT_FOUND`, `INVALID_PARAMS` |
| `accounts/delete` | `{accountId}` | `{}` — метаданные, секрет, каталог конфига харнеса, кэш моделей; база харнесов, указывавшая на аккаунт, сбрасывается | `ACCOUNT_NOT_FOUND` |
| `accounts/models` | `{accountId, refresh?}` | `{accountId, models: [{id, displayName?}], fetchedAt, fromCache}` — `GET {base}/v1/models` (OpenAI: `{base}/models`) тем же способом, каким харнес станет звать API; отсортирован по id; кэш 10 минут, `refresh` — мимо. Успешный список помечает apiKey-аккаунт `valid`, 401/403 — `invalid` | `ACCOUNT_NOT_FOUND`, `ACCOUNT_INVALID` (401/403), `INTERNAL_ERROR` (сеть, другой код), `NOT_SUPPORTED` (native OAuth — ключа у супервизора нет) |
| `accounts/usage` | `{accountId, refresh?}` | `{accountId, fiveHour?: UsageWindow, weekly?: UsageWindow, source: "zai"|"oauth"|"none", fetchedAt?, error?}` — лимиты плана (R0.8c, раздел 13): Z.ai по ключу аккаунта, Claude-подписка по OAuth-токену родного конфига; кэш 5 минут, `refresh` — мимо; неудача — `error`, не ошибка канала | `ACCOUNT_NOT_FOUND`, `INVALID_PARAMS` (`accountId`) |

`AccountInfo`: `{id, harness, name, kind: "native"|"apiKey", status: "unknown"|"valid"|"invalid"|"error", detail?, source?, provider?, baseUrl?, hasKey?, createdAt?, lastValidatedAt?, lastError?}`. Для `native`: `source: "config"` (OAuth из ~/.claude) | `"env"` (ключ из переменной окружения) — поля apiKey-аккаунта отсутствуют. Для `apiKey`: `provider: "anthropic"|"zai"|"openai"`, `baseUrl` — только если переопределён (иначе стандартный провайдера), `hasKey: true` — секрет на месте (без чтения). Секреты канал не пересекают никогда: только в `params` create / update, в ответах — никогда. `status: "error"` — проверить не удалось (сеть, 5xx), ключ не виноват.

Стандартные адреса провайдеров и материализация (как харнес `claude` получает apiKey-аккаунт):

| provider | base URL по умолчанию | переменные запуска |
|---|---|---|
| `anthropic` | `https://api.anthropic.com` (переменная `ANTHROPIC_BASE_URL` снимается) | `ANTHROPIC_API_KEY=<ключ>`, `ANTHROPIC_AUTH_TOKEN` снят |
| `zai` | `https://api.z.ai/api/anthropic` | `ANTHROPIC_AUTH_TOKEN=<ключ>` (Bearer — так Z.ai документирован для Claude Code), `ANTHROPIC_BASE_URL`, `ANTHROPIC_API_KEY` снят |
| `openai` | `https://api.openai.com/v1` | `ANTHROPIC_AUTH_TOKEN=<ключ>` (Bearer), `ANTHROPIC_BASE_URL`, `ANTHROPIC_API_KEY` снят |

Свой `baseUrl` подставляется в `ANTHROPIC_BASE_URL`; для apiKey-аккаунта задаётся `CLAUDE_CONFIG_DIR` — пустой каталог `accounts\<id>\` в каталоге данных, чтобы родной `~/.claude` не подмешивался. Проверка и список моделей идут с той же схемой авторизации, что и запуск (`x-api-key` для anthropic, Bearer для zai/openai). ? решение дочки: схема авторизации при проверке = схема запуска — иначе «рабочий» не гарантировал бы запуск.

R0.11a — аккаунт `harness: "codex"` (АДР-007): материализация **по харнесу сессии** (один аккаунт кормит несколько харнесов): `CODEX_HOME = accounts\<id>\codex\` с `config.toml` (`cli_auth_credentials_store = "file"`, без проверки обновлений, базовая политика; для `zai` — `model_provider = "zai"` с `model_providers.zai`: `base_url https://api.z.ai/api/v1` (Responses-протокол), `env_key = "ZAI_API_KEY"`, каталог `models.json` GLM, модель по умолчанию `glm-5.4`) и ключ env-переменной: `openai` → `OPENAI_API_KEY` (+ `auth.json`), `zai` → `ZAI_API_KEY`. Матрица «харнес × провайдер»: `codex` + `anthropic` → `NOT_SUPPORTED {feature: "codex:anthropic"}` (авторутинг — развилка, `docs/references-2/autorouting.md`); `accounts/models` для codex — тот же список провайдера (id моделей Z.ai одинаковы для обоих протоколов). `accounts/create|defaults|validate|models` принимают любой харнес каталога; `detect`/`login`/native-проверка — только харнес с родным провайдером аккаунтов (пока Claude Code), иначе `NOT_SUPPORTED {feature: "accounts:<harness>"}`.

Уведомление `accounts/loginFinished`: `{"loginId","harness","outcome":"loggedIn"|"cancelled"|"failed","accountId?","detail?"}`. Уведомление `accounts/usageChanged` (R0.8c): `{"accountId","usage": AccountsUsageResult}` — фоновый опрос лимитов, раздел 13.

### defaults/* — база харнеса (features 4.6)

Аккаунт и модель, которые `session/start` берёт, когда поля не заданы. Хранение — `defaults.json` в каталоге данных.

| метод | params | result | ошибки |
|---|---|---|---|
| `defaults/get` | `{harness}` | `{harness, accountId?, model?}` — базы нет: оба null | `HARNESS_UNKNOWN` |
| `defaults/set` | `{harness, accountId?, model?}` | `{harness, accountId?, model?}` — null — сбросить поле, оба null — убрать запись; `accountId` должен быть в `accounts/list` | `ACCOUNT_NOT_FOUND`, `HARNESS_UNKNOWN` |

Удаление аккаунта (`accounts/delete`) сбрасывает базу харнесов, указывавших на него. В R0.8a база — аккаунт и модель; эффорт, режим и автокомпакт (4.6) — с полями в `session/start`.

### harnesses/* — каталог и установка

| метод | params | result | ошибки |
|---|---|---|---|
| `harnesses/catalog` | `{}` | `{harnesses: [{name, title, version, sizeBytes?}]}` — статичный каталог с закреплённой версией: `claude` и `codex` (R0.11a, `@openai/codex@0.180.0`) | — |
| `harnesses/install` | `{harness}` | `{harness: HarnessStatus}` — **долгий запрос**: результат по окончании установки, прогресс — уведомлениями | `HARNESS_UNKNOWN`, `SUPERVISOR_BUSY`, `HARNESS_INSTALL_FAILED` |
| `harnesses/status` | `{}` | `{harnesses: HarnessStatus[]}` | — |

`HarnessStatus`: `{name, state: "notInstalled"|"installed"|"installedOutdated", installedVersion?, path?, capabilities: string[]}`.
Уведомление `harnesses/installProgress`: `{"harness","phase":"download"|"verify"|"unpack"|"runtime","receivedBytes?","totalBytes?","message?"}` — `message` сырым текстом (сеть, зеркало, checksum).

### env/detect — окружение

| метод | params | result | ошибки |
|---|---|---|---|
| `env/detect` | `{}` | `{tools: [{name, found, version?, path?, purpose, installHint?}]}` | — |

`name`: git · docker · podman · node · npm · python · uv · dotnet · gh · bash · powershell. `purpose` — «что даёт» (3.2), `installHint` — команда установки (3.3); текст — на стороне супервизора.

### session/* — сессии

| метод | params | result | ошибки |
|---|---|---|---|
| `session/start` | спека запуска (ниже; R0.4 — с `attachments?` к первому сообщению, та же проверка, что у `sendMessage`) | `{sessionId, model, cwd, permissionMode, capabilities, commands}` — `commands` (R0.6) — id команд меню, тот же список, что `session/commands` | `HARNESS_NOT_INSTALLED`, `ACCOUNT_NOT_FOUND`, `ACCOUNT_INVALID`, `PROJECT_NOT_FOUND`, `HARNESS_START_FAILED`, `HANDSHAKE_TIMEOUT`, `NOT_SUPPORTED`, `SUPERVISOR_BUSY`, -32602 (`attachments`) |
| `session/sendMessage` | `{sessionId, text, attachments?}` — текст **или** вложения (картинка без подписи уходит; оба пустых → -32602 `text`) | `{}` — ход свободен: реплика ушла харнесу, её `userMessage` в канале **до** ответа; ход идёт или init ещё не пришёл: реплика в **очереди отправки** (features 1.19, R0.4), уйдёт после `turnEnd`; ответ в обоих случаях один. Очередь возвращает `session/interrupt` (ниже) и смерть сессии — уведомлениями `session/userMessageReturned` | `SESSION_NOT_FOUND`, `PROCESS_DIED`, -32602 (`{field: "attachments", reason, name?}`, раздел 6) |
| `session/interrupt` | `{sessionId}` | `{}` — **сначала** все реплики из очереди отправки возвращаются уведомлениями `session/userMessageReturned` (по порядку постановки, по одному на реплику), **затем** прерывается ход, если идёт, — эффект виден событием `turnEnd` с `stopReason: "interrupted"`. Хода нет и очередь пуста — пустой успех. Ушедшее харнесу **не возвращается** (features 1.18: прерванный ход помнит отправленное — в контексте; проверено живьём на 2.1.229: после прерывания модель цитирует реплику дословно) | `SESSION_NOT_FOUND`, `NOT_SUPPORTED`, `PROCESS_DIED` |
| `session/list` | `{includeArchived?}` | `{sessions: SessionInfo[]}` — живые (по времени старта), затем закрытые и умершие из хранилища (R0.5, раздел 10; `state: exited`, переживают перезапуск супервизора), последние сверху. R0.3: архивные (`archived: true`) не возвращаются, пока не попросили `includeArchived: true` — так их запрашивает сайдбар для переключателя «Архив (N)» | — |
| `session/close` | `{sessionId}` | `{}` — kill-tree; события `processState` и `sessionEnd` уходят **до** ответа; строка в списке остаётся с `state: exited`, `endReason: closed` | `SESSION_NOT_FOUND` |
| `session/history` | `{sessionId, afterSeq?}` | `{events: SessionEvent[], nextAfterSeq?}` — события сессии из нашего хранилища (раздел 10) в порядке `seq`, страницами **по 500** после `afterSeq` (нет — с начала); `nextAfterSeq` — есть ещё, передать в следующий вызов; null — последняя. Нагрузка — те же конверты, что `session/event`; работает и для закрытых сессий | `SESSION_NOT_FOUND`, -32602 (`afterSeq < 0`) |
| `session/rename` | `{sessionId, title}` | `{}` — ручное имя (features 2.7): обрезается края и до 200 символов; хранится у нас, переживёт перезапуск; живой сессии — тоже сразу. Ставит флаг «ручное» (schema 15 `title_manual`): имя от модели его больше не трогает. Уведомление `session/renamed` с `source: "manual"` уходит всем (и звонившему) | `SESSION_NOT_FOUND`, -32602 (`title` пуст) |
| `session/handoff` | `{sessionId, targetHarness?}` | `SessionStartResult` новой сессии (features 7.3, R0.5c) — «перенос»: новая сессия в том же проекте, под тем же аккаунтом и моделью, с **чистым контекстом** и саммари старой вместо истории; `parentId` = старая, имя «→ <старое имя>» (безымянной — «→ Без имени»), первый промпт — `Продолжаешь сессию «<имя>»: <саммари>`. Саммари: живая и свободная — сам харнес одним ходом (супервизор шлёт ему промпт-саммари и ждёт `turnEnd` до 2 мин; ход виден в транскрипте старой), закрытая / умершая / не ответившая текстом — фоновый микрозапрос к провайдеру аккаунта по переписке из нашей базы (та же маленькая модель, что имя; не вышло — фрагмент переписки до 4000 символов). Живая старая закрывается — её `processState`/`sessionEnd` уходят до ответа. `targetHarness` иной, чем у старой → `NOT_SUPPORTED {feature: "handoff:<harness>"}` (Codex → R0.11). До старта новой старую не трогаем: провал старта — она жива | `SESSION_NOT_FOUND`, `SESSION_BUSY` (ход идёт — сначала `interrupt`), `NOT_SUPPORTED`, -32603 (харнес не закончил ход-саммари за 2 мин), ошибки `session/start` |
| `session/tasks` | `{sessionId}` | `{tasks: SessionTask[], updatedAt?, source?}` — задачи стикера (features 3.4, R0.6; раздел 11): живой сессии из памяти, закрытой — из хранилища | `SESSION_NOT_FOUND`, -32602 |
| `session/commands` | `{sessionId}` | `{commands: SessionCommandInfo[]}` — меню команд сессии по capabilities харнеса (раздел 11) | `SESSION_NOT_FOUND`, -32602 |
| `session/command` | `{sessionId, command, args?}` | `{}` — команда из меню: `interrupt` = `session/interrupt`; slash-команда уходит харнесу сообщением (один ход) | `SESSION_NOT_FOUND`, `SESSION_BUSY`, `PROCESS_DIED`, `NOT_SUPPORTED` (`slashCommands` без cap, `command:rename`/`command:resume`), -32602 (`command` не из списка, `args` длиннее 2000) |
| `session/archive` | `{sessionId, archived}` | `{}` — R0.3 (features 2.12, 4.40): `archived: true` прячет закрытую или умершую строку из `session/list` (история остаётся, `session/history` читается), `false` — возвращает. Живую не берём — сначала закрыть | `SESSION_NOT_FOUND`, -32602 (`{field: "sessionId", reason: "live"}`) |

Уведомление **`session/renamed`** `{sessionId, title, source: "ai" | "manual"}` (R0.5c, features 2.7): супервизор поменял имя сессии. `ai` — после первого `turnEnd` насос фоновым микрозапросом к провайдеру аккаунта просит у маленькой модели имя (≤ 6 слов, язык переписки; anthropic — новейший haiku из списка аккаунта, Z.ai — `glm-4.5-air`, иначе первая без `flash`/`plus`/`max`; OpenAI-провайдеру не спрашиваем; списка моделей нет — модель сессии), ответ — в память, в базу и этим уведомлением; если имя ещё из промпта — вторая попытка после третьей реплики, дальше нет. Неудача (сеть, 401, OAuth без ключа, пустой ответ) — молча, имя остаётся из промпта. `manual` — `session/rename` (всем клиентам, включая звонившего и remote control). Пока имя ручное, `ai` не приходит. Не событие `session/event` (вне транскрипта, без `seq`); оболочка обновляет строку сайдбара и шапку открытой сессии.

Уведомление **`session/userMessageReturned`** `{sessionId, text, attachments?: AttachmentInfo[]}` (R0.4, features 1.18): реплика человека из очереди отправки **не ушла харнесу и возвращается в инпут**. Приходит из `session/interrupt` (до прерывания хода, по одному на каждую ожидающую реплику, по порядку постановки) и когда сессия умерла с непустой очередью. `attachments` — только сведения (имя, mime, размер, путь); байты для эскизов оболочка помнит сама со времени отправки, у другой оболочки (или после переподключения) чип вернётся без эскиза. Оболочка находит реплику в очереди по тексту (первую ещё не подтверждённую эхом `userMessage` с тем же `text`), снимает её из транскрипта и возвращает текст и чипы в композер — тост «Сообщение не успело уйти — возвращено»; чужой текст или уже подтверждённая эхом реплика — игнорируется. Уведомление `userMessage` для возвращённой реплики **не приходит** (её в базе нет). Не событие `session/event` (вне транскрипта, без `seq`).

`? решение дочки (R0.4): возвращается только не ушедшее харнесу. Прерванный ход контекст сохраняет — отправленное уже в нём, «вернуть» означало бы послать дважды; поэтому Esc во время хода = interrupt, а возврат — побочный эффект для того, что стояло в очереди.`

Спека запуска = ряд чипов композера (features 10.1):

```json
{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","model":"claude-sonnet-4-5","permissionMode":"default","prompt":"Привет"}
```

| поле | обязательно | значение |
|---|---|---|
| `harness` | да | имя из `harnesses/catalog` |
| `projectPath` | да | абсолютный путь к папке проекта; становится cwd харнеса |
| `accountId` | нет | из `accounts/list` (native или apiKey); нет — база харнеса (`defaults/get`), её нет → -32602; статус `invalid` → `ACCOUNT_INVALID`. R0.8a: до — обязателен |
| `model` | нет | имя модели, как его понимает харнес; нет — база харнеса, её нет — дефолт харнеса |
| `permissionMode` | нет | `default` · `acceptEdits` · `plan` · `bypassPermissions`; нет — `default` |
| `prompt` | нет | первый ход; отправляется, когда харнес инициализирован. **С `resumeSessionId` обязателен** (см. ниже) |
| `attachments` | нет | R0.4: вложения к первому сообщению — `Attachment[]` (ниже), тот же композер и та же проверка, что у `sendMessage`; с `resumeSessionId` идут вместе с обязательным `prompt` |
| `branch`, `worktree` | нет | развилка 8: любое не-null значение → `NOT_SUPPORTED` |
| `resumeSessionId` | нет | R0.5: продолжить нашу сессию с этим id (закрытую или умершую — из `session/list`): харнес получает id своей сессии из init прошлой сессии (Claude: `--resume <id>`), новая сессия получает **новый id** и `parentId` = этому, имя наследует. Тот же харнес — «перевод» в другой (7.3) не здесь → `NOT_SUPPORTED {feature: "resume:<harness>"}`; у родителя нет id харнеса → -32602 `resumeSessionId: notResumable`; адаптер без cap `resume` → `NOT_SUPPORTED {feature: "resume"}` |

**Вложения** (R0.4, features 1.5, 1.17) — `Attachment {name, mime, sizeBytes, dataBase64, path?}`: `name` — имя файла без пути (чип, заголовок текстового блока), `mime` — по нему адаптер выбирает блок, `sizeBytes` — размер декодированных данных (показывает оболочка, супервизор не проверяет), `dataBase64` — содержимое (без него → -32602 `missingData`), `path` — откуда файл на машине клиента (у вставки из буфера null). Лимиты канала (`AttachmentLimits` в `Rharness.Protocol` — константы, чтобы оболочка отказала до отправки): **10 МБ на файл, 25 МБ суммарно**, размер считается по base64 → -32602 `{field: "attachments", reason: "tooLarge"}`; пустое имя или mime → `invalid`, не base64 → `invalid`. Канал один на строку, поэтому 25 МБ base64 (~33 МБ кадр) — потолок; большие файлы харнес читает сам инструментом по `path`.

Что принимает харнес — решает адаптер (раздел 8; у Claude Code: png/jpeg/gif/webp → content-блок `image`, текст → текстовый блок «Файл <имя>:», остальное → -32602 `unsupportedAttachment {name}`). В **транскрипте** (`userMessage` в базе и канале) остаются только `AttachmentInfo {name, mime, sizeBytes, path?}` — байты не хранятся: эскизы в оболочке строятся из данных, которые она сама помнит с отправки (до конца работы оболочки); из `session/history`, после переподключения и у remote control — чип с именем и размером, без картинки.

`? решение дочки (R0.4): байты вложений не храним в базе — 10 МБ картинок в SQLite на каждую реплику раздувают файл и канал истории; харнесу картинка нужна один раз, а повторно спросить о ней он может инструментом по path (который мы сохраняем). Цена — после перезапуска оболочки эскизы в старых репликах пропадают, остаётся чип. Владелец вправе перевернуть — тогда нужна схема 16 и `attachment`-таблица.`

`? решение дочери: session/start` отвечает после init-сообщения харнеса (не сразу после spawn): модель, права и capabilities известны сразу, оболочке не нужен отдельный вид события «готово»; лимит ожидания — `HANDSHAKE_TIMEOUT` 20 с, после чего процесс убит.
`? решение дочери: accountId` обязателен — чип «Аккаунт» всегда выбран (в сборке 1 выбор из одного), протокол не угадывает.
`? решение дочки (R0.5): с `resumeSessionId` промпт обязателен → иначе -32602 `{field: "prompt", reason: "required with resumeSessionId"}`. Claude Code 2.1.229 не присылает init без хода (проверено: `--resume <id>` с открытым stdin — 20 с тишины; с промптом — init с тем же `session_id` и контекстом), значит продолжение без промпта превратилось бы в `HANDSHAKE_TIMEOUT`. В оболочке «Продолжить» открывает композер, первое сообщение и есть этот промпт.`
`? решение дочери: accountId` обязателен — чип «Аккаунт» всегда выбран (в сборке 1 выбор из одного), протокол не угадывает. R0.8a сняло: нет `accountId` — супервизор берёт базу харнеса (`defaults/get`); базы нет — -32602 `accountId`. Оболочка всё равно подставляет базу в чипы: человек видит, с чем стартует.

`SessionInfo`: `{sessionId, harness, accountId, projectPath, model?, state: "idle"|"running"|"waiting"|"exited", pid?, lastEventAt?, waitingForApproval, createdAt, title?, parentId?, endReason?, source?}`; `waiting` = есть ожидающий апрув; `title` — первый промпт (первая строка до 60 симв.), унаследованное при resume, от модели (после первого хода) или ручное; `parentId` — чья это продолжение (resume) или дочка переноса (`session/handoff`); `endReason` (`closed` · `processExited` · `error`) — чем кончилась, у живой пуст; у строк из хранилища `pid` пуст, `state` всегда `exited`. `source` (R0.3b) — `"live"` (запущена у нас) | `"imported"` (пришла из родного хранилища харнеса через `foreign/import`: `state: exited`, `endReason` пуст, `accountId` пуст, продолжается как обычная закрытая — `resumeSessionId`). Все поля необязательные — ответы старого супервизора читаются.

### foreign/* — чужие сессии харнеса (R0.3b, features 2.5)

Сессии, начатые вне rharness (в терминале Claude Code), лежат в родном хранилище харнеса — у Claude Code `~/.claude/projects/<slug>/<id>.jsonl` (или `CLAUDE_CONFIG_DIR/projects`). Наша база — источник правды (развилка 4 закрыта), поэтому чужая сессия появляется у нас **только после `foreign/import`**; родной файл только читается (`FileShare.ReadWrite` — файл может дописывать живой Claude Code), никогда не пишется. Пока читается только `claude`; чужие сессии другого харнеса → `NOT_SUPPORTED {feature: "foreign:<harness>"}`.

| метод | params | result | ошибки |
|---|---|---|---|
| `foreign/list` | `{harness, includeImported?}` | `{sessions: ForeignSessionInfo[], importedCount}` — прямые дети `<slug>/*.jsonl`, последние сверху; уже импортированные скрыты, кроме `includeImported: true` (тогда с `imported: true`); `importedCount` — сколько `source: imported` у этого харнеса в нашей базе, не зависит от фильтра | -32602 (`harness` пуст), `HARNESS_UNKNOWN`, `NOT_SUPPORTED` |
| `foreign/import` | `{harness, nativeId}` | `{sessionId, eventCount, skippedLines, truncated}` — строка (`source: imported`, `state: exited`, без `endReason`, `harness_session_id` = `nativeId`, `project_path` = `cwd` записей, аккаунт пуст) и события одной транзакцией; повторный импорт того же `nativeId` **заменяет** прежний (новый наш id) | -32602 (`nativeId` пуст / `{field: "nativeId", reason: "notFound"}` — файла нет, пуст или целиком битый), `HARNESS_UNKNOWN`, `NOT_SUPPORTED` |
| `foreign/forget` | `{sessionId}` | `{}` — удалить импортированную строку и события из нашей базы; родной файл остаётся | -32602, `SESSION_NOT_FOUND` (нет строки или она не импортированная) |

`ForeignSessionInfo`: `{nativeId, projectPath, title?, startedAt, lastAt, messageCount, version?, gitBranch?, isSidechain, parentNativeId?, imported, model?, sizeBytes, sampled}`. `nativeId` — id сессии самого харнеса (имя файла без `.jsonl`), ключ для `foreign/import`. Для списка читаются только голова (200 записей) и хвост файла — у владельца файлы до 160 МБ, поэтому `messageCount` при `sampled: true` — нижняя граница; `title` — `custom-title` › `ai-title` › `summary` › первая реплика человека; `projectPath` — из `cwd` записей, иначе восстановлен из slug приблизительно. Файлы сабагентов (`<id>/subagents/*.jsonl`) не перечисляются.

Лимиты импорта: больше **50 МБ** или **20 000 строк** → читаются только последние 2 000 записей, `truncated: true`; строки не JSON / без `type` пропускаются и считаются в `skippedLines`. Маппинг записей jsonl → события (раздел 4), в порядке файла, `seq` с 1: реплика человека (`user`, не meta, не сводка компакции, не `tool_result`) → `userMessage`; блоки `text` / `thinking` ассистента → `textDelta` / `thinkingDelta` целым куском (стриминга в файле нет); `tool_use` → `toolStart` (+ `command` для Bash); `tool_result` → `toolEnd` (`durationMs` — от `tool_use` до результата, `exitCode` — из `toolUseResult`); успешный Edit/Write → `fileEdit`; перед следующей репликой и в конце файла → `turnEnd`. Записи `isSidechain: true` (внутренний диалог сабагента внутри файла), meta, сводки компакции и служебные типы (`queue-operation`, `attachment`, `file-history-snapshot`…) не переносятся.

`? решение дочки (R0.3b): импортированная строка — обычная строка хранилища с source = imported, отдельного вида «чужой сессии» в протоколе нет: открывается, переименовывается и продолжается (resumeSessionId → --resume <nativeId>, родной jsonl дописывает сам Claude Code) как закрытая своя. Конвертов assistantMessage / toolResult нет — текст ассистента это textDelta, результат инструмента toolEnd, поэтому SessionViewModel открывает историю без правок Desktop.`
`SessionInfo`: `{sessionId, harness, accountId, projectPath, model?, state: "idle"|"running"|"waiting"|"exited", pid?, lastEventAt?, waitingForApproval, createdAt, title?, parentId?, endReason?, archived?, projectId?}`; `waiting` = есть ожидающий апрув; `title` — первый промпт (первая строка до 60 симв.), унаследованное при resume или ручное; `parentId` — чья продолжение (или чья дочка — дерево сайдбара, 2.6); `endReason` (`closed` · `processExited` · `error`) — чем кончилась, у живой пуст; у строк из хранилища `pid` пуст, `state` всегда `exited`; R0.3: `archived` — строка в архиве (у живой всегда `false`, в JSON не пишется), `projectId` — проект сайдбара (ниже), к которому супервизор привязал сессию по `projectPath` при старте; null — «прочая папка». Необязательные поля не пишутся, ответы старого супервизора читаются.

### projects/* — проекты сайдбара (R0.3)

Проект — папка, которую человек добавил в список явно («+ Проект»): группа сайдбара с именем (по умолчанию — имя папки, features 2.2, 2.4). Сессии привязываются к проекту по `projectPath` при старте (`SessionInfo.projectId`); сессии вне проектов оболочка группирует по папке сама.

| метод | params | result | ошибки |
|---|---|---|---|
| `project/list` | `{}` | `{projects: ProjectInfo[]}` — только проекты в списке (не убранные), порядок добавления | — |
| `project/create` | `{path, name?}` | `{project: ProjectInfo}` — папка должна существовать; `name` нет — имя папки (обрезается, до 200 симв.). Путь уже в списке — отдаётся существующий проект (идемпотентно); убранный ранее — возвращается в список | `PROJECT_NOT_FOUND`, -32602 (`path` пуст) |
| `project/rename` | `{projectId, name}` | `{}` | `PROJECT_UNKNOWN`, -32602 (`name` пуст) |
| `project/remove` | `{projectId}` | `{}` — проект убирается из списка, его сессии отвязываются (`projectId` → null), строки и истории остаются | `PROJECT_UNKNOWN` |

`ProjectInfo`: `{id, name, path, createdAt, archivedAt?}` — `id` непрозрачный, вида `p_7f3a…`; `path` нормализован, сравнение без учёта регистра (Windows); `archivedAt` — когда убрали из списка (в `project/list` таких нет, поле только при возврате существующего убранного). Хранение — раздел 10. Оболочка на `-32601` для `project/*` (старый супервизор) группирует по папкам, как раньше.

### approval/respond — ответ на запрос прав

| метод | params | result | ошибки |
|---|---|---|---|
| `approval/respond` | `{approvalId, decision}` | `{}` | `APPROVAL_NOT_FOUND`, `APPROVAL_EXPIRED` |

Разбор — раздел 5.

## 4. Модель событий `session/event`

Каждое событие — уведомление `session/event` с конвертом `{sessionId, seq, at, kind}` и **полезной нагрузкой плоско в том же объекте**. `? решение дочери: нагрузка плоско, без вложенного payload — ложится на полиморфный union source-gen JSON с дискриминатором kind`. Колонка **cap** — имя в `capabilities` сессии, без которого событие не приходит; «—» — всегда.

| kind | поля | cap | смысл |
|---|---|---|---|
| `userMessage` | `text, attachments?` | — | реплика человека (R0.3b): супервизор ставит её в транскрипт при `session/start` с промптом и при `sendMessage` — в базу и в канал с общим `seq` **перед первым событием хода**, который она вызвала. R0.4: реплика из очереди отправки попадает в транскрипт только когда ушла харнесу (после `turnEnd`); `attachments` — `AttachmentInfo[]`, только сведения, без байтов (раздел 3, «Вложения»). Оболочка своё сообщение рисует в момент отправки и живое событие не дублирует (по нему снимает пометку «в очереди»); из `session/history` (прошлая, импортированная, переподключение) — реплики человека на месте, чипы без эскизов |
| `textDelta` | `text` | — | кусок ответа агента; супервизор может склеивать дельты до ~30 мс (АДР-003) |
| `thinkingDelta` | `text` | `thinking` | кусок размышления; «свёрнуто/развёрнуто» — состояние оболочки, в протоколе его нет |
| `thinkingEnd` | `durationMs` | `thinking` | размышление закончено («Размышление · 8 с») |
| `toolStart` | `toolCallId, name, input` | — | вызов инструмента начался; `input` — JSON-объект аргументов |
| `toolEnd` | `toolCallId, output, isError, durationMs, exitCode?, truncated?` | — | инструмент закончился; `output` — строка, `exitCode` — для команд |
| `fileEdit` | `toolCallId, path, addLines, delLines, diff` | `fileEdit` | правка файла: unified diff строкой и счётчики ± (карточка «Изменения») |
| `command` | `toolCallId, command, cwd?` | `command` | команда оболочки, которую выполняет харнес (нормализовано из Bash / shell / execute) |
| `approval` | `approvalId, tool, input, description, status, decision?, reason?` | `approval` | запрос прав в транскрипте: `status: "pending"|"resolved"`; `reason` — `timeout`/`policy` |
| `usage` | `inputTokens, outputTokens, cacheReadTokens?, cacheWriteTokens?, contextUsedTokens?, contextWindowTokens?` | `usage` | токены хода; ctx% = `contextUsedTokens / contextWindowTokens` |
| `error` | `code?, message, recoverable, detail?` | — | ошибка харнеса/адаптера (лимит, API); `recoverable: false` → сессия закрывается |
| `turnEnd` | `durationMs, stopReason` | — | конец хода (одно `sendMessage` → один ход); `stopReason`: `endTurn` · `maxTokens` · `interrupted` · `error` |
| `compactBoundary` | `trigger, preTokens?, postTokens?, durationMs?` | — | R0.6: контекст сжат (`/compact` — `trigger: "manual"`, автокомпакт — `"auto"`); `system/compact_boundary` Claude Code; счётчик контекста пересчитывается из следующего `usage` |
| `processState` | `state: "running"|"exited", pid?, exitCode?, reason?, stderrTail?` | — | состояние процесса харнеса (карточка «Процесс»): жив / умер, код, хвост stderr |
| `sessionEnd` | `reason: "closed"|"processExited"|"error"` | — | последнее событие сессии; после него событий нет |

Правка файла и команда — **дополнительные** факты поверх `toolStart`/`toolEnd` того же `toolCallId` (Edit → `toolStart`, `fileEdit`, `toolEnd`; Bash → `toolStart`, `command`, `toolEnd`). Оболочка группирует шаги по `toolCallId` и рисует `fileEdit` как дифф, `command` как команду, остальное — как обычный инструмент. `? решение дочери: один toolCallId на все три вида, а не отдельные kind без toolStart/toolEnd — одна группа шагов и один тайминг`

Примеры (конверт + нагрузка, по одному на kind):

```json
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":12,"at":"2026-12-21T14:00:00.123Z","kind":"textDelta","text":"Привет, "}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":13,"at":"2026-12-21T14:00:00.456Z","kind":"thinkingDelta","text":"Сначала посмотрю на тесты…"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":14,"at":"2026-12-21T14:00:08.456Z","kind":"thinkingEnd","durationMs":8000}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":15,"at":"2026-12-21T14:00:08.500Z","kind":"toolStart","toolCallId":"tc_1","name":"Read","input":{"file_path":"C:\\work\\app\\Program.cs"}}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":16,"at":"2026-12-21T14:00:08.700Z","kind":"toolEnd","toolCallId":"tc_1","output":"…содержимое файла…","isError":false,"durationMs":200}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":17,"at":"2026-12-21T14:00:09.100Z","kind":"fileEdit","toolCallId":"tc_2","path":"src/App.cs","addLines":3,"delLines":1,"diff":"--- a/src/App.cs\n+++ b/src/App.cs\n@@ -10,1 +10,3 @@\n-old\n+new\n+more"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":18,"at":"2026-12-21T14:00:09.200Z","kind":"command","toolCallId":"tc_3","command":"dotnet test","cwd":"C:\\work\\app"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":19,"at":"2026-12-21T14:00:09.800Z","kind":"approval","approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"pending"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":20,"at":"2026-12-21T14:00:31.000Z","kind":"approval","approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"resolved","decision":"allow"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":21,"at":"2026-12-21T14:00:40.000Z","kind":"usage","inputTokens":1200,"outputTokens":340,"cacheReadTokens":18000,"cacheWriteTokens":0,"contextUsedTokens":19540,"contextWindowTokens":200000}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":22,"at":"2026-12-21T14:00:40.100Z","kind":"error","code":"rate_limit","message":"429 from API","recoverable":true}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":23,"at":"2026-12-21T14:00:40.200Z","kind":"turnEnd","durationMs":32000,"stopReason":"endTurn"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":24,"at":"2026-12-21T14:01:00.000Z","kind":"processState","state":"exited","exitCode":1,"reason":"crash","stderrTail":"…последние 4 КБ stderr…"}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":25,"at":"2026-12-21T14:01:00.000Z","kind":"sessionEnd","reason":"processExited"}}
```

Cap-зависимые в сборке 1: `thinking`, `usage`, `fileEdit`, `command` — адаптер Claude отдаёт всё; ACP-харнесы (сборка 2) могут не отдавать `usage` и `thinking` — оболочка не рисует то, чего нет в `capabilities`.
`? решение дочери: toolEnd.output` режется супервизором на 1 МБ с `truncated: true` (полный результат — не в канале); `stderrTail` — последние 4 КБ.

## 5. Апрувы

Супервизор — инициатор. Когда харнес запрашивает права, `ApprovalBroker` (блок Sessions) отправляет оболочке **запрос** и одновременно ставит в транскрипт событие `approval` со `status: "pending"`.

```json
{"jsonrpc":"2.0","id":101,"method":"approval/request","params":{"approvalId":"a_01","sessionId":"s_7f3a","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","timeoutMs":300000}}
{"jsonrpc":"2.0","id":101,"result":null}
{"jsonrpc":"2.0","id":4,"method":"approval/respond","params":{"approvalId":"a_01","decision":"allowForSession"}}
{"jsonrpc":"2.0","id":4,"result":{}}
{"jsonrpc":"2.0","method":"session/event","params":{"sessionId":"s_7f3a","seq":20,"at":"2026-12-21T14:00:31.000Z","kind":"approval","approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"resolved","decision":"allowForSession"}}
```

| поле `approval/request` | значение |
|---|---|
| `approvalId` | ключ для `approval/respond` и для события `approval` в транскрипте |
| `tool`, `input` | что харнес хочет вызвать: имя инструмента и его аргументы |
| `description` | человекочитаемая строка, её собирает адаптер («Запустить команду: …», «Изменить файл: …») |
| `timeoutMs` | сколько ждём ответа; по истечении — `deny` с `reason: "timeout"`. Дефолт 300000. `? решение дочери: 5 минут — человек может отойти; меньше — ложные отказы` |

`decision`: `allow` · `deny` · `allowForSession` (в этой сессии этот инструмент больше не спрашиваем — супервизор помнит в памяти) · `allowAlways` (в сборке 1 действует как `allowForSession`: политика апрувов — развилка 7, сборка 2). `? решение дочери: allowAlways = allowForSession` в сборке 1, чтобы не делать хранилище политик.

Оболочка отвечает на сам запрос `approval/request` сразу `result: null` — подтверждение «карточка показана» (гигиена JSON-RPC; супервизор содержание не читает). Решение идёт отдельным методом `approval/respond`, чтобы супервизор мог ответить ошибкой (`APPROVAL_EXPIRED` — оболочка показывает «просрочено → отказано»). `? решение дочери: respond — отдельный метод, а не результат запроса` — тогда решение можно послать позже и получить на него ошибку.

Поздний `approval/respond` (после таймаута) → `APPROVAL_EXPIRED`, харнесу уже передано `deny`. Если харнес прервал ход сам (interrupt), ожидаемый апрув закрывается событием `approval` `status: "resolved", reason: "interrupted"` без `decision`; ответ на него → `APPROVAL_NOT_FOUND`.

## 6. Ошибки

Формат: `{"jsonrpc":"2.0","id":N,"error":{"code":-32003,"message":"harness not installed","data":{"harness":"codex"}}}`. `code` — число (требование JSON-RPC), `message` — короткая английская строка для логов (оболочка текст не показывает, а берёт свой по коду), `data` — объект с деталями или отсутствует. Ошибки инициализации (`-32700`, `-32600` без `id`) идут с `"id":null`.

| code | имя | data | когда |
|---|---|---|---|
| -32700 | `PARSE_ERROR` | — | строка не JSON |
| -32600 | `INVALID_REQUEST` | — | не объект (batch), нет `jsonrpc` |
| -32601 | `METHOD_NOT_FOUND` | `{method}` | неизвестный метод |
| -32602 | `INVALID_PARAMS` | `{field, reason, name?}` | нет обязательного поля, неверный тип; R0.4 — вложения: `{field: "attachments", reason, name?}`, `reason` ∈ `tooLarge` (10 МБ файл / 25 МБ суммарно) · `missingData` (нет `dataBase64`) · `invalid` (пустое имя/mime, не base64) · `unsupportedAttachment` (бинарное не-картинка — харнес не примет) · `invalidData` (base64 не декодируется); `name` — какое вложение |
| -32603 | `INTERNAL_ERROR` | `{detail?}` | всё, что не предусмотрено |
| -32000 | `NOT_INITIALIZED` | — | запрос до `initialize` |
| -32001 | `PROTOCOL_VERSION_MISMATCH` | `{supported: ["1"]}` | версия протокола не совпадает |
| -32002 | `HARNESS_UNKNOWN` | `{harness}` | имени нет в каталоге |
| -32003 | `HARNESS_NOT_INSTALLED` | `{harness}` | харнес не установлен |
| -32004 | `HARNESS_INSTALL_FAILED` | `{harness, phase, detail}` | установка упала; `detail` — сырой текст (сеть, checksum) |
| -32005 | `HARNESS_START_FAILED` | `{exitCode?, stderrTail}` | процесс харнеса умер до init |
| -32006 | `HANDSHAKE_TIMEOUT` | `{timeoutMs, stderrTail}` | init не пришёл за отведённое время |
| -32007 | `ACCOUNT_NOT_FOUND` | `{accountId}` | — |
| -32008 | `ACCOUNT_INVALID` | `{accountId, status, detail?}` | статус не `valid` |
| -32009 | `PROJECT_NOT_FOUND` | `{projectPath}` | папки нет или это не папка |
| -32010 | `SESSION_NOT_FOUND` | `{sessionId}` | — |
| -32011 | `SESSION_BUSY` | `{sessionId}` | ход уже идёт и метод не умеет ждать: `session/command` (slash-команда во время хода), `session/handoff` (сначала `interrupt`). R0.4: `session/sendMessage` больше не бросает — реплика встаёт в очередь отправки (раздел 3) |
| -32012 | `APPROVAL_NOT_FOUND` | `{approvalId}` | — |
| -32013 | `APPROVAL_EXPIRED` | `{approvalId, decision: "deny"}` | ответ пришёл после таймаута |
| -32014 | `NOT_SUPPORTED` | `{feature}` | харнес/сборка этого не умеет (`branch`, `worktree`, `interrupt` без cap) |
| -32015 | `SUPERVISOR_BUSY` | `{operation}` | одна установка / один логин одновременно |
| -32016 | `PROCESS_DIED` | `{sessionId, exitCode?, stderrTail?}` | метод вызван на сессии в состоянии `exited` |
| -32020 | `GIT_NOT_FOUND` | `{reason: "gitNotFound"}` | git нет в PATH — виджет git объясняет, как поставить (R0.7) |
| -32021 | `NOT_A_REPOSITORY` | `{reason: "notARepository", projectPath}` | папка проекта не внутри git-репозитория (R0.7) |
| -32022 | `FILE_NOT_FOUND` | `{path}` | `files/read`, `files/image`: файла с таким путём в проекте нет (R0.7) |
| -32023 | `FILE_TOO_LARGE` | `{path, size, maxBytes}` | картинка больше 10 МБ (текст больше лимита — не ошибка, а `truncated`) (R0.7) |
| -32024 | `GIT_FAILED` | `{args, exitCode?, stderr, timedOut?}` | git вышел с ошибкой (неизвестный хеш, битый индекс) или не успел за 10 с (R0.7) |
| -32040 | `MCP_REGISTRY_UNAVAILABLE` | `{reason, detail?}` | публичный реестр MCP не ответил: `timeout` (10 с), `network`, `http502…`, `invalidResponse` (R0.8b) |
| -32041 | `REGISTRY_ITEM_NOT_FOUND` | `{id, kind: mcpServer \| skill}` | записи нет — в нашем реестре или в публичном (реестр ответил 404 «Server not found») (R0.8b) |
| -32042 | `MCP_INVALID_SPEC` | `{reason, field?, detail?}` | негодная спецификация: `nameTaken`, `unsupportedTransport`, `noTransport`, `unsupportedPackageRegistry` (R0.8b) |
| -32043 | `SKILLS_REGISTRY_UNAVAILABLE` | `{reason, detail?}` | индекс навыков не ответил (`timeout`, `network`, `http…`, `invalidResponse`) (R0.8b) |
| -32044 | `SKILL_INSTALL_FAILED` | `{id, reason, detail?}` | установка не удалась, файлы откатаны: `invalidArchive` (нет `SKILL.md`, выход за каталог, больше 50 МБ), `network`, `timeout`, `noSource`, `invalidId`, `accessDenied`, `io` (R0.8b) |
| -32050 | `REMOTE_UNAUTHORIZED` | `{reason: "badToken"}` | WebSocket-клиент remote control сделал handshake с неверным токеном; после ответа соединение закрывается (R0.10a, раздел 15) |

Для `-32602` у файлов и git `reason` бывает `missing` (нет обязательного поля), `invalid` (путь не разбирается, `hash`/`cursor` не hex), `outsideProject` (путь наружу корня), `isDirectory` (метод ждал файл). У методов раздела 13 — `missing` (`accountId`, `sessionId`), `outOfRange` (`lines` 1–2000, `olderThanDays` 1–3650), `negative` (`graceMs`), `notConfirmed` (`storage/clear` без `confirm: true`). Новых кодов R0.8c не вводил: незнакомая сессия экспорта — `-32010`, всё остальное — `-32602`/`-32003`.
| -32017 | `PROJECT_UNKNOWN` | `{projectId}` | R0.3: `project/rename` / `project/remove` с id, которого нет в списке |

Диапазон `-32000…-32099` — определённые реализацией коды JSON-RPC; новые добавляются в конец, номера занятые не переиспользуются.

## 7. Типы C# для `Rharness.Protocol`

Сборка `Protocol` ни от кого не зависит (АДР-004). Все типы — `sealed record` в namespace `Rharness.Protocol`, перечисления — `enum`, JSON — source-gen (`JsonSerializerContext`), имена полей camelCase. Один тип на DTO или событие; реализация задачи 1 идёт по списку.

| группа | типы |
|---|---|
| Конверт | `RpcMessage` (`Jsonrpc`, `Id: long?`, `Method`, `Params: JsonElement?`, `Result: JsonElement?`, `Error: RpcError?`) — один record на все четыре вида объекта; `RpcError(Code, Message, Data: JsonElement?)`; `enum RpcErrorCode` с числовыми значениями из раздела 6 |
| Константы | `ProtocolInfo.Version = "1"`, `static class Methods` (константы имён), `static class Kinds` (значения `kind`) |
| initialize | `InitializeParams(ProtocolVersion, ClientInfo)`, `ClientInfo(Name, Version)`, `InitializeResult(ProtocolVersion, SupervisorVersion, Encoding, Capabilities)` |
| accounts | `AccountsDetectParams(Harness)`, `AccountsListParams`, `AccountsValidateParams(AccountId)`, `AccountsValidateResult(Status, Detail?, CheckedAt)`, `AccountsLoginParams(Harness)`, `AccountsLoginResult(LoginId)`, `AccountsResult(Accounts)`, `AccountInfo(Id, Harness, Name, Kind, Status, Detail?, Source?, Provider?, BaseUrl?, HasKey?, CreatedAt?, LastValidatedAt?, LastError?)`, `LoginFinishedNotification(LoginId, Harness, Outcome, AccountId?, Detail?)`; R0.8a: `AccountsCreateParams(Name, Harness, Kind, Provider?, ApiKey?, BaseUrl?)`, `AccountsUpdateParams(AccountId, Name?, BaseUrl?, ApiKey?)`, `AccountsDeleteParams(AccountId)`, `AccountResult(Account)`, `AccountsModelsParams(AccountId, Refresh)`, `AccountsModelsResult(AccountId, Models, FetchedAt, FromCache)`, `ModelInfo(Id, DisplayName?)`, `DefaultsGetParams(Harness)`, `DefaultsSetParams(Harness, AccountId?, Model?)`, `HarnessDefault(Harness, AccountId?, Model?)`; `enum AccountKind { Native, ApiKey }`, `enum AccountSource { Config, Env }`, `enum AccountStatus { Unknown, Valid, Invalid, Error }`, `enum AccountProvider { Anthropic, Zai, Openai }`, `enum LoginOutcome { LoggedIn, Cancelled, Failed }` |
| harnesses | `HarnessesCatalogResult(Harnesses)`, `CatalogEntry(Name, Title, Version, SizeBytes?)`, `HarnessesStatusResult(Harnesses)`, `HarnessStatus(Name, State, InstalledVersion?, Path?, Capabilities)`, `HarnessesInstallParams(Harness)`, `HarnessesInstallResult(Harness)`, `InstallProgressNotification(Harness, Phase, ReceivedBytes?, TotalBytes?, Message?)`; `enum HarnessState { NotInstalled, Installed, InstalledOutdated }`, `enum InstallPhase { Download, Verify, Unpack, Runtime }` |
| env | `EnvDetectResult(Tools)`, `EnvTool(Name, Found, Version?, Path?, Purpose, InstallHint?)` |
| session | `SessionStartParams(Harness, ProjectPath, AccountId, Model?, PermissionMode?, Prompt?, Branch?, Worktree?, ResumeSessionId?, Attachments?)`, `SessionStartResult(SessionId, Model, Cwd, PermissionMode, Capabilities)`, `SessionSendMessageParams(SessionId, Text, Attachments?)`, `SessionInterruptParams(SessionId)`, `SessionCloseParams(SessionId)`, `SessionListResult(Sessions)`, `SessionInfo(SessionId, Harness, AccountId, ProjectPath, Model?, State, Pid?, LastEventAt?, WaitingForApproval, CreatedAt, Title?, ParentId?, EndReason?)`, `SessionHistoryParams(SessionId, AfterSeq?)`, `SessionHistoryResult(Events: SessionEvent[], NextAfterSeq?)`, `SessionRenameParams(SessionId, Title)`, `EmptyResult`; `enum PermissionMode { Default, AcceptEdits, Plan, BypassPermissions }`, `enum SessionState { Idle, Running, Waiting, Exited }` |
| R0.5c | `SessionHandoffParams(SessionId, TargetHarness?)` → `SessionStartResult`; `SessionRenamedNotification(SessionId, Title, Source)`; `enum SessionTitleSource { Ai, Manual }`; `static SupervisorPipeName` (имя пайпа standalone: `Default`, `Resolve(name?)`, `Inbound(base)`, `Outbound(base)`, `IsValid`, `OverrideVariable = "RHARNESS_PIPE"`) |
| вложения и очередь (R0.4) | `Attachment(Name, Mime, SizeBytes, DataBase64?, Path?)`, `AttachmentInfo(Name, Mime, SizeBytes, Path?)` (+ `From`, `FromAll`), `static AttachmentLimits` (`MaxFileBytes` 10 МБ, `MaxTotalBytes` 25 МБ, `MissingData`/`Invalid`/`TooLarge`, `DecodedSize(base64)`, `Check(list, out total)`), `UserMessageEvent(SessionId, Seq, At, Text, Attachments?)`, `UserMessageReturnedNotification(SessionId, Text, Attachments?)`; `SessionStartParams.Attachments`, `SessionSendMessageParams.Attachments` |
| задачи и команды (R0.6) | `SessionTasksParams(SessionId)`, `SessionTasksResult(Tasks, UpdatedAt?, Source?)`, `SessionTask(Id, Content, Status, UpdatedAt, ActiveForm?)`, `SessionTasksChangedNotification(SessionId)`, `SessionCommandsParams(SessionId)`, `SessionCommandsResult(Commands)`, `SessionCommandInfo(Id, Title, Kind, Args?)`, `SessionCommandParams(SessionId, Command, Args?)`; `enum TaskStatus { Pending, InProgress, Completed }`, `enum TaskSource { Todo, Task }`, `enum SessionCommandKind { Method, Slash }` |
| процессы и порты (R0.6) | `SessionFilterParams(SessionId?)`, `ProcessListResult(Processes)`, `ProcessInfo(Pid, ParentPid?, Name, SessionId, StartTime?, CpuMs?, WorkingSetMb?)`, `PortsListResult(Ports)`, `PortInfo(Protocol, Address, Port, Pid, SessionId, Name?)`, `ProcessWatchParams(SessionId, IntervalMs?)`, `ProcessUnwatchParams(SessionId)`, `ProcessSnapshotNotification(SessionId, At, Processes, Ports)`; `enum PortProtocol { Tcp, Udp }` |
| approval | `ApprovalRequestParams(ApprovalId, SessionId, Tool, Input: JsonElement?, Description, TimeoutMs)`, `ApprovalRespondParams(ApprovalId, Decision)`; `enum ApprovalDecision { Allow, Deny, AllowForSession, AllowAlways }`, `enum ApprovalStatus { Pending, Resolved }` |
| files (R0.7) | `FilesTreeParams(ProjectPath, Depth?)`, `FilesTreeResult(Root, Entries: FileEntry[], Truncated)`, `FileEntry(Path, Kind, Size?, ModifiedAt?, Ignored)`, `FilesReadParams(ProjectPath, Path, MaxBytes?)`, `FilesReadResult(Path, Size, Binary, Content?, Encoding?, Truncated, Language?, Mime?)`, `FilesImageParams(ProjectPath, Path, MaxWidth?)`, `FilesImageResult(Mime, Base64, Width?, Height?)`, `FilesWatchParams(ProjectPath)`, `FilesUnwatchParams(ProjectPath)`, `FilesChangedNotification(ProjectPath, Paths)`; `enum FileKind { Dir, File }`, `enum FileEncoding { Utf8, Utf8Bom, Utf16, Latin1 }`; `static UnifiedDiff.Parse(patch) → GitDiffResult` |
| git (R0.7) | `GitStatusParams(ProjectPath)`, `GitStatusResult(Branch, Upstream?, Ahead, Behind, Changes: FileChange[])`, `FileChange(Path, Status, Staged, OldPath?)`, `GitDiffParams(ProjectPath, Path?, Staged, ContextLines?)`, `GitDiffResult(Files: FileDiff[], Additions, Deletions, Truncated)`, `FileDiff(OldPath?, NewPath?, Binary, Hunks: DiffHunk[])`, `DiffHunk(OldStart, OldCount, NewStart, NewCount, Lines: DiffLine[])`, `DiffLine(Kind, Text, OldNumber?, NewNumber?)`, `GitLogParams(ProjectPath, Limit?, Path?, Cursor?)`, `GitLogResult(Commits: CommitInfo[], NextCursor?)`, `CommitInfo(Hash, ShortHash, Parents, Author, AuthoredAt, Subject, Body?, Stats)`, `CommitStats(Additions, Deletions, Files)`, `GitShowParams(ProjectPath, Hash, Path?)`, `GitShowResult(Commit, Diff)`, `GitBranchesParams(ProjectPath)`, `GitBranchesResult(Current, Detached, Branches: BranchInfo[])`, `BranchInfo(Name, Upstream?, Ahead?, Behind?, Current, Tip, LastCommitAt?, Subject?)`; `enum FileStatus { Modified, Added, Deleted, Renamed, Copied, Untracked, Ignored, Unmerged }`, `enum DiffLineKind { Add, Del, Ctx, NoNewline }` |
| R0.8c | supervisor: `SupervisorStatusResult(Mode, Pid, Version, StartedAt, UptimeMs, DataDir, DbPath, SessionsLive, LogPath?)`, `SupervisorShutdownParams(GraceMs?)`, `SupervisorShutdownResult(ClosedSessions, ExitCode)`, `SupervisorRestartResult(RestartSupported, Reason?)`, `SupervisorLogsTailParams(Lines?)`, `SupervisorLogsTailResult(Lines)`; `enum SupervisorMode { Child, Standalone }`; storage: `StorageStatsResult(DbPath, DbSizeBytes, Sessions: StorageSessionsStats, Events, OldestEventAt?)`, `StorageSessionsStats(Live, Closed, Exited)`, `StoragePruneParams(OlderThanDays, DryRun)`, `StoragePruneResult(DeletedSessions, DeletedEvents, DryRun)`, `StorageExportParams(SessionId)`, `StorageExportResult(Path, Events)`, `StorageClearParams(Confirm)`, `StorageClearResult(DeletedSessions, DeletedEvents)`; usage: `AccountsUsageParams(AccountId, Refresh)`, `AccountsUsageResult(AccountId, FiveHour?, Weekly?, Source, FetchedAt?, Error?)`, `UsageWindow(UsedPct, ResetsAt?, Utilization?)`, `AccountsUsageChangedNotification(AccountId, Usage)`; `enum UsageSource { Oauth, Zai, None }` |
| события | абстрактный `SessionEvent(SessionId, Seq, At, Kind)` + по наследнику на kind: `TextDeltaEvent(Text)`, `ThinkingDeltaEvent(Text)`, `ThinkingEndEvent(DurationMs)`, `ToolStartEvent(ToolCallId, Name, Input)`, `ToolEndEvent(ToolCallId, Output, IsError, DurationMs, ExitCode?, Truncated?)`, `FileEditEvent(ToolCallId, Path, AddLines, DelLines, Diff)`, `CommandEvent(ToolCallId, Command, Cwd?)`, `ApprovalEvent(ApprovalId, Tool, Input, Description, Status, Decision?, Reason?)`, `UsageEvent(InputTokens, OutputTokens, CacheReadTokens?, CacheWriteTokens?, ContextUsedTokens?, ContextWindowTokens?)`, `ErrorEvent(Code?, Message, Recoverable, Detail?)`, `TurnEndEvent(DurationMs, StopReason)`, `CompactBoundaryEvent(Trigger, PreTokens?, PostTokens?, DurationMs?)`, `ProcessStateEvent(State, Pid?, ExitCode?, Reason?, StderrTail?)`, `SessionEndEvent(Reason)`; `enum ProcessState { Running, Exited }`, `enum SessionEndReason { Closed, ProcessExited, Error }`, `enum StopReason { EndTurn, MaxTokens, Interrupted, Error }`, `enum ApprovalReason { Timeout, Policy, Interrupted }`, `enum CompactTrigger { Manual, Auto }` |
| mcp (R0.8b) | `McpRegistryParams(Query?, Cursor?)`, `McpRegistryResult(Entries: McpRegistryEntry[], NextCursor?)`, `McpRegistryEntry(Id, Name, Description?, Repository?, Version?, Remotes?, Packages?, Tags?)`, `McpRepositoryInfo(Url, Source?)`, `McpRegistryRemote(Type, Url, Headers?)`, `McpRegistryHeader(Name, Description?, Value?, IsSecret?, IsRequired?)`, `McpRegistryPackage(Registry, Name, Version?, RuntimeHint?, RuntimeArguments?, PackageArguments?, EnvironmentVariables?)`, `McpRegistryArgument(Type, Name?, Value?, Variables?)`, `McpRegistryVariable(Name, Description?, Format?, IsSecret?)`, `McpServerSpec(Transport, Command?, Args?, Env?, Url?, Headers?)`, `McpAddParams(Name, Spec?, RegistryId?, RegistryVersion?, Env?, Headers?)`, `McpServerInfo(Id, Name, Transport, Enabled, Source, Command?, Args?, Env?, Url?, Headers?)`, `McpListResult(Servers)`, `McpUpdateParams(Id, Name?, Spec?)`, `McpIdParams(Id)`, `McpToggleParams(Id, Enabled?)`; `enum McpTransport { Stdio, Http, Sse }`, `enum McpSource { Registry, Manual }`, `enum McpPackageRegistry { Npm, Pypi, Oci }` |
| skills (R0.8b) | `SkillsRegistryParams(Query?)`, `SkillRegistryEntry[]` (результат `skills/registry`), `SkillRegistryEntry(Id, Name, Description?, Version?, Author?, Source?)`, `SkillInfo(Id, Name, Enabled, Description?, Version?, Source?, Path?)`, `SkillsListResult(Skills)`, `SkillIdParams(Id)`, `SkillsToggleParams(Id, Enabled?)` |

События сериализуются как union: `[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]` на `SessionEvent`, `[JsonDerivedType(typeof(TextDeltaEvent), "textDelta")]` на каждом наследнике. `SessionEvent` в `RpcMessage.Params` читается как `SessionEvent` (базовый тип) — source-gen сам подставит наследника по `kind`.

## 8. Соответствие харнесов: Claude Code stream-json и Codex app-server (АДР-001, АДР-007)

По одному нативному адаптеру на харнес; фабрика адаптеров — по имени харнеса каталога (`SessionManager`, composition root). Тот же `session/start`, та же модель событий (раздел 4), те же апрувы (раздел 5); различие — только в машинном режиме харнеса.

### 8.1 Claude Code stream-json

Только соответствие, детали адаптера — задача 4. Спека запуска: `claude --input-format stream-json --output-format stream-json --verbose --permission-prompt-tool stdio [--model M] [--permission-mode P] [--resume <harness_session_id>]`, cwd = `projectPath`, env = база + аккаунт (материализация) + `DISABLE_AUTOUPDATER=1`. `--resume` ставится по `resumeSessionId` (R0.5): id берётся из `session_id` init-сообщения прошлой сессии; проверено на 2.1.229 — init приходит с тем же `session_id`, контекст сохранён.

| Claude Code (stdout) | наш канал |
|---|---|
| `{"type":"system","subtype":"init", model, permissionMode, tools, slash_commands…}` | результат `session/start` (`model`, `permissionMode`, `cwd`, `capabilities`) |
| `assistant`-сообщение, блоки `text` (стриминг) | `textDelta` |
| `assistant`, блоки `thinking` | `thinkingDelta`, по `content_block_stop` → `thinkingEnd` |
| `assistant`, `tool_use` | `toolStart`; для `Bash` → + `command`; для `Edit`/`Write` — супервизор считает дифф → + `fileEdit` |
| `user`, `tool_result` | `toolEnd` (`isError`, `durationMs` по нашему таймингу, `exitCode` для команд) |
| `user` от нас с вложениями (stdin, R0.4) | `message.content` — массив блоков в порядке сообщения: текст реплики (если есть), затем на каждое вложение png/jpeg/gif/webp — `{"type":"image","source":{"type":"base64","media_type","data"}}`, текстовый файл — блок `text` «Файл <имя> (<путь>):⏎<содержимое>» (UTF-16 по BOM, иначе UTF-8; длиннее 1 МБ символов — обрезка с пометкой). Бинарное не-картинка (bmp, tiff, heic, exe) → -32602 `unsupportedAttachment` **до** начала хода. Форма сверена живьём на 2.1.229: картинка с подписью и без — обе приняты, ответ по содержимому |
| `result` (конец хода; `duration_ms`, `stop_reason`, `usage`, `modelUsage`) | `turnEnd` + `usage` (окно контекста — из init/модели) |
| control_request `can_use_tool` (`request_id`, `tool_name`, `input`) | `approval/request` → `approval/respond`; `allow*` → control_response `behavior: "allow"`, `deny` → `"deny"`; таймаут → `deny` |
| control_request `interrupt` | `session/interrupt` → `turnEnd` `stopReason: "interrupted"` |
| процесс умер, stderr | `processState` (`exited`, `exitCode`, `stderrTail`) + `sessionEnd` |

Адаптер Claude объявляет `capabilities`: `thinking`, `usage`, `fileEdit`, `command`, `approval`, `interrupt`, `resume` (R0.5 — не событие, а умение продолжить сессию: по нему супервизор пускает `resumeSessionId`), `slashCommands` (R0.6 — CLI исполняет `/compact`, `/cost`, `/model` из stdin без модели; проверено на 2.1.229). Дрейф флагов между версиями — проба при старте (АДР-001).

### 8.2 Codex app-server (R0.11a, пакет `@openai/codex@0.180.0`)

Спека запуска: `node <пакет>/bin/codex.js app-server` (лаунчер из `package.json` «bin» находит нативный бинарник платформенного пакета; `.bin\codex.cmd` — только маркер установки), cwd = `projectPath`, env = база + аккаунт (`CODEX_HOME` на наш каталог, ключ — `OPENAI_API_KEY` или `ZAI_API_KEY`). app-server — JSON-RPC 2.0 по stdio **без поля `jsonrpc`** (одна JSON-строка на сообщение, как у нас); адаптер шлёт `initialize` → `initialized` → `thread/start` (продолжение — `thread/resume {threadId}`) → на каждое сообщение `turn/start`. init завершается **ответом thread/start** (модель, фактическая политика прав, cwd, id нити — наш `harness_session_id`), без хода — поэтому первый промпт уходит следом, когда id нити известен. Проверено живьём 2026-12-26 (Z.ai, GLM-5.4): текст дельтами, thinking-дельты, `usage`, `turnEnd`, апрув команды (`pending` → `allow` → команда выполнена → `toolEnd exitCode 0`).

| Codex app-server | наш канал |
|---|---|
| ответ `thread/start`/`thread/resume` (`thread.id`, `model`, `cwd`, `approvalPolicy`, `sandbox.type`) | результат `session/start` (`model`, `cwd`, `permissionMode` ← policy+sandbox, `capabilities`); `harness_session_id` = `thread.id` |
| `turn/started` (`turn.id`) | запоминается для `turn/interrupt` |
| `item/agentMessage/delta` | `textDelta`; `item/completed agentMessage` без дельт — текст целиком |
| `item/reasoning/summaryTextDelta` · `textDelta` | `thinkingDelta`; `item/completed reasoning` → `thinkingEnd` |
| `item/started commandExecution` | `toolStart` (`shell`, `input {command, cwd}`) + `command`; `item/completed` → `toolEnd` (`aggregatedOutput`, `exitCode`, `durationMs`; `outputDelta` не пересылается) |
| `item/started fileChange` → `item/completed` со статусом `completed` | `toolStart` (`apply_patch`, `input {changes}`) → по файлу `fileEdit` (update — unified diff как есть, add/delete — собираем `LineDiff`) → `toolEnd`; declined/failed — без `fileEdit` |
| `item/* mcpToolCall`, `webSearch` | `toolStart` (`<server>/<tool>`, `arguments`) / (`web_search`) → `toolEnd` |
| `thread/tokenUsage/updated` (`tokenUsage.last`, `modelContextWindow`) | `usage` (`inputTokens` у OpenAI уже включает кэш; `contextUsedTokens` = input + output) |
| `turn/completed` (`turn.status`, `durationMs`, `error`) | `turnEnd`: `completed` → `endTurn`, `interrupted` → `interrupted`, `failed` → перед ним `error` (`code` — вариант `codexErrorInfo`, recoverable) и `stopReason: error` |
| `error` (`error.message`, `codexErrorInfo`) | `error` (recoverable: true) |
| `item/commandExecution/requestApproval`, `item/fileChange/requestApproval` (входящий запрос с `id`) | `approval` `pending` (`approvalId` = id запроса; `tool` `shell` / `apply_patch`, для правок `input.changes` из элемента) → `approval/request`; `approval/respond` → результат `{"decision": accept | acceptForSession | decline}` с тем же `id` (allow/allowForSession/allowAlways → accept / acceptForSession / acceptForSession) |
| `serverRequest/resolved`, конец хода, `turn/interrupt` → `turn/completed interrupted` | ожидающий апрув закрывается `resolved` (`reason`: policy / interrupted) |
| `item/tool/requestUserInput` и прочие входящие запросы | ответ ошибкой -32601 (experimentalApi не включаем) |
| `contextCompaction` | `compactBoundary {trigger: auto}` |
| `thread/*`, `hook/*`, `turn/plan/updated`, `rawResponse/*` | вне модели событий (план Codex — со стикером задач R0.6, позже) |
| процесс умер, stderr | `processState` (`exited`, `exitCode`, `stderrTail`) + `sessionEnd`; `HARNESS_START_FAILED` без хвоста несёт текст ошибки нити |

Режимы прав (один чип → два поля Codex): `default` → `untrusted` + `read-only`; `acceptEdits` → `on-request` + `workspace-write`; `plan` → `on-request` + `read-only`; `bypassPermissions` → `never` + `danger-full-access`; обратно — по `approvalPolicy` и `sandbox.type` из ответа (`never` → bypass, `untrusted` → default, иначе read-only → plan, запись → acceptEdits). В **запросе** `sandbox` — kebab-case (`read-only`), в **ответе** `sandbox.type` — camelCase (`readOnly`) — найдено живьём. Адаптер Codex объявляет `capabilities`: `thinking`, `usage`, `fileEdit`, `command`, `approval`, `interrupt`, `resume`; без `slashCommands` (у app-server их нет в stdin).

Аккаунт Codex (раздел 3): `kind: "apiKey"`, `harness: "codex"`, провайдер `openai` (встроенный) или `zai` (кастомный `model_providers.zai`, Responses-эндпоинт `https://api.z.ai/api/v1`, `env_key ZAI_API_KEY`, каталог `models.json` GLM); `anthropic` → `NOT_SUPPORTED {feature: "codex:anthropic"}` до авторутинга (`docs/references-2/autorouting.md`). Материализация — `docs/blocks.md`.

## 9. За горизонтом

«Перевод» сессии в **другой** харнес (`session/handoff` с иным `targetHarness` — Claude → Codex, R0.11b; тот же харнес — готово, R0.5c), `--fork-session`, несколько клиентов на сессию одновременно (в standalone — по одному за раз; remote control — отдельным роутером), `MessagePack` как второе значение `encoding`, работа с ветками/worktree, политика апрувов, ACP-харнесы (OpenCode, Qwen, Gemini), стоимость ($), `project/*`. Сделано и переехало в разделы: echo сообщений пользователя (3, R0.3b), очередь промптов (3, R0.4), имя от модели (3, R0.5c), `standalone` (1, R0.5b), Codex (8.2, R0.11a).

## 10. Хранилище (R0.5, АДР-006)

Наша база — источник правды о транскрипте (развилка 4 закрыта 2026-12-26); родное хранилище харнеса (`~/.claude/projects/*.jsonl`) — кэш, из него харнес берёт контекст при `--resume`.

- Файл: `%LOCALAPPDATA%\rharness-data\rharness.db` (SQLite, `Microsoft.Data.Sqlite`; каталог данных — `IPathProvider`, переживает обновление и удаление программы). Схема — `CREATE TABLE IF NOT EXISTS` версии 1, дальше — шаги миграций: шаг N поднимает базу с версии N−1 на N (`StorageSchema.Steps`, индекс = N−1), при открытии недостающие шаги применяются **по возрастанию** 1 → 2 → … → `CurrentVersion`, номер — `PRAGMA user_version` (сейчас 15). Номера закреплены за релизами (2 — R0.3a `projects`, 12 — задачи R0.6a, 13 — R0.3b `source`, 14 — R0.8b `mcp_servers (id, name UNIQUE, spec, enabled, created_at)`, 15 — R0.5c `title_manual`), версии 3–11 свободны (зарезервированы за другими релизами, шагов нет). База от более новой сборки не открывается. Навыки и конфиг MCP — не в базе: файлы в каталоге данных (раздел 12).
- `sessions(id, harness, account_id, project_path, title, model, permission_mode, state, created_at, last_event_at, harness_session_id, parent_session_id, exit_code, end_reason, source, title_manual)` — строка пишется после init (известны модель, права и `harness_session_id` — ключ будущего resume), дальше её обновляют события и `session/rename`. `source` (шаг 13) — null = запущена у нас (`live`), `imported` — пришла из `foreign/import`. `title_manual` (шаг 15, R0.5c) — 1, если имя поставил человек (`session/rename`): фоновый микрозапрос имени его не перезаписывает; продолжение (`resumeSessionId`) наследует имя и флаг; дочка переноса (`parent_session_id` = старая) получает имя «→ старое» сразу, модель не спрашивается.
- `projects(id, name, path UNIQUE COLLATE NOCASE, created_at, archived_at)` — R0.3: проекты сайдбара (`project/*`); `archived_at` — убран из списка (такой путь можно добавить снова — запись возвращается); `sessions.project_id` → `projects(id)` (`ON DELETE SET NULL`).
- `session_tasks(session_id, position, id, content, active_form, status, updated_at, source)` — задачи стикера (features 3.4, R0.6): весь список сессии перезаписывается при каждом изменении насосом, `position` — порядок харнеса, `source` — `todo`/`task`; читает `session/tasks` закрытой сессии и продолжение при resume (раздел 11).
- `events(session_id, seq, at, kind, json)` — каждое событие насоса (`json` — тот же конверт, что ушёл в канал; `kind` для выборок), первичный ключ `(session_id, seq)`. Время — ISO-8601 UTC строкой, перечисления — camelCase. Реплики человека (`userMessage`) пишутся насосом вместе с событиями харнеса — в общем порядке `seq`.
- Старт супервизора: всё, что осталось «живым» от прошлого процесса, помечается `exited` / `processExited` (7.4: сессии умирают вместе с супервизором — Job Object; продолжение — `resumeSessionId`). Развилка 9 закрыта в пользу этого варианта; detached-процессы не делаем.
- `session/list` = живые из памяти + строки хранилища, которых нет в памяти. Ошибка записи в базу не рвёт насос — сессия продолжает идти в канале, история обрывается.
- Импорт чужой сессии (R0.3b, `foreign/import`) — строка и события одной транзакцией (`IForeignSessionStore`): прежний импорт того же `harness_session_id` удаляется (события — каскадом, `foreign_keys=ON`), `foreign/forget` — удаляет строку с `source = imported` и её события.
- Администрирование (R0.8c, раздел 13): `storage/prune` удаляет строки с `state = exited`, у которых `COALESCE(last_event_at, created_at)` старше N дней (ISO-строки сравниваются как строки), `storage/clear` — все `state = exited`; события — каскадом, их число считаем до удаления. Счётчики `storage/stats` — тоже по `state` и `end_reason` (`closed` = `exited` с причиной `closed`). Миграция схемы не понадобилась — все выборки по существующим колонкам (версия осталась 13; слот 15 тогда был свободен — с R0.5c его занял `title_manual`).

## 11. Файлы и git (R0.7)

Виджеты «Файлы» и «Git» (features 3.5, 3.6) — минимум «как в VS Code» (`references-2/vscode.md`, таблица: дерево, просмотр текста и картинок, Changes / Staged, diff по клику, Timeline, ветки). Всё **только чтение**: stage, commit, checkout — не в этом релизе. Общее: `projectPath` — абсолютный путь к папке проекта (как в `session/start`), нет папки → `-32009`; `path` — относительный, с `/`, и должен оставаться внутри корня («..», абсолютный, симлинк/джанкшн наружу) → `-32602 {field:"path", reason:"outsideProject"}`. В репозитории `projectPath` может быть подкаталогом — тогда пути в статусе и диффе относительны ему, git работает от корня репозитория.

### files/* — дерево, чтение, картинки, слежение

| метод | params | result | ошибки |
|---|---|---|---|
| `files/tree` | `{projectPath, depth?}` — `depth` = 1 только прямые записи, null — всё дерево | `{root, entries: FileEntry[], truncated}` | `-32009` |
| `files/read` | `{projectPath, path, maxBytes?}` — по умолчанию 1 МБ, потолок 8 МБ | `FilesReadResult` | `-32022` нет файла, `-32602 isDirectory` |
| `files/image` | `{projectPath, path, maxWidth?}` — `maxWidth` принят, не действует (ресайз не делается) | `{mime, base64, width?, height?}` | `-32023` больше 10 МБ, `-32022` |
| `files/watch` | `{projectPath}` | `{}`; повторно — ничего | `-32009` |
| `files/unwatch` | `{projectPath}` | `{}`; не следили — тоже | |

`FileEntry`: `{path, kind: "dir" | "file", size?, modifiedAt?, ignored}` — путь с `/`, список отсортирован; `size` и `modifiedAt` только у файла. В git-репозитории список — как в `git status` (`git ls-files --cached --others --exclude-standard`): отслеживаемые и новые, проигнорированное — свёрнутыми каталогами (`node_modules/` одной записью с `ignored: true`), пустых каталогов нет; вне репозитория или без git — обход с пропуском `.git`, `bin`, `obj`, `node_modules`. Лимит 20 000 записей → `truncated: true`.

`FilesReadResult`: `{path, size, binary, content?, encoding?, truncated?, language?, mime?}`. Текст (`binary: false`): `content` — строка UTF-8, `encoding` — как файл лежит на диске (`utf8` · `utf8bom` · `utf16` · `latin1` — байты не сошлись как UTF-8, отданы один к одному), `language` — по расширению (`markdown`, `csharp`, …; null — неизвестно). Больше `maxBytes` → `truncated: true` (не ошибка), `size` — полный размер файла. Бинарный (NUL в первых 8 КБ; BOM UTF-16 — текст): `binary: true`, без `content`, с `mime` и `size`.

`files/image`: PNG, JPEG, GIF, BMP, WebP, ICO — размеры из заголовков, без декодирования; остальное — `width`/`height` null, `mime` по расширению. Лимит 10 МБ → `-32023 {path, size, maxBytes}` — по каналу такие не ходят.

`files/changed` — уведомление супервизора после `files/watch`: `{projectPath, paths}` — что поменялось с прошлого уведомления (окно слияния 300 мс), пути с `/`. Пустой `paths` — изменений больше 500, дешевле перечитать дерево. Изменения внутри `bin`/`obj`/`node_modules` и служебные файлы `.git` отсеяны, кроме `.git/index`, `.git/HEAD`, `.git/refs` — по ним виджет git понимает, что статус устарел. Слежение — по одному на проект до `files/unwatch` или конца канала; в простое CPU 0.

### git/* — статус, дифф до коммита, история, ветки

git ищется в PATH на каждый вызов и запускается через Job Object: таймаут 10 с, вывод усекается на 4 МБ (`truncated: true` в результате), окружение `LC_ALL=C` (сообщения по-английски — по ним распознаём «не репозиторий») и `GIT_OPTIONAL_LOCKS=0` (ничего не блокируем, fetch не делаем). Папка не в репозитории → `-32021 {reason:"notARepository", projectPath}`; git не найден → `-32020 {reason:"gitNotFound"}` (виджет объясняет, как поставить); git вышел с ошибкой (неизвестный хеш, битый индекс) или не успел → `-32024 {args, exitCode?, stderr, timedOut?}` (`stderr` — хвост до 2000 символов).

| метод | params | result |
|---|---|---|
| `git/status` | `{projectPath}` | `{branch, upstream?, ahead, behind, changes: FileChange[]}` |
| `git/diff` | `{projectPath, path?, staged?, contextLines?}` — `staged` = индекс против HEAD, иначе рабочая копия против индекса; `contextLines` по умолчанию 3, 0 — только изменённые строки | `GitDiffResult` |
| `git/log` | `{projectPath, limit?, path?, cursor?}` — `limit` по умолчанию 50, не больше 1000; `cursor` — `nextCursor` прошлой страницы | `{commits: CommitInfo[], nextCursor?}` |
| `git/show` | `{projectPath, hash, path?}` — `hash` только hex (короткий или полный); имена вроде `HEAD` не принимаются | `{commit: CommitInfo, diff: GitDiffResult}` |
| `git/branches` | `{projectPath}` | `{current, detached, branches: BranchInfo[]}` |

`FileChange`: `{path, status, staged, oldPath?}` — из `git status --porcelain=v1 -z -b`. `status`: `modified` (M, T) · `added` · `deleted` · `renamed` (со `oldPath`) · `copied` · `untracked` (?) · `ignored` (!) · `unmerged` (конфликт). Файл с правками в индексе и на диске приходит дважды — `staged: true` и `false`, как списки Changes / Staged Changes в VS Code. `branch` = `HEAD` при отделённом HEAD; `ahead`/`behind` — по состоянию на последний fetch.

`GitDiffResult`: `{files: FileDiff[], additions, deletions, truncated?}`. `FileDiff`: `{oldPath?, newPath?, binary, hunks: DiffHunk[]}` — `oldPath` null — файл новый, `newPath` null — удалён; `DiffHunk`: `{oldStart, oldCount, newStart, newCount, lines: DiffLine[]}`; `DiffLine`: `{kind: "add" | "del" | "ctx" | "noNewline", text, oldNumber?, newNumber?}` — текст без маркера, номер строки в старой/новой версии (нет номера — строке его не положено). **Тот же DTO, что дифф события `fileEdit`**: там `diff` — строка unified diff (адаптер собирает её из «старый текст → новый текст»), `UnifiedDiff.Parse` в `Protocol` разбирает её в те же `FileDiff[]` — виджет диффа строит модель одним кодом для транскрипта и для виджета Git. Некоммитнутый файл `git diff` не показывает — при запросе по одному такому файлу отдаём «всё добавлено» (до 1 МБ текста); бинарный — одну запись `binary: true` без хунков.

`CommitInfo`: `{hash, shortHash, parents: string[], author, authoredAt, subject, body?, stats: {additions, deletions, files}}` — статистика по первому родителю (для слияния — относительно первой ветки; корневой коммит — всё добавлено). Страница `git/log` — новые сверху; `nextCursor` — хеш последнего коммита страницы, если она заполнена и коммит не корневой; следующая страница — все родители курсора и их предки (`cursor^@`), т.е. строго старше курсора. `path` — история только этого файла/каталога (в `git/show` — только его часть диффа). Свежий репозиторий без коммитов → пустой список, не ошибка.

`BranchInfo`: `{name, upstream?, ahead?, behind?, current, tip, lastCommitAt?, subject?}` — из `git for-each-ref refs/heads`, локальные, по имени. `ahead`/`behind` — числа при живом upstream (в синхроне 0/0); null — upstream нет или он `[gone]` (настроен, но ссылки в репозитории уже нет). При отделённом HEAD `current` = `HEAD`, `detached: true`, ни одна ветка не `current`.

```json
→ {"jsonrpc":"2.0","id":7,"method":"git/status","params":{"projectPath":"C:\\work\\app"}}
← {"jsonrpc":"2.0","id":7,"result":{"branch":"main","upstream":"origin/main","ahead":1,"behind":0,"changes":[{"path":"src/App.cs","status":"modified","staged":false},{"path":"README.md","status":"renamed","staged":true,"oldPath":"README.txt"}]}}
→ {"jsonrpc":"2.0","id":8,"method":"git/diff","params":{"projectPath":"C:\\work\\app","path":"src/App.cs"}}
← {"jsonrpc":"2.0","id":8,"result":{"files":[{"oldPath":"src/App.cs","newPath":"src/App.cs","binary":false,"hunks":[{"oldStart":2,"oldCount":2,"newStart":2,"newCount":2,"lines":[{"kind":"ctx","text":"using A;","oldNumber":2,"newNumber":2},{"kind":"del","text":"old();","oldNumber":3},{"kind":"add","text":"new();","newNumber":3}]}]}],"additions":1,"deletions":1}}
← {"jsonrpc":"2.0","method":"files/changed","params":{"projectPath":"C:\\work\\app","paths":["src/App.cs",".git/index"]}}
```

? решение дочки: (1) для картинок больше 10 МБ своя ошибка `-32023 FILE_TOO_LARGE` вместо `-32602 {reason:"tooLarge"}` — по коду виджет выбирает текст, не разбирая `data`; (2) `git/diff` и `fileEdit` — один DTO через `UnifiedDiff.Parse`, строка `diff` в событии не менялась (её уже показывает транскрипт); (3) `git/log` листает `cursor^@` — строго старше курсора, после корневого коммита страниц нет; (4) `hash`/`cursor` — только hex: в аргументы git нельзя пропустить своё `--option`.
## 12. Задачи, команды, процессы и порты (R0.6)

Виджеты панели сессии (features 3.4 задачи-стикер, 3.10 команды, 3.8 процессы и порты). Всё проверено живьём на Claude Code 2.1.229 (`--harness-exe claude.exe`); что не подтвердилось — отмечено.

### Задачи стикера

Задачи ведёт сам харнес инструментами; супервизор играет ленту событий сессии и держит состояние в памяти (`SessionTaskTracker`) и в таблице `session_tasks` (раздел 10) — закрытая сессия открывается со стикером. Инструменты (references-2/tasks-and-sessions.md):

| инструмент | что делает трекер |
|---|---|
| `TodoWrite {todos:[{content, status, activeForm?}]}` | весь список целиком, id — номер строки; источник `source: "todo"` (старые модели; в 2.1.229 возвращается только с `CLAUDE_CODE_ENABLE_TASKS=0`) |
| `TaskCreate {subject, description?, activeForm?}` | задача появляется **после** `toolEnd` — id только в тексте результата «Task #N created successfully: …»; без текста вида `#N` id синтетический `c<toolCallId>`; статус `pending`; ошибка результата — задача не добавляется |
| `TaskUpdate {taskId, status?, subject?, activeForm?}` | статус (`pending` · `in_progress` · `completed`), текст, подсказка; `status: "deleted"` удаляет; незнакомый id — пропуск |
| `TaskList` | результат-JSON (`{"tasks":[…]}` / массив) — снимок: обновляет известные, добавляет новые; человекочитаемая таблица не разбирается |

Спека запуска Claude ставит `CLAUDE_CODE_ENABLE_TODO_TOOLS=1` — иначе Task*-инструменты достаются только старым моделям (проверено). Источник `source: "task"` — как только прозвучал любой Task*-инструмент.

| метод | params | result |
|---|---|---|
| `session/tasks` | `{sessionId}` | `{tasks: SessionTask[], updatedAt?, source?}` — живой сессии из памяти, закрытой — из хранилища; задач не было — `tasks: []`, `updatedAt`/`source` отсутствуют |

`SessionTask {id, content, status: "pending"|"inProgress"|"completed", updatedAt, activeForm?}` — `content` это `content` (TodoWrite) или `subject` (Task*), `updatedAt` — момент последнего изменения задачи. `updatedAt` результата — максимум по строкам. Продолжение (`resumeSessionId`) наследует список родителя — у харнеса при `--resume` те же id задач.

Уведомление `session/tasksChanged {sessionId}` — после каждого изменения списка (события `toolStart`/`toolEnd` задач, дошедшие до канала); за свежим списком — `session/tasks`. Живьём: 3× `TaskCreate` → 3 уведомления, `TaskUpdate completed` / `in_progress` → ещё два; `session/tasks` отдал `1 completed`, `2 inProgress`, `3 pending`, `source: "task"`.

```json
{"jsonrpc":"2.0","id":5,"method":"session/tasks","params":{"sessionId":"s_3c2dcf3a2e93"}}
{"jsonrpc":"2.0","id":5,"result":{"tasks":[{"id":"1","content":"Первая","status":"completed","updatedAt":"2026-12-26T09:35:00.829Z"},{"id":"2","content":"Вторая","status":"inProgress","updatedAt":"2026-12-26T09:35:01.491Z"}],"updatedAt":"2026-12-26T09:35:01.491Z","source":"task"}}
{"jsonrpc":"2.0","method":"session/tasksChanged","params":{"sessionId":"s_3c2dcf3a2e93"}}
```

? решение дочки: `TaskUpdate` применяется по `toolStart` (аргументы известны сразу), `TaskCreate` — только по `toolEnd` (id в результате); `TaskList` без JSON игнорируется — таблицу не парсим. Оболочке считать ✓/◌/○ сама: завершённые остаются в списке.

### Команды сессии (меню «⋯»)

| метод | params | result |
|---|---|---|
| `session/commands` | `{sessionId}` | `{commands: SessionCommandInfo[]}` — по capabilities адаптера, в порядке меню |
| `session/command` | `{sessionId, command, args?}` | `{}` — выполнение; эффект — событиями |

`SessionCommandInfo {id, title, kind: "method"|"slash", args?}` — `args` — подсказка аргумента (`instructions`, `model`); тот же список идёт `commands` в результате `session/start`. Состав:

| id | kind | cap | что делает |
|---|---|---|---|
| `interrupt` | method | `interrupt` | то же, что `session/interrupt` |
| `compact` | slash | `slashCommands` | `/compact [instructions]` харнесу сообщением → событие `compactBoundary` (`trigger: "manual"`, pre/post tokens, `durationMs`) |
| `context` | slash | `slashCommands` | `/context` — текст ответа ассистента (модель исполняет встроенную команду) |
| `cost` | slash | `slashCommands` | `/cost` — CLI исполняет сам, без модели: живьём `textDelta` с таблицей стоимости, `usage` всеми нулями (`contextWindowTokens` из init), `turnEnd` за 17 мс, `num_turns: 0` |
| `model` | slash | `slashCommands` | `/model [name]` — CLI меняет модель и шлёт init с ней; наш `session/list` модель пока не обновляет |
| `rename` | method | — | только через `session/rename` (`session/command` → `NOT_SUPPORTED {feature: "command:rename"}`) |
| `resume` | method | `resume` | только через `session/start` с `resumeSessionId` (`NOT_SUPPORTED {feature: "command:resume"}`) |

Slash-команда — обычный ход: пока ход идёт → `SESSION_BUSY`; ответ — событиями (`textDelta`, при `/compact` ещё `compactBoundary`). `command` не из списка сессии → -32602 `{field: "command", reason: "unknown"}`; харнес без `slashCommands` → `NOT_SUPPORTED {feature: "slashCommands"}`; `args` длиннее 2000 → -32602. `/clear` в меню нет: новая сессия — действие оболочки. `/cost` после `/compact` живьём повторил таблицу стоимости текстом — так CLI и делает; отдельного события для `/cost`/`/context` нет и не выдумываем.

### Процессы и порты

Дерево одной сессии — процесс харнеса и все его потомки по `th32ParentProcessID` (ToolHelp): bash-обёртки, PowerShell, dev-серверы, git; родительство сверяется по времени старта (ребёнок не старше родителя — иначе чужой процесс с переиспользованным pid). Порты — `GetExtendedTcpTable`/`GetExtendedUdpTable` (TCP только LISTEN, UDP — привязки), только владельцы из деревьев. Только Windows: иначе `NOT_SUPPORTED`.

| метод | params | result |
|---|---|---|
| `process/list` | `{sessionId?}` | `{processes: ProcessInfo[]}` — плоский список (дерево строит оболочка по `parentPid`); без `sessionId` — все живые сессии, каждая строка несёт `sessionId` |
| `ports/list` | `{sessionId?}` | `{ports: PortInfo[]}` |
| `process/watch` | `{sessionId, intervalMs?}` | `{}` — снимки уведомлениями `process/snapshot` каждые `intervalMs` (минимум 1000, по умолчанию 2000, максимум 60000 — значения вне диапазона обрезаются); повторный вызов меняет интервал |
| `process/unwatch` | `{sessionId}` | `{}` — идемпотентно |

`ProcessInfo {pid, parentPid?, name, sessionId, startTime?, cpuMs?, workingSetMb?}`: `name` — имя exe как в таблице процессов (`claude.exe`, `bash.exe`, `PING.EXE` — регистр как у файла); `parentPid` — родитель по ОС (у корня это супервизор); `startTime` (UTC) null, если ОС не дала (процесс ушёл); `workingSetMb` — рабочий набор с одним знаком; `cpuMs` — прирост процессорного времени за окно 10 с по двум замерам: первый замер null, дальше — разница с самым старым замером в окне (при подписке с интервалом 2 с — стабильная «цифра за ~10 с»; разовые вызовы делят окно между собой). `PortInfo {protocol: "tcp"|"udp", address, port, pid, sessionId, name?}` — `address` как у ОС (`0.0.0.0`, `127.0.0.1`, `::`, `::1`), `name` — имя процесса-владельца.

Уведомление `process/snapshot {sessionId, at, processes, ports}` — тот же состав, что разовые методы. Подписка гаснет сама при смерти харнеса (оболочка узнаёт из `processState`/`sessionEnd`), `process/unwatch`, закрытии сессии и обрыве канала; без подписок в супервизоре нет ни одного таймера (бюджет АДР-004). Ошибка: `sessionId` незнакомый → `SESSION_NOT_FOUND`; процесс умер → `PROCESS_DIED`. До первого `processState` опубликованной сессии методы ждут его (насос применяет событие асинхронно).

Живьём (сессия с `claude.exe` 44128, агент запустил `Start-Sleep 40` и `node http.createServer().listen(18765)`):

```json
{"processes":[{"pid":44128,"parentPid":51580,"name":"claude.exe","sessionId":"s_3c2dcf3a2e93","startTime":"2026-12-26T09:34:53.218Z","workingSetMb":368.9},{"pid":14376,"parentPid":44128,"name":"conhost.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":9.7},{"pid":41976,"parentPid":44128,"name":"bash.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":7},{"pid":35572,"parentPid":41976,"name":"bash.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":12.5},{"pid":44252,"parentPid":35572,"name":"bash.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":10.1},{"pid":32956,"parentPid":44252,"name":"powershell.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":72.5},{"pid":38332,"parentPid":732,"name":"bash.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":10.1},{"pid":33364,"parentPid":38332,"name":"node.exe","sessionId":"s_3c2dcf3a2e93","workingSetMb":56.3}]}
{"ports":[{"protocol":"tcp","address":"0.0.0.0","port":18765,"pid":33364,"sessionId":"s_3c2dcf3a2e93","name":"node.exe"},{"protocol":"tcp","address":"::","port":18765,"pid":33364,"sessionId":"s_3c2dcf3a2e93","name":"node.exe"}]}
```

Второй снимок подписки: `cpuMs` claude.exe 93 за окно, у детей 0. Git Bash оборачивает каждую команду в два `bash.exe` + `conhost.exe` — это дерево харнеса, а не наши артефакты.

? решение дочки: `process/list` — плоский список с `sessionId` в строке (а не `{sessions:[{sessionId, processes}]}`): оболочке всё равно строить дерево по `parentPid`, а фильтр по сессии — одна проверка. Интервал подписки обрезается, а не отвергается — оболочке не нужно ветвление на ошибку.

## 13. Жизненный цикл, хранение и лимиты (R0.8c)

Страница «О супервизоре», вкладка «Архив и хранение» и виджет лимитов (features 4.37, 4.39, 1.24). Всё — инициатива оболочки; уведомление одно — `accounts/usageChanged`. Секреты канал не пересекают: ключи и OAuth-токен уходят только в заголовки HTTP-запросов супервизора к провайдеру.

### supervisor/* — статус, выход, перезапуск, хвост лога

| метод | params | result | ошибки |
|---|---|---|---|
| `supervisor/status` | `{}` | `{mode: "child"|"standalone", pid, version, startedAt, uptimeMs, dataDir, dbPath, sessionsLive, logPath?}` — `version` тот же, что в `initialize.supervisorVersion`; `mode` — транспорт супервизора (раздел 1: stdio потомка или пара пайпов standalone, R0.5b); `logPath` null — лог только в stderr, его читает оболочка | — |
| `supervisor/shutdown` | `{graceMs?}` | `{closedSessions, exitCode}` — закрывает все сессии как `session/close` (kill-tree; события `processState(exited)` + `sessionEnd(closed)` уходят в канал **до** ответа), ждёт до `graceMs` (по умолчанию 5000), ставит сигнал выхода: хост перестаёт читать stdin, ответ уходит, процесс заканчивается с кодом 0 — оболочка видит тот же EOF на stdout, что и после закрытия stdin | `INVALID_PARAMS` (`graceMs` < 0 → `negative`) |
| `supervisor/restart` | `{}` | `{restartSupported: false, reason: "child mode — оболочка перезапускает супервизор"}` — в child-режиме супервизор сам себя не перезапускает: оболочка закрывает канал (`shutdown`) и спавнит заново | — |
| `supervisor/logs/tail` | `{lines?}` | `{lines: string[]}` — последние строки stderr супервизора из кольцевого буфера в памяти (2000 строк; протокол в stderr не пишет, поэтому там только диагностика); по умолчанию 200, как `tail -n 200` | `INVALID_PARAMS` (`lines` вне 1–2000 → `outOfRange`) |

### storage/* — архив и хранение

База транскриптов — раздел 10. Ни один метод не трогает живые сессии (`state` не `exited` — процесс ещё может идти).

| метод | params | result | ошибки |
|---|---|---|---|
| `storage/stats` | `{}` | `{dbPath, dbSizeBytes, sessions: {live, closed, exited}, events, oldestEventAt?}` — размер файла базы плюс WAL; `closed` — закрытые через `session/close`, `exited` — умершие и импортированные без причины; `oldestEventAt` null — база пуста | — |
| `storage/prune` | `{olderThanDays, dryRun?}` | `{deletedSessions, deletedEvents, dryRun}` — закрытые/умершие (в том числе импортированные), у которых последнее событие (или создание) старше N дней; события каскадом; `dryRun` — только посчитать | `INVALID_PARAMS` (`olderThanDays` вне 1–3650 → `outOfRange`) |
| `storage/export` | `{sessionId}` | `{path, events}` — файл `exports\<id>-<дата>.jsonl` в каталоге данных: первая строка `{"type":"session","exportedAt","session": SessionInfo}` (как в `session/list`), дальше — конверты событий ровно как в базе и канале, по `seq`; каждая строка — JSON-объект, читается `RpcFraming` построчно | `SESSION_NOT_FOUND`, `INVALID_PARAMS` (`sessionId`) |
| `storage/vacuum` | `{}` | `{}` — `VACUUM`: перестроить файл после удалений; новый размер — в `storage/stats` | — |
| `storage/clear` | `{confirm: true}` | `{deletedSessions, deletedEvents}` — всё, кроме живых | `INVALID_PARAMS` (`confirm` не `true` → `notConfirmed`) |

### accounts/usage — лимиты плана

`{accountId, refresh?}` → `{accountId, fiveHour?: {usedPct, resetsAt?, utilization?}, weekly?: {…}, source: "zai"|"oauth"|"none", fetchedAt?, error?}`. `usedPct` 0–100 — наша цифра; `utilization` — их собственная, когда отличается (Z.ai округляет вниз); `resetsAt` — когда окно сбросится, UTC; `fetchedAt` — когда спросили провайдера; `error` — почему лимитов нет (сеть, 401, протухший токен), человекочитаемо и без секретов.

| аккаунт | source | куда ходит супервизор |
|---|---|---|
| apiKey с `provider: zai` (стандартный или свой base URL на `api.z.ai` / `open.bigmodel.cn`) | `zai` | `GET <origin>/api/monitor/usage/quota/limit`, `Authorization: Bearer <ключ>`; origin — схема и хост base URL аккаунта |
| native `claude:oauth` и именованный native | `oauth` | `GET https://api.anthropic.com/api/oauth/usage`, `Authorization: Bearer <accessToken>`, `anthropic-beta: oauth-2025-04-20`, `User-Agent: claude-code/<версия из каталога>` (без него — агрессивный rate limit). Токен читается из `~/.claude/.credentials.json` (`claudeAiOauth.accessToken`) **только** при явном запросе, только чтение, в лог — никогда; протухший (`expiresAt` в прошлом) — запроса нет, `error` «откройте Claude Code»: refresh-токен одноразовый, его тратит только сам Claude Code |
| native `claude:apiKey` из env, если `ANTHROPIC_BASE_URL` на Z.ai / Zhipu | `zai` | как для apiKey zai, с ключом из `ANTHROPIC_API_KEY` / `ANTHROPIC_AUTH_TOKEN` |
| apiKey с `provider: anthropic` / `openai`, native-ключ с иным адресом | `none` | никуда: окон нет, `fetchedAt` и `error` пусты (окна видит только сам харнес — из заголовков `anthropic-ratelimit-*`) |

Кэш 5 минут (неудача кэшируется тоже — при лежащей сети не дёргаем провайдера на каждый кадр виджета); `refresh: true` — мимо кэша. Смена ключа или base URL и удаление аккаунта (`accounts/update|delete`) сбрасывают кэш.

Уведомление `accounts/usageChanged`: `{accountId, usage}` — фоновый опрос супервизора каждые 10 минут, `refresh` (мимо кэша), пока у аккаунта есть живая сессия **и** о нём хотя бы раз спросили `accounts/usage`. Ошибка опроса — тоже результат (`error` внутри `usage`).

Реальные форматы (Z.ai проверен живьём 2026-12-26; OAuth — по ресерчу, на машине проверки OAuth-входа нет; ресерч — `references-2/limits.md`):

- Z.ai `quota/limit`: `{"code":200,"msg":"Operation successful","data":{"limits":[{"type":"CREDIT_LIMIT","unit":3,"number":5,"usage":28000,"currentValue":4596,"remaining":23403,"percentage":16,"nextResetTime":1798289070108},{"type":"CREDIT_LIMIT","unit":6,"number":1,"usage":140000,"currentValue":32633,"remaining":107366,"percentage":23,"nextResetTime":1798837157999}],"level":"max"},"success":true}` — окно узнаём по `unit`×`number` (3 = час × 5 → «5 часов»; 6 = неделя), не по `type` (был `TOKENS_LIMIT`, стал `CREDIT_LIMIT`); `usage` — лимит, `currentValue` — израсходовано, `usedPct = 100·currentValue/usage`; `nextResetTime` — epoch мс. Работает и с `Bearer`, и с сырым `Authorization` (как в плагине glm-plan-usage) — шлём Bearer.
- Claude OAuth `/api/oauth/usage`: `{"five_hour":{"utilization":33.0,"resets_at":"2026-04-11T07:00:00.528743+00:00"},"seven_day":{…}}` — `utilization` уже проценты, окно может быть `null`.

```json
→ {"jsonrpc":"2.0","id":7,"method":"supervisor/status"}
← {"jsonrpc":"2.0","id":7,"result":{"mode":"child","pid":21400,"version":"0.2.0","startedAt":"2026-12-26T09:44:53.995Z","uptimeMs":46041,"dataDir":"C:\\Users\\t\\AppData\\Local\\Temp\\rh","dbPath":"C:\\Users\\t\\AppData\\Local\\Temp\\rh\\rharness.db","sessionsLive":1}}
→ {"jsonrpc":"2.0","id":8,"method":"accounts/usage","params":{"accountId":"acc_b0f0e1c70aac"}}
← {"jsonrpc":"2.0","id":8,"result":{"accountId":"acc_b0f0e1c70aac","fiveHour":{"usedPct":43.9,"resetsAt":"2026-12-26T12:44:30.108Z","utilization":43},"weekly":{"usedPct":28.8,"resetsAt":"2027-01-01T20:59:17.999Z","utilization":28},"source":"zai","fetchedAt":"2026-12-26T09:46:00.672Z"}}
→ {"jsonrpc":"2.0","id":9,"method":"storage/export","params":{"sessionId":"s_04100228186f"}}
← {"jsonrpc":"2.0","id":9,"result":{"path":"C:\\Users\\t\\AppData\\Local\\Temp\\rh\\exports\\s_04100228186f-2026-12-26.jsonl","events":7}}
→ {"jsonrpc":"2.0","id":10,"method":"supervisor/shutdown","params":{"graceMs":5000}}
← {"jsonrpc":"2.0","id":10,"result":{"closedSessions":1,"exitCode":0}}   ← затем процесс выходит с кодом 0
```

? решение дочки: (1) `supervisor/shutdown` закрывает сессии через освобождение менеджера — то же kill-tree, что `session/close`, иного способа попросить харнес выйти в канале нет; `graceMs` — потолок ожидания, не «мягкое» завершение: не закрывшиеся за него процессы добьёт Job Object при смерти супервизора. (2) Один `ShutdownSignal` на процесс — его знают `RpcHost` и `SupervisorLifecycle`; после сигнала stdin не читается, ответ на `shutdown` уходит первым, чтение, оставшееся висеть на трубе, умирает вместе с процессом. (3) `storage/prune` отбирает только по `state = exited` и `COALESCE(last_event_at, created_at)` — колонки `archived_at`/`projects` другого релиза не нужны, миграция схемы не понадобилась (версия 13, слот 15 свободен). (4) Экспорт — JSONL без обёртки `jsonrpc`: первая строка `type: session`, дальше конверты событий как в базе; каждая строка — объект, `RpcFraming.DecodeAll` читает. (5) `storage/clear` требует `confirm: true` — иначе `-32602 {field:"confirm", reason:"notConfirmed"}`; `storage/vacuum` возвращает `{}`, размер — потом в `stats`. (6) Лимиты: `usedPct` считаем сами (`100·currentValue/usage`, точнее их `percentage`), их цифру отдаём в `utilization` при расхождении ≥ 0,5; native-ключ из env с `ANTHROPIC_BASE_URL` на Z.ai — тоже источник `zai` (иначе на машине владельца виджет был бы пуст). (7) Фоновый опрос — только «живые ∩ спрошенные» аккаунты: REST подписки Claude троттлится (~5 запросов на токен), 10 минут — безопасный интервал для обоих провайдеров. (8) Протухший OAuth access-токен — не ошибка аккаунта и не запрос: refresh одноразовый, потратив его, мы бы сломали вход хозяину. (9) Кэш лимитов хранит и неудачу: лежащая сеть не должна превращать каждый кадр виджета в запрос. (10) Новых кодов ошибок нет; в фасаде клиента `supervisor/*` — `SupervisorClient.Lifecycle` (имя `Supervisor` занято ответом `initialize`).

## 14. Реестры MCP-серверов и навыков (R0.8b)

Два реестра супервизора: **публичный реестр MCP** (прокси на `registry.modelcontextprotocol.io`) и **свой реестр серверов** (таблица `mcp_servers`, схема 14); **индекс навыков** (по умолчанию skills.sh, источник настраивается) и **установленные навыки** (каталог данных). Оба материализуются в сессию Claude Code флагами командной строки — только пока есть включённое; без блоков методы отвечают `-32014`.

### mcp/* — публичный реестр и свои серверы

| метод | params | result | ошибки |
|---|---|---|---|
| `mcp/registry` | `{query?, cursor?}` | `{entries: McpRegistryEntry[], nextCursor?}` | -32040 |
| `mcp/list` | `{}` | `{servers: McpServerInfo[]}` | |
| `mcp/add` | `{name, spec?, registryId?, registryVersion?, env?, headers?}` | `McpServerInfo` | -32602 (`name`, `spec`, `spec.command`, `spec.url`), -32040, -32041, -32042 |
| `mcp/update` | `{id, name?, spec?}` | `McpServerInfo` | -32602, -32041, -32042 |
| `mcp/remove` | `{id}` | `{}` | -32602, -32041 |
| `mcp/toggle` | `{id, enabled}` | `McpServerInfo` | -32602 (`id`, `enabled`), -32041 |

`mcp/registry` — прокси поиска: `GET https://registry.modelcontextprotocol.io/v0/servers?limit=30&version=latest&search=…&cursor=…` с `accept: application/json`, таймаут 10 с, кэш страницы 5 минут. Запись — формат server.json: `id` — уникальное имя (`io.github.upstash/context7`), `name` — `title` (нет — имя), `repository{url, source}`, `version`, `remotes[]{type: streamable-http | sse, url, headers[]{name, description?, value?, isSecret?, isRequired?}}`, `packages[]{registry: npm | pypi | oci, name, version?, runtimeHint?, runtimeArguments[]{type, name?, value?, variables?}, packageArguments[], environmentVariables[]{name, description?, format?, isSecret?}}`, `tags?`. Пакеты с иным `registryType` (mcpb, nuget) пропускаются. Сырой ответ реестра (живой, 2026-12-26, обрезано до одной записи):

```
{"servers":[{"server":{"$schema":"https://static.modelcontextprotocol.io/schemas/2025-10-17/server.schema.json","name":"io.github.upstash/context7","title":"Context7","description":"Up-to-date code docs for any prompt","repository":{"url":"https://github.com/upstash/context7","source":"github"},"version":"1.0.0","packages":[{"registryType":"npm","identifier":"@upstash/context7-mcp","version":"1.0.25","transport":{"type":"stdio"},"environmentVariables":[{"description":"API key for authentication","format":"string","isSecret":true,"name":"CONTEXT7_API_KEY"}]}]},"_meta":{"io.modelcontextprotocol.registry/official":{"status":"active"}}}],"metadata":{"nextCursor":"io.github.upstash/context7:1.0.0","count":2}}
```

`mcp/add` — два пути: готовый `spec` (source = `manual`) либо `registryId` + `registryVersion` (source = `registry`): тогда супервизор берёт запись `GET /v0/servers/{id}/versions/{version}` (имя кодируется, `latest` допустим; 404 → -32041) и собирает спецификацию: `packages[0]` → stdio `npx -y name@version` (npm), `uvx name==version` (pypi), `docker run -i --rm [runtimeArguments] image [packageArguments]` (oci; `{var}` подставляется из `env`, именованный аргумент с незаполненной переменной пропускается); иначе `remotes[0]` → `http` (`streamable-http`) или `sse`; нет ни того, ни другого → -32042 `noTransport`. Значения `env` и `headers` — секреты: лежат в `ISecretStore` (DPAPI, `secrets\mcp_….bin`), в `mcp/list` и ответах — маски `SecretMask` (`sk-…6789`, короче 8 символов — `…`), ключи видны. Имя сервера — ключ `mcpServers`: буквы, цифры, `_`, `-`, до 64; имена встроенных серверов Claude Code (`workspace`, `claude-in-chrome`, `computer-use`) заняты (-32602 `name: invalid`). `mcp/update` с `spec` заменяет секреты целиком, происхождение (реестр) сохраняет.

`McpServerInfo`: `{id, name, transport: stdio | http | sse, enabled, source: registry | manual, command?, args?, env?, url?, headers?}` — `env` только у stdio, `headers` только у удалённого, значения масками.

**Материализация MCP.** Файл `%LOCALAPPDATA%\rharness-data\mcp\config.json` пересобирается из включённых серверов при каждом изменении и на старте (нет включённых — файл удаляется): `{"mcpServers": {name: {command, args, env} | {type: "http" | "sse", url, headers}}}` — формат `.mcp.json`, секреты подставляются значениями. `session/start` добавляет `--mcp-config <путь>` (после `--setting-sources project`, до `-p`) только пока есть включённый сервер; `--strict-mcp-config` не ставим — серверы пользователя из его настроек остаются в силе. Живая проверка (CLI 2.1.229): `system/init.mcp_servers` перечисляет наши серверы по именам (`ctx` из реестра — `connected`, их инструменты видны модели).

### skills/* — индекс и установленные навыки

| метод | params | result | ошибки |
|---|---|---|---|
| `skills/registry` | `{query?}` | `SkillRegistryEntry[]` (массив) | -32043 |
| `skills/list` | `{}` | `{skills: SkillInfo[]}` | |
| `skills/install` | `{id}` | `SkillInfo` | -32602 (`id`), -32041, -32043, -32044 |
| `skills/remove` | `{id}` | `{}` | -32602, -32041 |
| `skills/toggle` | `{id, enabled}` | `SkillInfo` | -32602 (`id`, `enabled`), -32041 |

Единого публичного индекса навыков нет — ни в Perimeter, ни в Claude Code (навыки Claude Code — каталоги `SKILL.md`). Поэтому источник настраиваемый: файл `skills\registry.json` в каталоге данных `{"url": "шаблон с {query}"}`; по умолчанию — поиск skills.sh: `GET https://skills.sh/api/search?q={query}` → `{"skills":[{"id":"anthropics/skills/pdf","source":"anthropics/skills","skillId":"pdf","name":"pdf","installs":257928}]}`. Запись индекса: `SkillRegistryEntry {id, name, description?, version?, author?, source?}` (у skills.sh `author` — владелец репозитория; описаний и путей API не отдаёт — путь берём по `skillId`). Собственный индекс — тот же JSON, где `source` записи — адрес zip (`https://…`) или локальный путь (каталог с одним `SKILL.md` либо zip); без `{query}` в шаблоне фильтруем по запросу сами. Кэш ответа 5 минут, таймаут 10 с.

`skills/install` по `id`: запись индекса → архив (skills.sh: `https://api.github.com/repos/{owner}/{repo}/zipball`, берём каталог навыка `skillId`; свой индекс: скачивание до 50 МБ, копия zip или zip из каталога) → `archives\<id>.zip` → распаковка в `skills\.claude\skills\<id>\` (id с `/` → `__`) с проверкой `SKILL.md` → имя и описание из frontmatter → `installed.json`. Неудача (сеть, нет `SKILL.md`, запись архива выходит за каталог) откатывает файлы: -32044 `{id, reason, detail}`. `skills/toggle`: включённый навык лежит распакованным, выключенный — только архивом (обратно — без сети); `SkillInfo.path` — каталог с `SKILL.md`, только у включённого.

**Материализация skills.** Каталог `%LOCALAPPDATA%\rharness-data\skills` подаётся флагом `--add-dir` — «Additional directory» документации Claude Code: навыки из `.claude\skills\` добавленного каталога грузятся наравне с личными (`~/.claude` не трогаем — работает и для родных аккаунтов, и для apiKey). Флаг ставится только пока есть включённый навык. Живая проверка (CLI 2.1.229, сессия через супервизор): на вопрос «какие навыки доступны?» модель первой называет наш `rh-test`; `system/init.skills` содержит его.


## 15. Remote control (R0.10a)

Прямой доступ с телефона по LAN / Tailscale (ответ 13, развилка 10): по `remote/enable` супервизор поднимает HTTP + WebSocket сервер (`TcpListener`, без http.sys — LAN-адрес не требует urlacl и администратора), отдаёт страницу `http://<ip>:<port>/#<токен>` и принимает JSON-RPC по WebSocket `GET /ws`. Relay через наш сервер — позже. Оболочка только включает, смотрит и выключает (`SupervisorClient.Remote`); сама по WebSocket не ходит. Пока не включено — нет ни сокетов, ни таймеров.

### remote/* — включить, статус, выключить, отозвать

| метод | params | result | ошибки |
|---|---|---|---|
| `remote/status` | `{}` | `RemoteStatusResult`: `{enabled, transport?, url?, token?, connectedClients, port?, bindAddress?, expiresAt?, allowStart, addresses?, clients?}`; выключен — `{enabled: false, connectedClients: 0}`. Токен возвращается — он нужен оболочке для QR; `clients` (R0.10b, аддитивно) — `[{clientId, name, connectedAt}]` подключённых телефонов для списка с «Отозвать» (`name` — из `clientInfo.name` handshake); у старого супервизора поля нет — оболочка показывает только счётчик | — |
| `remote/enable` | `{port?, bindToLan?, ttlMinutes?, allowStart?}` | `{url, token, expiresAt, port, bindAddress, allowStart, addresses: RemoteAddress[]}` — **новый токен**; повторный вызов перенастраивает: прежний глушится, подключения рвутся, `port` без указания сохраняется от текущего включения (закладка телефона остаётся верной) | -32602 (`port: outOfRange` — не 1–65535; `port: inUse`; `ttlMinutes: outOfRange` — не 0–10080), -32603 (`listen failed`, `detail`) |
| `remote/disable` | `{}` | `{}` — слушатель снят, все подключения закрыты корректным Close-кадром (`1000 «closed»`, handshake до 3 с); повторно — тоже `{}` | — |
| `remote/revoke` | `{clientId?}` | `{}` — с `clientId`: закрыть одно подключение (токен жив); без: все и **новый токен** (настройки и порт прежние — старый QR гаснет); выключен — `{}` | -32602 (`clientId: notFound`) |

`RemoteEnableParams`: `port` — null → свободный выбирает ОС (итог — в `result.port`); `bindToLan` (по умолчанию false) — слушать `0.0.0.0` (все интерфейсы: LAN и Tailscale), иначе только `127.0.0.1` (проба страницы на этой машине); `ttlMinutes` — null → **240**, 0 → пока не выключат, иначе 1–10080 (неделя — потолок: доступ «по договорённости», не навсегда); `allowStart` — разрешить телефону `session/start`. `RemoteAddress {ip, kind: lan | tailscale, url}` — рабочие IPv4 машины, кроме loopback и 169.254.*: с шлюзом (обычная LAN) первыми, затем без шлюза (виртуальные коммутаторы), затем Tailscale (100.64.0.0/10); основной `url` — первый из них, без `bindToLan` — `http://127.0.0.1:port/#token`. **Токен в URL-фрагменте (`#`)**: браузер не шлёт фрагмент в запросе и в Referer, в логах сервера его нет (только маска `…abcd`). Токен — 256 случайных бит base64url (43 символа), сравнение — постоянное время. `expiresAt` — когда доступ выключится сам (TTL: один таймер на включение), `null` — без TTL. Capability `remote.control` в `initialize`; блок не подключён (реестр в тестах) — `-32014`.

### WebSocket: страница и handshake

- `GET /` — страница: `index.html`, `app.js`, `style.css` — ресурсы сборки, отдаются только по белому списку имён (никаких путей и `..`); методы `GET`/`HEAD`, иначе 405 `Allow: GET, HEAD`; `/ws` без апгрейда — 426. Заголовки: `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, CSP `default-src 'self'; connect-src 'self' ws: wss:; script-src 'self'; style-src 'self'` — инлайн-скриптов нет, текст — только через `textContent`.
- `GET /ws` + `Upgrade: websocket` → `101 Switching Protocols` (RFC 6455 силами BCL, keep-alive 30 с). Дальше — JSON-RPC 2.0 **текстовыми кадрами, строка на кадр**: та же рамка, что раздел 1 (`id` — числа, batch запрещён, `-32700`/`-32600` как у канала).
- **Первое сообщение — запрос `remote/handshake {token, clientInfo {name, version}}`**: `token` — тот, что в `remote/enable`/`remote/status` (страница берёт из `location.hash`). Успех → `{clientId, protocolVersion, supervisorVersion, allowStart}`, и с этого момента клиент получает уведомления. Неверный токен → `-32050 REMOTE_UNAUTHORIZED {reason: "badToken"}`; первое сообщение не handshake → `-32000`; нет `clientInfo` → `-32602`. После любого отказа соединение закрывается. `clientId` — для `remote/revoke`.
- Что телефон получает без спроса — те же кадры, что оболочка (`RemoteTap` ответвляет исходящий поток канала в `RemoteHub`): `session/event`, `session/tasksChanged`, `approval/request` (на запрос отвечает `{result: null}` — «карточку видели»; решение — `approval/respond`), `session/userMessageReturned` (R0.4: реплика вернулась в инпут оболочки — у телефона свой «отправлен» пузырёк снимается). Ответы на чужие запросы и остальные уведомления — нет. Широковещательно всем подключённым.
- `ping` → `{serverTime}` — только здесь (страница проверяет связь раз в 25 с; оболочке не нужен).
- **Ограниченный роутер** (`RemoteRouter`): всегда разрешены `session/list`, `session/history`, `session/sendMessage`, `session/interrupt`, `approval/respond`, `session/tasks`, `supervisor/status`, `ping`; `session/start` — только при `allowStart` включившего (спека — как у оболочки: `harness`, `projectPath`, `accountId?`, `prompt`…); **всё остальное — `-32601` с именем метода**, как будто метода нет (не раскрываем, что он существует). Разрешённые идут в общий роутер — те же проверки полей и те же ошибки, что у оболочки.
- Медленный клиент: исходящая очередь 256 кадров, не успевает читать — соединение закрывается (перезайдёт, историю догрузит `session/history`); входящее сообщение больше 4 МБ — закрываем. Одно соединение — одна задача, медленный не мешает остальным.

? решение дочки: (1) TcpListener + `WebSocket.CreateFromStream`, а не HttpListener — для LAN-адресов http.sys требует urlacl (администратора), у обычного пользователя «Access is denied». (2) Токен в URL-фрагменте: в запросе и логах сервера его нет; bind только по явному выбору (`bindToLan`), по умолчанию 127.0.0.1 — «включить и посмотреть» не открывает машину в сеть. (3) TTL 240 минут по умолчанию, потолок — неделя, 0 — пока не выключат; по истечении — сам `disable`. (4) Телефону — чтение, чат, апрувы и статус; `session/start` — только флагом `allowStart` включившего; остальное — `-32601`, чтобы не показывать, что метод существует. (5) Уведомления — ответвлением исходящего потока (`RemoteTap` поверх писателя канала) без правок `RpcWriter`/`RpcHost`: без включённого remote ответвление ничего не стоит. (6) Клиент фасада — только `remote/*`; handshake по WebSocket делает страница сама. (7) Повторный `enable` без порта сохраняет порт — QR и закладка телефона остаются верными.
