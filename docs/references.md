# Референсы → rharness: разбор Claude Code desktop, Codex app, Antigravity

Принцип владельца: **окно сессии — центр, всё остальное — настраиваемая оболочка вокруг**. Ниже — фичи трёх продуктов по областям и что берём. Источники: [Claude Code desktop docs](https://code.claude.com/docs/en/desktop), [редизайн 04.2026](https://claude.com/resources/articles/claude-code-desktop-redesign), [Codex app](https://openai.com/index/introducing-the-codex-app), [Antigravity 2.0](https://antigravity.google/blog/introducing-google-antigravity-2) (Codex и Antigravity — по анонсам и обзорам, детали уточняются по скринам).

## Claude Code desktop (Code tab) — основной референс

| область | фичи |
|---|---|
| Старт сессии | промпт-бокс в центре окна; **ряд под ним**: окружение (Local / Cloud / SSH / WSL + сохранённые), папка проекта (недавние, «Открыть папку», репозитории, окружения), ветка + переключатель **Worktree**, режим прав (Manual / Accept edits / Plan / Auto / Bypass), модель (+ effort). Enter = старт |
| Работа | stop-кнопка; правка «на лету» (отправить коррекцию, не останавливая); «+» меню: файлы, навыки, коннекторы, плагины, «добавить папку»; голосовой звонок (бета); **подсказка следующего промпта** (Tab); @mention файлов; вложения drag&drop |
| Просмотр и ревью | Browser-панель: превью dev-сервера, авто-верификация (скриншоты, DOM), внешние сайты с апрувами; **diff-view с комментариями по строкам** (Ctrl+Enter — отправить всё); `/code-review` карточка (walk through / apply fixes); PR-мониторинг: CI, Auto-fix, Merge when ready, авто-архив после merge |
| Рабочее пространство | **панели drag-and-drop**: chat, diff, browser, terminal, file, plan, tasks, subagent (+ iOS Simulator); pop-out панели в своё окно; **session details panel** (карточки: Environment, Changes ±, PR/CI, Context, Background tasks, Plan); minimize панели; терминал (Ctrl+`); файл-панель (правка, auto-save, «открыть в редакторе»); **режимы транскрипта** Normal / Thinking / Verbose (Ctrl+O); контекст-метр + usage-кольцо |
| Сессии | сайдбар со всеми сессиями: фильтр по статусу / проекту / окружению, группировка по проекту, авто-архив; **side chat** (Ctrl+;) — вопрос без ущерба основному потоку; параллельность: +New, Ctrl+Tab, **split view** (Alt+клик), своё окно (Ctrl+клик); Claude может открывать / читать / переименовывать / архивировать другие сессии и **слать им сообщения**; suggested tasks → «Start session(s)» / «Do it here»; worktree на сессию; фоновые задачи (сабагенты, bg-shell, workflows); OS-уведомление о завершении |
| Окружения и настройки | сохранённые окружения с папками и env (зашифровано); редактор локального env; settings (auto-archive, Remote Control, release channel); Plugins / Customize в сайдбаре |
| Из CLI | общие CLAUDE.md / MCP / hooks / skills / settings; `/resume` подхватывает сессии из терминала; `claude --desktop [--resume id]`; `/desktop` переносит терминальную сессию в Desktop |

## Codex app

| область | фичи |
|---|---|
| Структура | проекты → **нити** (threads), без лимита на проект; нить работает в общем checkout или **в своём worktree** |
| Ревью | diff в треде, **комментарии к диффу**, «открыть в редакторе» для ручных правок; **git first-class**: коммиты, PR из приложения |
| Параллельность | «командный центр»: много нитей по разным проектам, статус, мониторинг; удалённый мониторинг с телефона |
| Автоматизация | automations / расписания; skills; cloud- и local-агенты |
| Чего нет | тайлового мульти-панельного workspace (открытый feature request) |

## Antigravity 2.0 (Google)

| область | фичи |
|---|---|
| Структура | agent-first IDE: **Agent Manager** (список агентов/миссий), редактор, браузер, терминал |
| Работа | миссии с планированием и **верификацией** агентом; artifacts; worktrees; отдельное «agent-optimized» приложение; Gemini CLI вошёл в состав |

## Что берём в rharness

Внешний вид и UX — **Perimeter v2 «Стекло»** (решение владельца): тёмная палитра `#0f1217` / карточки `#212530` / акцент `#7c8cff`, Inter + JetBrains Mono, радиусы 10–16, чипы-пилюли. Задачи и база знаний из v2 — не берём. Эталон — кадр H.

### Центр (фиксировано) — окно сессии
- **Чат — на всю высоту окна, от верха до низа** (канонично Claude): сайдбар и rail — колонки по бокам, титлбар чат не отрезает. Промпт-бокс плавает снизу поверх транскрипта; **ряд чипов — внутри него**: `Харнес` · `Аккаунт` · `Проект` · `Ветка / Worktree` · `Права` · `Модель` · контекст-метр. Первые два — наши, остальное — от Claude.
- В промпт-боксе: stop, коррекция на лету, «+» (файлы, навыки, коннекторы), @mention, вложения, `/`-команды из capabilities харнеса. Подсказка следующего промпта — позже.
- Поверх чата сверху: имя сессии (переименовать), ⋯ → Transcript view (Normal / Thinking / Verbose), «Продолжить в…», «Архив»; иконки: Terminal · Changes · Files · Browser · Side panel · Side chat.

### Оболочка (настраиваемо) — вокруг центра
| модуль | откуда | по умолчанию |
|---|---|---|
| Левый сайдбар: сессии, группировка по проекту / статусу, +New, архив | Claude | вкл |
| Правая рейка (session rail): карточки Environment (харнес · аккаунт · машина · worktree), Changes ± / PR-CI, Context, Background tasks, Plan, **Process** (наше) | Claude + наше | вкл |
| Панели: diff (с комментариями), terminal, files, browser/preview, plan, tasks/subagents, side chat — drag-and-drop, pop-out | Claude + Codex | terminal и diff — вкл, остальное — по надобности |
| Split view двух сессий | Claude | выкл |
| Worktree на сессию — переключатель в ряду | Claude + Codex | выкл (развилка 8) |
| Дашборд всех сессий («Agent Manager») | Antigravity | выкл, режим сайдбара |
| Настройки: Аккаунты · Харнесы · Окружение · Супервизор · Сеть | наше | — |
| Автоматизации / расписания | Codex | позже |
| Артефакты, верификация агентом | Antigravity | позже |

### Наше, чего нет ни у одного референса
- Чипы **харнеса и аккаунта** в ряду; сессия может быть на Claude Code, Codex, OpenCode.
- **Изолированные установки** и версии харнесов (АДР-005).
- **Состояние процесса** (PID, умер/код, stderr) в рейле.
- Индикатор супервизора (child / standalone) в титлбаре.
