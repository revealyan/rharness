# Ресурсы без GPU — сырые данные и цитаты (ресерч 2026-12-26)

Приложение к [`no-gpu.md`](no-gpu.md). Исходники Avalonia 11.3.24 (тег, shallow clone; пути — от корня репозитория Avalonia), документация Microsoft, замеры на машине владельца. Временная правка `src/Rharness.Desktop/Program.cs` откачена (`git checkout -- src`, дерево чистое); скрипты прогонов и снимки — вне репо (`%TEMP%\rharness-nogpu`).

## 1. Avalonia 11.3.24: выбор режима на Windows — что именно в коде

| что | где | цитата / смысл |
|---|---|---|
| Дефолты | `src/Windows/Avalonia.Win32/Win32PlatformOptions.cs:118-121, 132-135` | `RenderingMode = { AngleEgl, Software }`; `CompositionMode = { WinUIComposition, DirectComposition, RedirectionSurface }` |
| Требования Dxgi-режима | там же `:79-88` | «Requires Feature Level 11_3 … Windows 8.1+»; `RenderingMode` должен включать `AngleEgl` |
| Выбор адаптера | там же `:177-178` | `GraphicsAdapterSelectionCallback: Func<IReadOnlyList<PlatformGraphicsDeviceAdapterDescription>, int>?` — «only called for AngleEgl rendering mode when DirectX 11 is used» |
| Старт платформы | `Win32Platform.cs:82-138` | `:88` `IRenderTimer = ShouldRenderOnUIThread ? UiThreadRenderTimer(60) : DefaultRenderTimer(60)`; `:130` `Win32GlManager.Initialize()`; `:136` `new Compositor(platformGraphics)` |
| Цепочка RenderingMode | `Win32GlManager.cs:34-77` | `:44-47` Software → `return null` сразу (до композиции); `:49-58` AngleEgl: `TryCreate` дал `D3D11AngleWin32PlatformGraphics` → `TryRegisterComposition(opts)` → вернуть; иначе следующий режим; `:76` `throw InvalidOperationException("… no options were applied")` |
| Цепочка CompositionMode | `Win32GlManager.cs:79-115` | `:88-91` RedirectionSurface → `return` (ничего не регистрирует, остаётся `EglGlPlatformSurface` + `DefaultRenderTimer`); `:93-98` WinUI `IsSupported() && TryCreateAndRegister()`; `:100-105` DirectComp; `:107-111` Dxgi `TryCreateAndRegister()`; `:114` throw |
| Устройство D3D11 для ANGLE | `OpenGl/Angle/AngleWin32EglDisplay.cs:50-178` | feature levels `11_1 … 9_1` (`:52-58`); без callback `:117-119` `factory.EnumAdapters1(0, &pAdapter)` — первый адаптер, без проверки флагов; с callback `:81-110` перечисляются все, имена `.ToLowerInvariant()` (`:87`), callback возвращает индекс (`:108`); `:125-128` `D3D11CreateDevice(adapter, D3D_DRIVER_TYPE_UNKNOWN, …)`; `:131-132` `Win32Exception("Unable to create D3D11 Device")` |
| Неудача ANGLE | `OpenGl/Angle/D3D11AngleWin32PlatformGraphics.cs:72-90` | `:81-87` catch → `"Unable to initialize ANGLE-based rendering with DirectX11 : {0}"` → `return null` → следующий режим цепочки |
| Регистрация Dxgi | `DirectX/DxgiConnection.cs:39-52, 189-217` | `TryCreateAndRegisterCore(); return true;` — catch только вокруг старта потока (`"Unable to establish Dxgi: {0}"`); `:193-212` поток «DxgiRenderTimerLoop», `:199-200` `Bind<IWindowsSurfaceFactory>` + `Bind<IRenderTimer>`; `:217` `RequiresNoRedirectionBitmap => false` |
| Настоящий swap chain | `DirectX/DxgiRenderTarget.cs:28-74` | `:56` `BufferCount = 2`, `:57` `SwapEffect = FLIP_DISCARD`, `:61` `Flags = ALLOW_TEARING`, `:63-70` `CreateSwapChainForHwnd(...)` — **без try/catch**; конструктор вызывается на потоке рендера при первом кадре (`ServerCompositionTarget.Render` → `CreateRenderTarget`) |
| Кто ловит исключение кадра | `src/Avalonia.Base/Rendering/Composition/Server/ServerCompositionTarget.cs:107-118`; `ServerCompositor.cs:237-240`; `ServerCompositor.UserApis.cs:23-31`; `src/Avalonia.Base/Rendering/RenderLoop.cs:117-120` | ловятся только `RenderTargetNotReadyException` / `RenderTargetCorruptedException`; фильтр `RT_OnContextLostExceptionFilterObserver` возвращает false; `RenderLoop.TimerTick`: `Logger.TryGet(LogEventLevel.Error, LogArea.Visual)?.Log(this, "Exception in render loop: {Error}", ex)` — и следующий тик всё повторяет |
| WinUI-композиция | `WinRT/Composition/WinUiCompositorConnection.cs` | `:23` `CreateInstance<ICompositor>("Windows.UI.Composition.Compositor")`; `:107-115` `RequestCommitAsync()` без условия — самоподдерживающийся цикл по vsync; `:117-140` watchdog; `:180-183` `IsSupported` = `WindowsVersion >= MinWinCompositionVersion`; `:185-210` `"Unable to initialize WinUI compositor: {0}"`; `:212` `RequiresNoRedirectionBitmap => true`; `WinUiCompositionShared.cs:16` `MinWinCompositionVersion = 10.0.17134` |
| WinUI-поверхность | `WinRT/Composition/WinUiCompositedWindowSurface.cs:146-152` | `_surfaceInterop.BeginDraw` — любая ошибка → `RenderTargetCorruptedException` — это Avalonia умеет: цель пересоздаётся |
| Окно | `WindowImpl.cs:146-174` | `UseRedirectionBitmap = surfaceFactory is null \|\| glPlatform is null \|\| !surfaceFactory.RequiresNoRedirectionBitmap`; `:161-173` поверхность = `surfaceFactory.CreateSurface(this)` или `EglGlPlatformSurface(this)` (RedirectionSurface) |
| DirectComposition | `DComposition/DirectCompositionConnection.cs:95-98` | Windows 8.1+ |
| TFM | `src/Windows/Avalonia.Win32/Avalonia.Win32.csproj` | netstandard2.0 / net6.0 / net8.0; в выборе режима нет ни одного `#if` (условная компиляция только в `OleDataObjectHelper.cs`, NET8_0_OR_GREATER) → на .NET Framework и на .NET 10 цепочка одна и та же |
| RDP / наличие GPU | — | в `Avalonia.Win32` нет ни `SM_REMOTESESSION`, ни проверок адаптеров |
| Хук «после старта» | `src/Avalonia.Controls/AppBuilder.cs:161-165, 351-352` | `AfterSetup(Action<AppBuilder>)` выполняется после инициализации платформы, до `OnFrameworkInitializationCompleted` |
| Лог-синк | `src/Avalonia.Controls/LoggingExtensions.cs:44-52` | `LogToDelegate(Action<string>, level, areas)` → `Logger.Sink = new StringLogSink(...)`; `LogToTrace` — тот же механизм |
| Локатор — закрыт | `src/Avalonia.Base/AvaloniaLocator.cs:9-14`; пакет `buildTransitive/AvaloniaPrivateApis.targets` | класс `[PrivateApi]`; в ref-сборке пакета его статиков нет: ошибка компиляции CS0117 «'AvaloniaLocator' does not contain a definition for 'Current'» (и `'CurrentMutable'`); доступ — только `<AvaloniaAccessUnstablePrivateApis>true</AvaloniaAccessUnstablePrivateApis>` (предупреждение AVA3001, «may change or be removed») или рефлексия |

