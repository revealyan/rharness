# R0.8d — экран «Настройки супервизора»: план работы (WIP, пауза 2026-12-26)

Статус: **сделано** 2026-12-26 (ветка `perimeter/w-adf661d7`; решения — `docs/decisions.md`, последняя строка; кадры — `docs/ui/review/README.md`, раздел R0.8d).
Отступления от плана ниже: индекс навыков — только по запросу (skills.sh без `q` отвечает 400, живьём); полос лимитов в карточках нет (виджет — другая задача, ей `Status/LimitsViewModel`); кнопки строк реестра/серверов — отдельной строкой справа; `AccountModelsViewModel` без `RefreshCommand`/`SelectCommand` (кнопки блока моделей биндятся к командам карточки).


Статус: код **не начат** — прочитаны CLAUDE.md, features §4/§5, decisions (дочки R0.8a/b/c), protocol §2/3/6/13/14,
review/README, вкладки Settings (Desktop + Presentation), Client API (Accounts/Defaults/Mcp/Skills/Supervisor/Storage),
DTO (Mcp/Skills/Usage/Storage/Supervisor), FakeSupervisor обоих тест-проектов. Этот файл — чтобы продолжить без перечитывания.
Ветка `perimeter/w-f2dced1e` от main `7b2eeb8` (0.3.0).

## Что уже есть (не делать заново)

- Presentation: `AccountsTabViewModel` (+ Detect/Login/KeyAccounts/Defaults), `AccountItemViewModel` (+KeyAccount: StatusText «рабочий/протух/не проверен»,
  Mask, Delete/Edit/SetDefault/LoadModels/RefreshModels/SelectModel), `AccountEditorViewModel` (Name/SelectedProvider/BaseUrl/ApiKey, Save/Cancel),
  `AccountModelsViewModel` (Search, ShowAll, Visible, StatusText, SelectedId). `SettingsViewModel` собирает вкладки.
- Desktop `AccountsTabView` показывает только «Проверить»/«Установить» — формы, моделей, «Добавить аккаунт», селектов базы **нет**.
- Клиент: `client.Mcp.*` (RegistryAsync/ListAsync/AddAsync/UpdateAsync/RemoveAsync/ToggleAsync), `client.Skills.*`, `client.Lifecycle.*`
  (StatusAsync/ShutdownAsync/RestartAsync/LogsTailAsync), `client.Storage.*` (StatsAsync/PruneAsync/ExportAsync/VacuumAsync/ClearAsync),
  `client.Accounts.UsageAsync` + `UsageChanged`, `client.Defaults.*`, `client.Sessions.ListAsync(includeArchived)`.
- Capabilities реального супервизора (`SupervisorInfo`): harnesses.install, accounts.login, env.detect, approval.interactive, accounts.apiKey, defaults,
  supervisor.lifecycle, storage.admin, accounts.usage. Для mcp/skills capability **нет** → вкладки показываем всегда, ошибку -32014 текстом.
- Эталон Figma v2 «12 · Настройки — Аккаунты и модели» (35:2082), «14 — Архив и хранение» (36:2259), «15 — Статус» (36:2440):
  строка-карточка «подпись слева · контрол справа», в карточке аккаунта — две полосы лимитов (неделя / 5 часов с %); секция «По умолчанию» —
  строки «имя + подпись» слева, дропдаун/сегменты справа. Снимки во временной папке `%TEMP%\r08d-figma\{accounts,storage,status}.png` (могут быть стёрты).

## План (файлы ≤150 строк, по-русски, UTF-8 без BOM, nullable)

### Presentation
1. `Status/LimitsViewModel.cs` (+ `LimitWindowViewModel`): `AccountId`, `FiveHour {UsedPct, ResetsAt, ResetsIn}`, `Weekly`, `Source`, `SourceText`,
   `Error`, `IsLoading`, `HasWindows`; `RefreshAsync(client, refresh)`, `Apply(AccountsUsageResult)`, `Bind(client)` — подписка на `UsageChanged` по accountId → IDisposable.
2. `Settings/McpTabViewModel.cs` + `.Registry.cs` + `.Servers.cs`; `McpRegistryItemViewModel`, `McpServerItemViewModel`, `McpEditorViewModel`
   (+ `McpVariableRow`), `McpSecretFormViewModel` (+ `McpSecretField`, `McpSecretPrompt`). Установка из реестра: имя = последний сегмент id;
   форма значений — если у `packages[0].environmentVariables` есть `isSecret` или у `remotes[0].headers` есть `isRequired` (context7 → форма с необязательным CONTEXT7_API_KEY);
   иначе сразу `mcp/add {name, registryId, registryVersion}`. Правка: `mcp/update {id, name, spec}` — секреты заменяются целиком, маски в форме как есть + подсказка.
