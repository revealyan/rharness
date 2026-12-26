# Авторутинг: OpenAI Responses API ↔ Anthropic Messages API (ответ 9, R0.11)

Исследование 2026-12-26, к добавлению Codex (АДР-007). Задача владельца: «openai api переводим в anthropic api и наоборот — тестовая фича». Здесь — что именно придётся переводить, что дают готовые прокси, вариант для нас (свой прокси в супервизоре), риски и развилка. Ничего не реализовано.

## 1. Зачем

Два нативных харнеса говорят на разных протоколах, и ни один провайдер не отдаёт оба:

| харнес → провайдер | Claude (Anthropic) | OpenAI | Z.ai |
|---|---|---|---|
| Claude Code — Anthropic Messages | нативно | **нужен перевод** Messages → Responses | нативно (`api.z.ai/api/anthropic`) |
| Codex — OpenAI Responses (другой `wire_api` Codex не умеет) | **нужен перевод** Responses → Messages | нативно | нативно (`api.z.ai/api/v1`, Responses-эндпоинт) |

То есть «опус в Codex» и «GPT в Claude Code» — единственные две клетки, где без прокси не обойтись. Z.ai закрывает обе клетки харнесов сам — поэтому для codex + zai авторутинг не нужен (R0.11a так и сделал), а `codex:anthropic` отвечает `NOT_SUPPORTED` до решения развилки.

Anthropic отдаёт OpenAI-совместимый **Chat Completions** (`api.anthropic.com/v1/chat/completions`, «OpenAI SDK compatibility»), но Codex умеет только Responses — для Codex этого мало; для Claude Code → OpenAI у OpenAI нет Anthropic-совместимого конца вовсе.

## 2. Что переводить (Messages ↔ Responses)

Источник — таблица LiteLLM «v1/messages → /responses Parameter Mapping» (docs.litellm.ai, проверено 2026-12-26), сверено с описаниями обоих API.

### Запрос

| Anthropic Messages | OpenAI Responses | замечание |
|---|---|---|
| `system` (строка / блоки) | `instructions` | блоки склеиваются `\n`, нетекстовые теряются |
| `messages` | `input` | Structural: `tool_use` / `tool_result` **выходят из сообщения** верхнеуровневыми элементами `function_call` (`call_id`, `name`, `arguments` строкой JSON) и `function_call_output` (`call_id`, `output` строка) |
| текст `text` | `input_text` / `output_text` внутри `message` | |
| `image` base64 | `input_image` с `data:<mime>;base64,…` | url — как есть |
| `max_tokens` | `max_output_tokens` | у Anthropic **обязателен** → прокси подставляет дефолт, если Codex не прислал |
| `temperature`, `top_p` | те же | |
| `stop_sequences` | **нет** | в Responses нет `stop`; в направлении Messages → Responses LiteLLM уходит в chat/completions |
| `top_k` | **нет** | теряется |
| `tools[] {name, description, input_schema}` | `tools[] {type:"function", name, description, parameters, strict}` | `strict` у Anthropic нет; `web_search` → `web_search_preview` |
| `tool_choice` `auto`/`any`/`tool` | `{type:"auto"}` / `{type:"required"}` / `{type:"function", name}` | |
| `thinking {type:"enabled", budget_tokens}` | `reasoning {effort, summary}` | бюджет → effort: ≥10000 `high`, ≥5000 `medium`, ≥2000 `low`, иначе `minimal` (эвристика LiteLLM) |
| `metadata.user_id` | `user`, `prompt_cache_key` | |
| `output_format` / `output_config.format` | `text {format:{type:"json_schema", …}}` | |
| `cache_control` breakpoints | **нет** | см. риски: prompt caching |

### Ответ и стриминг

| Responses | Anthropic | |
|---|---|---|
| `response.output[]`: reasoning item `summary[].text` | блок `thinking` | **без сигнатуры** — см. риски |
| `output_text` | блок `text` | |
| `function_call {call_id, name, arguments}` | `tool_use {id, name, input}` | `arguments` парсится в объект |
| есть `function_call` | `stop_reason: "tool_use"` | |
| `status == "incomplete"` | `stop_reason: "max_tokens"` | иначе `end_turn` |
| `usage.input_tokens/output_tokens` (+ `cached_tokens` внутри input) | `usage.input_tokens/output_tokens`, `cache_read_input_tokens` отдельно | кэш у OpenAI — подмножество input, у Anthropic — отдельное поле |