## 2. Документация Microsoft и Avalonia — цитаты

- `DXGI_SWAP_CHAIN_FLAG` (learn.microsoft.com/…/ne-dxgi-dxgi_swap_chain_flag): `DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING` — «This flag requires the use of a DXGI_SWAP_EFFECT_FLIP_* swap effect. To check for hardware support of this feature, refer to IDXGIFactory5::CheckFeatureSupport.»
- `DXGI_SWAP_EFFECT` (…/ne-dxgi-dxgi_swap_effect): `FLIP_SEQUENTIAL` — «supported starting with Windows 8»; `FLIP_DISCARD` — «supported starting with Windows 10»; в flip-модели «all back buffers are shared with the DWM».
- `DXGI_ADAPTER_FLAG` (…/ne-dxgi-dxgi_adapter_flag): `DXGI_ADAPTER_FLAG_REMOTE = 1` — «Value always set to 0. This flag is reserved»; `DXGI_ADAPTER_FLAG_SOFTWARE = 2` — «Specifies a software adapter» (Windows 8+).
- `IDXGIFactory1::EnumAdapters1` (…/nf-dxgi-idxgifactory1-enumadapters1): «first returns the adapter with the output on which the desktop primary is displayed. This adapter corresponds with an index of zero. … next returns other adapters with outputs. … finally returns adapters without outputs»; конец — `DXGI_ERROR_NOT_FOUND` (0x887A0002).
- Avalonia Docs, «Windows» (docs.avaloniaui.net/docs/platform-specific-guides/windows, обновлена 2026-11-12): «automatic software fallback when GPU acceleration is unavailable (for example, in remote desktop sessions or virtual machines without GPU passthrough)»; про `LowLatencyDxgiSwapChain` — «Feature Level 11_3, Windows 8.1 and above … without the transparency and blur of WinUIComposition»; «To support the widest range of devices … include Software as a fallback».
- AvaloniaUI/Avalonia#23196 (2026-12-12, Avalonia 12.2.1, «the same logic is on master»: `PlatformRenderInterfaceContextManager`, `Win32GlManager`): в сеансе без дисплея (session 0) `D3D11AngleWin32PlatformGraphics.TryCreate` успешен → `Software` не достигается; каждый кадр «Exception in render loop» (~2 исключения на 350 мс, 51 420 строк за 17 минут), окно пустое; «Today an app can only decide before start, by setting `Win32PlatformOptions.RenderingMode = [Software]` itself. It has no way to leave a GPU path that fails after the platform is set up.» Обход у автора — `RenderingMode = [Software]` при session 0 или `Environment.UserInteractive == false`.
- AvaloniaUI/Avalonia#17760 (открыт с 2024-12-12): «there seems to be no reliable way to determine which rendering mode is actually active at runtime» (ни `RenderingSubsystemName`, ни `RendererDiagnostics`, ни логи); мейнтейнер: «It makes sense to have diagnostic log output».

