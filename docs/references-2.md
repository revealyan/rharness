# Референсы-2 — доизучение того, на что указал владелец

Задача владельца (2026-12-26): «проресёрчь дополнительно на референсы, чтобы не проебаться по функционалу, там где я реф указывал». Продолжение `references.md` (там — разбор Claude Code desktop / Codex / Antigravity по областям). Здесь — точные факты с источниками: код Perimeter (ветка/коммит), официальные доки, локальные данные Claude Code на машине владельца.

Правила: ничего из Perimeter не копируется — только описывается. «Не найдено» — значит искали и нет.

## Файлы

| файл | тема | пункты задания |
|---|---|---|
| [`references-2/perimeter.md`](references-2/perimeter.md) | Perimeter v1/v2: реестр MCP, skills, модели, лимиты, стикер задач, drag-and-drop, архив, среды | 1 (а–е) |
| [`references-2/claude-code-input-chat.md`](references-2/claude-code-input-chat.md) | Claude Code desktop/CLI: инпут, вложения, Esc, режимы прав, контекст, автокомпакт; панель Browser | 2, 4 |
| [`references-2/tasks-and-sessions.md`](references-2/tasks-and-sessions.md) | Задачи (TodoWrite → TaskCreate/TaskUpdate, Codex update_plan), jsonl-сессии, имена, resume/fork, stream-json | 5, 6, 7 |
| [`references-2/vscode-and-limits.md`](references-2/vscode-and-limits.md) | VS Code: просмотр файлов и Source Control (минимум «как в VS Code»); лимиты Claude и Z.ai GLM | 3, 8 |

## Самое важное (выжимка)

- **Реестр MCP в Perimeter** — официальный реестр протокола `registry.modelcontextprotocol.io`, `GET /v0/servers?search=&limit=&version=latest` (схема `server.json`: `remotes[]`, `packages[]`, `packages[].runtimeArguments/packageArguments/environmentVariables`, `variables`, `isSecret/isRequired`); установка — `claude mcp add-json/remove` в `CLAUDE_CONFIG_DIR` аккаунта; вторая вкладка — парсер вставки из доков (`mcpServers`/`servers`/`claude mcp add`/голый URL/`npx …`). **Реестра skills в Perimeter нет** — список skills приходит сам из Claude Code (`system/init.skills` в stream-json, `~/.claude/skills/*/SKILL.md`, плагины `~/.claude/plugins/`).
- **Модели** — Perimeter берёт у самого Claude Code через SDK `query.supportedModels()` (initialize control-протокола; в stream-json `init` отдаёт только одну `model`). «Другие модели» = пользовательские скрытые: `localStorage perimeter:hidden-models:<env>:<profile>`; по умолчанию видно всё, текущая модель всегда на виду, скрыть всё нельзя.
- **Лимиты** — Perimeter не дёргает REST подписки: ловит `rate_limit_event` из SDK-потока (заголовки `anthropic-ratelimit-unified-*` → `unifiedWindows{five_hour,seven_day,seven_day_opus,… utilization 0–1, resetsAt сек}`) + SDK `usage_EXPERIMENTAL` (`rate_limits_available`, `rate_limits{…}`); Z.ai — `GET <домен>/api/monitor/usage/quota/limit` с `Authorization: <ключ>` (как плагин `glm-plan-usage`), осень 2026 — кредиты `CREDIT_LIMIT{unit,number,percentage,usage,currentValue,nextResetTime}`.
- **Стикер задач** (v1 `TaskStrip.tsx`): над инпутом «Задачи 2/5 · что делается сейчас», 3 сверху + «ещё N…», по клику весь список; данные — из ленты `tool_use` (`extractPlan` в `feedModel.ts`): **TodoWrite** (старый: весь список `input.todos[{content,status,activeForm}]`) **и с 23.11 TaskCreate/TaskUpdate/TaskList** (по одной; id из результата `Task #N created`). В Claude Code 2.1.229 на машине владельца **инструмента TodoWrite уже нет** — только Task*.
- **Механика Esc в CLI**: `Esc` — прервать ход (на апруве = «Нет»); `Esc Esc` — если в инпуте текст — очистить и сохранить в историю (↑ вернёт), если пусто — меню rewind (restore code/conversation, summarize); `Ctrl+C` — прервать / очистить / выйти. Desktop: `Esc` — только «Stop Claude's response».
- **Jsonl-сессии**: `~/.claude/projects/<slug>/*.jsonl`, slug = путь проекта с `/`→`-`, `:` убирается (`C--Users-alexa-perimeter-projects-rharness`); одна строка = запись `user`/`assistant`/`attachment`/`system`/`custom-title`/`agent-name`/`last-prompt`/`cost-state`/`tools-used`/`file-history-snapshot`/`queue-operation`…; `--resume <id>`, `--fork-session`, `-n/--name`, `--session-id <uuid>`, `--replay-user-messages`.
- **Drag-and-drop v2** — не поп-ауты: карточки колонки перетаскиваются за заголовок внутри одной колонки (HTML5 DnD, `Cards.tsx` `moveCard`); сессии — drag между средами (`perimeter-transfer:<env>:<id>`). Поп-аутов панелей в коде нет — только в Claude Code desktop.
- **«Архив и хранение» / «Среды и синхронизация»** — это web-мокап v2 (`apps/web/src/views/settings/Archive.tsx`, `Envs.tsx`, данные `data/mock.ts`); сам архив — реальный (`archiveSession` в сайдбаре, «В архив» / «Вернуть из архива»).

## Чего в референсах нет (чтобы не искать)

- Реестр skills как отдельный источник — нет нигде (Perimeter, Claude Code): skills = каталог + плагины, отдаётся в `init.skills`.
- `@`-упоминание символов через `#` (как в IDE) — в доках Claude Code нет.
- Desktop: вставка картинки Ctrl+V, лимиты вложений, lightbox для картинок, newline в промпт-боксе, голосовой ввод — в доках не описаны.
- Цвета/пороги контекст-метра (green/yellow/red) — не описаны; автокомпакт задаётся окном в токенах.