Стриминг: SSE Responses (`response.created`, `response.output_item.added`, `response.output_text.delta`, `response.reasoning_summary_text.delta`, `response.function_call_arguments.delta`, `response.completed` с usage) ↔ SSE Messages (`message_start` с usage, `content_block_start/delta/stop`, `message_delta` со `stop_reason` и output usage, `message_stop`). Перевод обратимый, но **порядок и счётчики** разные: у Anthropic `input_tokens` приходят в `message_start` до текста, у OpenAI — в `response.completed`; наш `usage`-метр в app-server-адаптере читает `thread/tokenUsage/updated` — прокси должен выдать правдоподобный `usage` в `response.completed`.

### Специфика Codex, важная для Responses → Messages

- **`apply_patch`** — у Codex это *custom/freeform*-инструмент (`apply_patch_tool_type: "freeform"` в каталоге моделей; грамматика вместо JSON-схемы). Anthropic знает только `type:"tool"` с `input_schema`. В каталоге `models.json` для записи Claude можно поставить `"apply_patch_tool_type": "function"` — тогда Codex пришлёт обычную функцию с одним строковым аргументом, и перевод тривиален. Это главный трюк, без него не взлетит.
- `local_shell` (встроенный инструмент Codex для `shell_command`) — у Anthropic аналога нет; в каталоге модели `shell_type` можно выставить в обычную функцию.
- `web_search_call`, `file_search_call`, `computer_call` — Responses-специфичные элементы; для тест-фичи считаем непереводимыми (Codex → Claude без веб-поиска).
- Режим `store`/`previous_response_id` (stateless Responses) — Anthropic каждый раз требует всю историю; прокси должен собирать историю сам или требовать `store: false` и полный `input` (Codex шлёт полный `input` — повезло).
- Кэш промпта: Claude Code ставит `cache_control` breakpoint'ы (система, инструменты, история); Responses их не имеет — у OpenAI кэш автоматический. В направлении Codex → Claude прокси должен **сам** расставить breakpoint'ы (последний блок истории), иначе каждый ход платит полный input — цена вырастает в разы.
- **Сигнатуры thinking**: при включённом extended thinking Anthropic требует в следующем запросе те же блоки `thinking` с `signature`, что были в ответе (иначе 400). Responses reasoning item сигнатуры не несёт (у OpenAI — `encrypted_content` с своей схемой). Прокси придётся либо гасить thinking (для Claude-модели через Codex — без размышления), либо хранить `thinking↔reasoning` соответствие по `call_id` у себя (состояние на сессию) и подставлять оригинальные блоки. Это самый неприятный риск.
- Имена моделей: Codex выбирает модель из своего каталога (`model_catalog_json`) — для Claude нужна запись (`slug: "claude-sonnet-…"`, `context_window`, `apply_patch_tool_type: "function"`, `shell_type: "function"`…).

## 3. Что дают готовые прокси (2026-12-26)

| прокси | что умеет | цена для нас |
|---|---|---|
| **LiteLLM Proxy** (Python) | «Anthropic Unified»: принимает `/v1/messages` и для `openai/*` моделей идёт в Responses (таблица выше); принимает `/responses` и для остальных провайдеров — через мост в chat/completions ( Anthropic-модели — напрямую в Messages). Оба направления, стриминг, usage | отдельный Python-процесс (~200–400 МБ), установка/обновление, второй лог; против АДР-005 «ничего системного» — пришлось бы тащить приватный Python. Мост через chat/completions теряет thinking |
| **claude-code-router** (musistudio) | локальный шлюз для Claude Code и Codex; transformer `openai-responses`, `codex-openai-wrapper`; конфиг-файл, роутинг по правилам | Node-процесс, конфиг в JSON, интерфейс под Claude Code; качество перевода reasoning/tool_use — по issue-трекеру нестабильное |
| Olla, copilot-api и подобные | Anthropic → OpenAI-формат для Claude Code | одно направление, узкая задача |

Общее: все — отдельный процесс с собственным рантаймом, который нам пришлось бы ставить и обновлять самим (АДР-005), и все теряют thinking-сигнатуры (кроме нативных Anthropic ↔ Anthropic).

## 4. Вариант для нас: прокси внутри супервизора