## 3. Машина, сборка, методика

- Машина: Windows 11 Pro 10.0.26300, 22 логических ядра, экран 150 % (окно 1440×900 DIP = 2182×1406 px). Адаптеры DXGI (`CreateDXGIFactory1` → `EnumAdapters1`, временный зонд): `#0 «Intel(R) Arc(TM) Graphics» vendor=0x8086 device=0x7D55 flags=0 dedicated=128 МБ shared=18312 МБ outputs=1`; `#1` — та же Intel, outputs=0; `#2 «Microsoft Basic Render Driver» vendor=0x1414 device=0x008C flags=2 dedicated=0 outputs=0`; `#3` → `DXGI_ERROR_NOT_FOUND`. `SM_REMOTESESSION` = 0.
- Сборка: HEAD `c285526` + временная правка `Program.cs` (ключ `RHARNESS_RENDER_MODE`; `LogToDelegate(..., Verbose)` в `%TEMP%\rharness-render-<режим>-<время>.log`; перечисление адаптеров; `AfterSetup` → `IPlatformGraphics`/`IRenderTimer` через рефлексию; для `warp-*` — `GraphicsAdapterSelectionCallback`, выбирающий адаптер с «basic render» в имени) → `pwsh pack/pack.ps1` (self-contained win-x64, ReadyToRun, 237 файлов, 116,7 МБ).
- Прогоны: `pwsh pack/measure.ps1 -DesktopBudgetMB 230` как дочерний процесс с наследуемой переменной (простой 30 с, 3 окна × 10 с, `TotalProcessorTime`/WS/Private), затем разбор лога рендера. Прогоны «run 1» — со снимком окна на 22-й секунде, «run 2» — без снимка (канонические).
- Имитация «нет GPU» = WARP (программый адаптер DXGI есть на всех Windows 8+, здесь он `#2`). Ограничение: DWM по-прежнему выводит картинку через Intel — путь «базовый видеодрайвер без GPU» не затронут; проверка в VM — в чеклисте `no-gpu.md`.