3. `Settings/SkillsTabViewModel.cs`, `SkillRegistryItemViewModel`, `SkillItemViewModel`: поиск `skills/registry`, «Установить», список `skills/list`, вкл/выкл, «Удалить».
4. `Settings/SupervisorTabViewModel.cs` (статус, `logs/tail 200` текстом, «Завершить» с inline-подтверждением, «Перезапустить» отключено + подпись
   «перезапуск делает оболочка», `OpenFolderRequested`) + `.Storage.cs` (stats, «Очистить старше N дней»: dry run → текст → подтверждение → prune;
   экспорт: `session/list includeArchived` → закрытые → `storage/export` → путь; vacuum; clear с подтверждением).
5. Точечно: `AccountModelsViewModel` — `All`, `ToggleShowAllCommand`, `RefreshCommand`, `SelectCommand`; `AccountItemViewModel` — `AreModelsOpen`,
   `ToggleModelsCommand`, `CanListModels`, `SummaryText`, `ModelsToggleText`; `AccountEditorViewModel` — `IsBaseUrlVisible`/`ToggleBaseUrlCommand`,
   `SelectedProviderOption`; `AccountsTabViewModel.Defaults.cs` — `DefaultAccountOptions`, `SelectedDefaultAccount`, `DefaultModelOptions`,
   `SelectedDefaultModel` (селекты → `defaults/set`); `SettingsViewModel` — вкладки MCP · Навыки · Супервизор (между «Окружение» и «О программе»).

### Desktop (`Views/Settings/*`)
6. `AccountCardView`, `AccountEditorView` (ключ — `PasswordBox Password="{Binding ApiKey, Mode=TwoWay}"`, baseUrl скрыт за «изменить»), `AccountModelsView`,
   `DefaultSessionBlockView` (два ComboBox, подпись «используется в новой сессии»), `AccountsTabView` (кнопка «Добавить аккаунт» по `SupportsKeyAccounts`).
7. `McpTabView` (две колонки «Реестр» / «Мои серверы», «Ещё», внизу «Подключаются к сессиям через --mcp-config»), `McpEditorView`, `McpSecretFormView`.
8. `SkillsTabView` («Реестр» / «Мои», внизу «Каталог навыков подключается через --add-dir»).
9. `SupervisorTabView` + `StorageBlockView`; «Открыть каталог данных» / «Открыть папку» — `Process.Start(UseShellExecute=true)` в code-behind.
10. `SettingsView.axaml` — DataTemplates; `StatusConverters.cs` `TabIcon`: MCP → IconLink, Навыки → IconSpark, Супервизор → IconServer.

### Тесты
11. Presentation.Tests: `FakeSupervisor` — заготовки `mcp/list`, `skills/list`, `supervisor/status`, `storage/stats`; тесты вкладок MCP/Skills/Supervisor(+Storage) и LimitsViewModel.
12. Desktop.Tests: `FakeSupervisor` — те же заготовки; `SettingsViewTests.R08*.cs` — рендер с данными, формы открываются/закрываются, кнопки по Command;
    снимки `r08-settings-{accounts,mcp,skills,supervisor}.png` (RHARNESS_SNAPSHOT_DIR → docs/ui/review).

### Док и живая проверка
13. `docs/decisions.md` — `? решение дочки:` последней строкой; `docs/features.md` §4 «готово» точечно (4.1–4.4, 4.6, 4.9, 4.10, 4.13, 4.32, 4.34, 4.35, 4.37, 4.39; 1.24 VM);
    `docs/ui/review/README.md` — новые кадры.
14. Живая: `rharness.exe` с `RHARNESS_DATA_DIR=<temp>` + `rharness-supervisor.exe --root <temp>`: zai из env → Проверить → модели → база; MCP context7 → выкл; skills; статус/лог/stats/dry-run prune;
    PrintWindow → `docs/ui/review/r08-live-*.png`. Ключ не печатать.
15. В конце: `dotnet build Rharness.slnx`, один полный `dotnet test Rharness.slnx` (сейчас 883 + 1 skip).
