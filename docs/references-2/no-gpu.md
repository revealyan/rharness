# Ресурсы без GPU — выводы и план R0.2b (ресерч 2026-12-26)

Вопрос владельца (бюджет памяти поднят до 230 МБ, поправка к АДР-004): «а что если не будет GPU или такой вариант невозможен?» — на машинах без GPU / с недоступной GPU-отрисовкой (RDP, VM, старый или отключённый драйвер) приложение должно работать само, без настройки. Цитаты со строками, условия замеров и сырые числа — в [`no-gpu-notes.md`](no-gpu-notes.md).

## Ответ владельцу (5 строк)

1. Сегодня приложение на машине без GPU уже запускается само: программый адаптер DXGI («Microsoft Basic Render Driver», WARP) есть на всех Windows 8+, Avalonia создаёт на нём D3D11-устройство, и наш `LowLatencyDxgiSwapChain` работает — проверено на машине владельца подменой адаптера: окно рисуется, 150 МБ (Intel — 209), CPU в простое 0.
2. Один опасный случай: устройство создано, а swap chain на первом кадре падает (драйвер без нужного feature level, RDP-адаптер) — Avalonia из этого не выходит: окно пустое, каждый кадр «Exception in render loop» (issue #23196 — так ведёт себя сеанс без дисплея). Здесь не воспроизвёлся ни разу (7 прогонов), страховка нужна на всякий случай.
3. Полный программный режим (`RenderingMode=[Software]`) — 112 МБ / 47 МБ private, анимации работают (CPU только пока бегут), в простое 0,6–1,2 % ядра — не 0, источник не выяснен (вопрос R0.2b).
4. `RedirectionSurface` первым режимом на реальном GPU ставить нельзя: 259 МБ (> 230) и 2 % CPU в простое; он остаётся последним запасным рядом, где и стоит.
5. План R0.2b: цепочку не менять; добавить правило «сеанс без дисплея → Software», страховку «пустой рендер-цикл → перезапуск в Software» через публичный лог-синк и ключ `--rendering=auto|gpu|software`; проверить в Hyper-V VM и по RDP по чеклисту.

## Как Avalonia 11.3 выбирает режим на Windows (исходники 11.3.24; детали — заметки §1)

- `RenderingMode` (дефолт `AngleEgl → Software`) и `CompositionMode` (дефолт `WinUIComposition → DirectComposition → RedirectionSurface`) — упорядоченные списки: берётся первый, чья **инициализация** удалась. `Software` = `IPlatformGraphics = null`, рисование GDI `SetDIBitsToDevice`.
- Инициализация AngleEgl = D3D11-устройство на **первом** адаптере `EnumAdapters1(0)` (feature levels 11_1…9_1) + EGL-дисплей. На WARP она успешна → `Software` не достигается: «нет GPU» у Avalonia означает «GPU-путь на программном адаптере», а не программный режим.
- `LowLatencyDxgiSwapChain`: регистрация (`DxgiConnection.TryCreateAndRegister`) всегда успешна и ничего не проверяет; настоящий swap chain (`FLIP_DISCARD`, `BufferCount = 2`, `ALLOW_TEARING`) создаётся позже на потоке рендера **без try/catch** (`DxgiRenderTarget.cs:63-70`) → ошибка = пустое окно и «Exception in render loop» каждый кадр, отката нет (`RenderLoop.cs:117-120`; ловятся только `RenderTargetNotReady/Corrupted`).
- `WinUIComposition` требует Windows 10 17134+ и держит самоподдерживающийся цикл `RequestCommitAsync` — с ним 0 % CPU невозможны (1,7–8,6 % ядра в замерах). `RedirectionSurface` — ANGLE-поверхность через GDI-редирект, +50 МБ на Intel.
- .NET Core и .NET Framework: в выборе режима нет `#if` — поведение одинаковое.
- Наша конфигурация (`src/Rharness.Desktop/Program.cs`): `CompositionMode = [LowLatencyDxgiSwapChain, WinUIComposition, RedirectionSurface]`, `RenderingMode` дефолтный — ради 0 % CPU в простое (АДР-004, `docs/decisions.md` 2026-12-25).

## Что происходит в «без-GPU» случаях

| случай | что видит DXGI / Avalonia | `LowLatencyDxgiSwapChain` | проверено |
|---|---|---|---|
| WARP / базовый видеодрайвер (адаптер отключён в Device Manager, VM без GPU, «Microsoft Hyper-V Video») | адаптер с `DXGI_ADAPTER_FLAG_SOFTWARE` или виртуальный; D3D11-устройство создаётся | работает: flip-модель и ALLOW_TEARING на WARP создались, 0 ошибок, 150 МБ | да, на этой машине |
| RDP-сеанс (`SM_REMOTESESSION` = 1) | «Microsoft Remote Display Adapter», D3D11 через программную отрисовку | не проверено; если flip-модель/tearing не поддержаны — пустое окно → страховка п. 3 | нет — чеклист |
| Сеанс без дисплея (session 0: служба, задача «вне сеанса», `Environment.UserInteractive = false`) | устройство ANGLE создаётся, поверхность окна — нет | пустое окно, 2 исключения на кадр (issue #23196) | по коду и чужому опыту |
| Драйвер старый/сломанный: устройство не создаётся | «Unable to initialize ANGLE-based rendering with DirectX11» → `TryCreate` = null | не доходит: следующий режим — `Software`, работает | по коду (автоматический откат есть) |
| Устройство есть, но feature level < 11_3 или flip-модель отклонена | `CreateSwapChainForHwnd` падает на первом кадре | пустое окно, без отката → страховка п. 3 | по коду |

## Замеры (машина владельца: Windows 11 26300, Intel Arc, окно 2182×1406 px; `pack/measure.ps1`, простой 30 с + 3 × 10 с; run 2 без снимков — заметки §4)

| режим | WS / private, МБ | CPU мс за 10 с (окна 1/2/3) | рисуется? | ошибок рендер-цикла |
|---|---|---|---|---|
| GPU + Dxgi swap chain (сегодня) | 209 / 137 | 62 / 0 / 0 | да (DWM-снимок) | 0 |
| WARP + Dxgi swap chain | 150 / 88 | 94 / 0 / 16 | да | 0 |
| Software (`RenderingMode=[Software]`) | 112 / 47 | 125 / 125 / 62 | да (GDI-снимок) | 0 |
| GPU + RedirectionSurface | **259** / 189 | 203 / 94 / 203 | снимок белый — проверить глазами | 0 |
| WARP + RedirectionSurface | 148 / 109 | 203 / 78 / 188 | то же | 0 |
| GPU + WinUIComposition (дефолт Avalonia) | 215 / 140 | 422 / 172 / 250 | да | 0 |
| WARP + WinUIComposition | 172 / 98 | 1125 / 812 / 734 | да | 0 |

Супервизор во всех прогонах 48–49 МБ / 17–18 МБ, CPU 0. Из чего состоит память: на Intel процесс грузит **126 МБ образов драйвера** (`igc-default64.dll` 80 + `igd10umt64xe` 31), на WARP — 6 МБ `d3d10warp.dll`; управляемая куча 6,5 МБ, остальное — образы .NET/Avalonia/Skia, ICU, кэши шрифтов.

## Как узнать выбранный режим

- До старта (`Program.Main`, до `AppBuilder.Configure`): `Environment.UserInteractive`, `GetSystemMetrics(SM_REMOTESESSION)`, перечисление адаптеров `IDXGIFactory1::EnumAdapters1` → `DXGI_ADAPTER_DESC1.Flags & DXGI_ADAPTER_FLAG_SOFTWARE` — P/Invoke без пакетов, зонд в заметках §3/§6.
- После старта: `AvaloniaLocator` недоступен — класс `[PrivateApi]`, в ref-сборке пакета 11.3.24 его статиков нет (CS0117), включать `AvaloniaAccessUnstablePrivateApis` не стоит. Публичный путь — лог-синк `LogToDelegate`: «Unable to initialize ANGLE-based rendering with DirectX11» → выпали в Software; «Unable to establish Dxgi» / «Unable to initialize WinUI compositor» → сместились по цепочке; «Exception in render loop» → рендер сломан. Активный режим Avalonia наружу не отдаёт (issue #17760, открыта с 2024).

## План R0.2b

1. **Цепочку оставить** — на Intel и WARP работает, память ≤ 215 МБ.
2. **Правило до старта** (`RenderModeSelector`, Desktop): `--rendering=software|gpu|auto` (по умолчанию auto; авто читает метку «в прошлый раз выпали в software»); в auto: `!Environment.UserInteractive` → Software; RDP → развилка владельца (ниже).
3. **Страховка после старта** (`RenderHealthWatch`, публичный `LogToDelegate`): ≥ 5 «Exception in render loop» за первые 15 с → записать метку и один раз перезапуститься с `--rendering=software` (путь тот же, что «Обновить и перезапустить»: супервизор освобождается до перезапуска). Метка+ключ исключают цикл перезапусков.
4. Разобрать остаток 0,6–1,2 % ядра в Software (что тикает в простое); попробовать `OverlayPopups = true` (попапы внутри окна — меньше поверхностей).
5. Не делать: `InvariantGlobalization` (−4 МБ, «1,5 МБ» → «1.5 МБ» — отклонено ранее), GC-рычаги (`ServerGarbageCollection`, `ConserveMemory`, `GCHeapHardLimit`, `TieredPGO` — куча 6,5 МБ, пол не в ней), `PublishTrimmed`/`DebuggerSupport=false` (диск, не WS; trimming в 11.3 экспериментальный), ReadyToRun уже включён (`pack.ps1`).

```csharp
// Rharness.Desktop/Rendering/RenderMode.cs — эскиз к R0.2b, не в репо. Только Desktop (АДР-004: Avalonia живёт здесь).
internal enum RenderMode { Auto, Gpu, Software }

internal static class RenderModeSelector
{
    private static string Stamp => Path.Combine(RharnessData.Root, "render-mode.stamp"); // рядом с update-check.stamp

    public static RenderMode FromArgs(string[] args) => args.FirstOrDefault(a => a.StartsWith("--rendering="))?["--rendering=".Length..] switch
    {
        "gpu" => RenderMode.Gpu,
        "software" => RenderMode.Software,
        _ => File.Exists(Stamp) ? RenderMode.Software : RenderMode.Auto,   // прошлый раз рендер упал — сразу в software
    };

    public static Win32PlatformOptions Options(RenderMode mode)
    {
        var o = new Win32PlatformOptions
        {
            CompositionMode = [Win32CompositionMode.LowLatencyDxgiSwapChain, Win32CompositionMode.WinUIComposition, Win32CompositionMode.RedirectionSurface],
        };
        // Сеанс без дисплея (служба, задача «вне сеанса»): GPU-путь даёт пустое окно (AvaloniaUI/Avalonia#23196).
        if (mode == RenderMode.Software || (mode == RenderMode.Auto && !Environment.UserInteractive))
            o.RenderingMode = [Win32RenderingMode.Software];
        return o;
    }
}

internal static class RenderHealthWatch
{
    private static int _errors;
    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    // Публичный API: LogToDelegate ставит Logger.Sink (заменяет LogToTrace — при желании продублировать туда же).
    public static void Attach(AppBuilder builder, Action restartInSoftware) =>
        builder.LogToDelegate(line =>
        {
            if (Watch.Elapsed < TimeSpan.FromSeconds(15)
                && line.Contains("Exception in render loop", StringComparison.Ordinal)
                && Interlocked.Increment(ref _errors) == 5)
            {
                File.WriteAllText(Path.Combine(RharnessData.Root, "render-mode.stamp"), "software");
                restartInSoftware();   // тот же путь, что «Обновить и перезапустить» (AppViewModel.Restarting)
            }
        }, LogEventLevel.Warning, LogArea.Visual);
}
```

### Чеклист проверки на машине без GPU

1. **Hyper-V VM**, Windows 10/11 без GPU: распаковать `artifacts/rharness-<версия>-win-x64.zip`, запустить → окно нарисовано, в Device Manager «Microsoft Hyper-V Video», в Диспетчере задач CPU в простое ≈ 0, память ≤ 230 МБ.
2. **RDP**: подключиться к хосту с другой машины (`mstsc`), запустить → то же; отдельно — клиент без аппаратного ускорения графики. Ожидание: либо работает GPU-путь (как WARP), либо срабатывает страховка (второй запуск в Software, метка в `%LOCALAPPDATA%\rharness-data\render-mode.stamp`).
3. **Адаптер отключён**: Device Manager → «Отключить устройство» (на ноутбуке владельца экран перейдёт на базовый драйвер — лучше в VM) → в DXGI останется один «Microsoft Basic Render Driver» → должно вести себя как прогон WARP.
4. **Глазами**: сборка с `RHARNESS_RENDER_MODE=redirect` (экспериментальная, заметки §3) — нарисовано ли окно в RedirectionSurface на незаблокированном экране; `software` — как выглядят анимации (`ProgressLine`) в программном режиме.
5. **Сеанс без дисплея**: планировщик заданий, «Выполнять вне зависимости от входа пользователя» → с правилом п. 2 процесс должен стартовать в Software без «Exception in render loop» и без CPU.

## Развилки, решённые сам (и открытые)

- Сделано сверх задания: прогоны `winui` и `warp-*` (полная матрица), строка в индексе `docs/references-2.md`, разбор памяти по модулям и `dotnet-dump`.
- **RDP → Software сразу или GPU-цепочка + страховка?** Рекомендую первое: предсказуемо, 112 МБ, а перерисовки по RDP всё равно считаются на CPU. Против: теряем GPU на хосте, если RDP-адаптер умеет flip-модель.
- **Software 0,6–1,2 % ядра в простое** — принять как «≈ 0» или искать источник в R0.2b? Формально порог АДР-004 (0,1 %) не держится.
- **Показывать активный режим в «О программе»** («Отрисовка: GPU / программная») — удобно для диагностики, но это сверх `features.md`; без ok владельца не делать.
- Открыто: нарисован ли `RedirectionSurface` на живом экране (снимки белые из-за заблокированного экрана — заметки §6); поведение flip-модели на «Microsoft Remote Display Adapter».