## 4. Замеры (оболочка; супервизор во всех прогонах 48–49 МБ WS / 17–18 МБ private, CPU 0)

| режим (run 2, без снимков) | что выбралось (`AfterSetup`) | WS / private, МБ | CPU мс за окна 10 с | ошибок рендер-цикла |
|---|---|---|---|---|
| `dxgi` — текущая конфигурация (Intel) | `D3D11AngleWin32PlatformGraphics` + `DxgiConnection` | 208,9 / 137,2 | 62 / 0 / 0 | 0 |
| `warp-dxgi` — WARP, та же цепочка | `D3D11AngleWin32PlatformGraphics` + `DxgiConnection` | 150,3 / 87,9 | 94 / 0 / 16 | 0 |
| `software` — `RenderingMode=[Software]` | `IPlatformGraphics = null` + `DefaultRenderTimer` | 111,7 / 47,1 | 125 / 125 / 62 | 0 |
| `redirect` — Intel, `CompositionMode=[RedirectionSurface]` | `D3D11Angle…` + `DefaultRenderTimer` | **258,8** / 189,1 | 203 / 94 / 203 | 0 |
| `warp-redirect` | `D3D11Angle…` + `DefaultRenderTimer` | 148,1 / 109,0 | 203 / 78 / 188 | 0 |
| `winui` — Intel, `[WinUIComposition, RedirectionSurface]` | `D3D11Angle…` + `WinUiCompositorConnection` | 214,7 / 139,5 | 422 / 172 / 250 | 0 |
| `warp-winui` | `D3D11Angle…` + `WinUiCompositorConnection` | 172,0 / 97,7 | 1125 / 812 / 734 | 0 |

- Run 1 (со снимком `PrintWindow(PW_RENDERFULLCONTENT)` на 22-й с): `dxgi` 210,8 / 138,1 — 31 / 94 / 188 мс; `warp-dxgi` 153,5 / 90,2 — 266 / 172 / 125; `software` 111,7 / 47,4 — 62 / 172 / 62; `redirect` 265,6 / 185,8 — 172 / 141 / 172; `warp-redirect` 148,9 / 112,2 — 141 / 234 / 172; `winui` 213,3 / 139,1 — 859 / 797 / 703; `warp-winui` 173,5 / 98,9 — 516 / 766 / 750. Память совпадает с run 2 (±5 МБ), CPU — загрязнён снимком (см. §6).
- Снимки run 1: `dxgi`, `warp-dxgi`, `winui`, `warp-winui`, `software` — интерфейс нарисован (129–132 разных цветов по сетке 16 px, доля верхнего 75,4 % — фон темы); `redirect` и `warp-redirect` — 6 цветов, 95,2 % белого (см. §6).
- Логи: во всех режимах Avalonia пишет в лог только старт (943–945 строк, последние — на 10-й секунде: `[Binding]An error occurred binding … 'Value is null.'`, `[Layout]`, `[Visual]`); ни «Unable to …», ни «Exception in render loop» — ни разу.
- Условия прогонов: экран, судя по всему, заблокирован (`GetForegroundWindow() = 0`, `CopyFromScreen` — «The handle is invalid»), то есть окна ни разу не были показаны на реальном экране; для памяти/CPU это не важно, для «нарисовано ли на экране» — важно.

## 5. Из чего состоит память (модули процесса, `Process.Modules` по размеру образа; простой 25 с)