Тот же процесс, BCL без новых пакетов — HTTP-сервер на `TcpListener`, как `Remote/RemoteHttp` (R0.10a: `HttpListener` отвергнут — urlacl для LAN-адресов; для `127.0.0.1` хватит и TcpListener-сервера, он уже написан).

```
Claude Code ──ANTHROPIC_BASE_URL=http://127.0.0.1:<p>/anthropic──┐
                                                                  ├─► RoutingProxy ──► OpenAI Responses API  (ключ OpenAI)
Codex ──model_providers.rharness.base_url=http://127.0.0.1:<p>/v1─┘         └──► Anthropic Messages API (ключ Anthropic)
```

- **Точка входа — материализация аккаунта** (`AccountMaterializer`): для пары «харнес × провайдер» вне матрицы (`HarnessProviders.IsSupported == false`) вместо `NOT_SUPPORTED` — при включённой тест-фиче подставлять адрес прокси и **не отдавать харнесу настоящий ключ** (ключ у прокси — плюс к безопасности: в env харнеса попадает одноразовый локальный токен).
- **Состав блока** (эскиз): `RoutingProxy` (слушатель, роут по path → «переводчик»), `MessagesToResponses` / `ResponsesToMessages` (запрос, ответ, SSE-события — по таблице §2), `CatalogForClaude` (запись `models.json` для Codex: `apply_patch_tool_type: "function"`, `shell_type: "function"`), настройка `routing.enabled` в `defaults`/конфиге супервизора (тест-фича — только за флагом).
- **Объём**: перевод запроса/ответа — ~600–900 строк; SSE в обе стороны — ещё ~400; каталог и материализация — ~150. Неделя-полторы чистого кода плюс живые проверки на обе клетки (Opus в Codex, GPT в Claude Code) — вторая.
- **Что не делаем в тест-фиче**: `web_search`/`local_shell`/`file_search` (отключаем в каталоге), `stop_sequences`, `top_k`, thinking-сигнатуры (thinking у Claude через Codex выключен), `previous_response_id` (требуем полный `input`).

## 5. Риски

1. **Thinking-сигнатуры** (Codex → Claude с размышлением): без хранения соответствия блоков — 400 от Anthropic на втором ходе с инструментами. Лечение: thinking off в тест-фиче; полноценное — состояние прокси на сессию.
2. **Цена кэша**: без breakpoint'ов каждый ход платит полный input (у Claude Code система + инструменты ≈ 20–25 тыс. токенов). Лечение: прокси ставит `cache_control` на последний блок истории.
3. **Custom-инструменты Codex**: без `apply_patch_tool_type: "function"` перевод невозможен; CatalogForClaude обязателен.
4. **Дрейф протоколов**: и Responses, и Messages меняются (новые типы элементов) —翻译чик должен пропускать неизвестное и писать в лог, иначе сессия умирает на ровном месте.
5. **Латентность и память**: прокси в супервизоре — +1–2 МБ и мс на ход; бюджет супервизора ≤50 МБ сейчас 49 — в основном字符串 кэш; следить.
6. **Учет расходов**: у двух провайдеров usage считается по-разному (кэш в input или отдельно) — наш `usage` показывает правдоподобные, не точные цифры.

## 6. Развилка владельцу (decisions.md, «Авторутинг»)

| вариант | что даёт | цена |
|---|---|---|
| **А. Не делать сейчас** — Z.ai уже кормит оба харнеса, «перевод» харнесов в сессии — саммари (7.3) | ничего не строим; `codex:anthropic` и `claude:openai`... (Claude Code + openai работает только через ANTHROPIC_BASE_URL на OpenAI-совместимый шлюз, которого у OpenAI нет) остаются NOT_SUPPORTED | «опус в Codex» и «GPT в Claude Code» недоступны |
| **Б. Свой прокси в супервизоре за флагом** (тест-фича) | обе клетки, без внешних процессов, ключи не уходят харнесам | ~2 недели + риски 1–4;thinking off в тест-фиче |
| **В. LiteLLM как приватный рантайм** | быстро, оба направления, comunidad | +Python (~100 МБ) и второй процесс — ломает АДР-005 и бюджет супервизора; перевод через chat/completions теряет thinking |
| **Г. Позже, с R0.12** | вернуться, когда появится реальный запрос от владельца | — |

Рекомендация дочки: **А сейчас, Б как следующий шаг**, если владельцу нужны именно эти две клетки — Z.ai их уже закрывает.