| режим | WS / private | модулей, сумма образов | крупнейшие | по производителям |
|---|---|---|---|---|
| `dxgi` (Intel) | 214,9 / 141,2 | 122, 263,9 МБ | `igc-default64.dll` 80,3 · `igd10umt64xe.DLL` 30,6 · `System.Private.CoreLib` 15,3 · `libSkiaSharp` 9,0 · `windows.storage` 8,8 · `SHELL32` 7,8 · `Avalonia.Base` 6,1 · `av_libGLESv2` (ANGLE) 5,2 · `igd10iumd64` 5,1 · `d3dcompiler_47` 4,5 · `coreclr` 4,5 | Intel 125,8 МБ (11) · Microsoft 101,1 (86) · Avalonia 15,6 (13) · ICU 2,6 · rharness 2,1; потоков 69 |
| `warp-dxgi` | 156,4 / 93,5 | 110, 143,0 МБ | та же база + `d3d10warp.dll` 5,7 · `av_libGLESv2` 5,2 · `d3dcompiler_47` 4,5 · `d3d11` 2,4 · `dcomp` 2,2 | Microsoft 106,0 (85) · Avalonia 15,6; потоков 64 |
| `software` | 111,4 / 46,7 | 103, 122,8 МБ | `System.Private.CoreLib` 15,3 · `libSkiaSharp` 9,0 · `windows.storage` 8,8 · `SHELL32` 7,8 · `Avalonia.Base` 6,1 · `coreclr` 4,5 · `icu.dll` 2,6 · `dwrite` 2,4 · `clrjit` 2,0 · `Avalonia.Fonts.Inter` 1,8 | Microsoft 91,1 (80) · Avalonia 15,6; ни Intel, ни ANGLE, ни d3dcompiler; потоков 20 |

- Управляемая куча (`dotnet-dump collect` → `eeheap -gc`, `software`, простой 25 с): `GC Allocated Heap Size` 6 791 328 Б (6,5 МБ), `GC Committed Heap Size` 6 934 528 Б (6,6 МБ). Значит 112 МБ Software — почти всё нативное: образы .NET/Avalonia/Skia, данные ICU (~30 МБ по разбору сборки 1), кэши шрифтов, кэш Skia.
- Разница Intel ↔ Software ≈ 103 МБ WS ≈ образы драйвера Intel (126 МБ, частично в WS) + ANGLE + d3dcompiler + буферы swap chain и DWM. Разница WARP ↔ Software ≈ 45 МБ — ANGLE + WARP + буферы.

## 6. Странности измерений и ошибки эксперимента (чтобы не повторять)

- `PrintWindow(PW_RENDERFULLCONTENT)` на 22-й секунде сам разгоняет процесс: `dxgi` 31 / 94 / 188 мс против 62 / 0 / 0 без него. Поэтому CPU-колонка run 1 — только для относительного сравнения, канонические числа — run 2.
- `redirect`/`warp-redirect` сняты белыми даже с `HWND_TOPMOST`. Классические захваты (`PrintWindow(0)`, `PrintWindow(1)`, `BitBlt(GetWindowDC)`) белые у **обоих** — и `dxgi`, и `redirect`: редирект-битмап окна не рисуется ни в одном GPU-режиме, картинку композиствует DWM из swap chain. Для `dxgi` DWM-захват (`PrintWindow(2)`) её видит, для `redirect` — нет; на заблокированном экране проверить «нарисовано ли на самом деле» невозможно → пункт чеклиста.
- COM-декларация `IDXGIFactory1` в C# должна включать четыре метода `IDXGIObject` (`SetPrivateData`, `SetPrivateDataInterface`, `GetPrivateData`, `GetParent`) перед `EnumAdapters` — иначе `EnumAdapters1` попадает не в тот слот vtable и возвращает `DXGI_ERROR_INVALID_CALL` (0x887A0001) уже на индексе 0.
- Прочее: `unsafe` без указателей → CS0227; `Marshal.GetObjectForIUnknown`/`ReleaseComObject` под TWaE → CA1416 (нужен `[SupportedOSPlatform("windows")]`); `dotnet-dump analyze` принимает путь к дампу (не `-p`) и `-c` перед каждой командой; `Set-StrictMode -Version Latest` в pwsh валит `$строка.Count`.
