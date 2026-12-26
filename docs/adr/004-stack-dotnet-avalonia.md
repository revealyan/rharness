# АДР-004. Стек — .NET 10 на все части, UI — Avalonia

2026-12-21

```
Контекст: нужен нативный десктоп с анимациями без WebView; позже возможны TUI, веб, мобильный клиент; логика клиента — в шаред-библиотеках. Развилка: .NET + Avalonia / Rust + GPUI или Iced / Flutter; внутри .NET — WPF / Avalonia / WinUI 3 / MAUI.
Решение: .NET 10 (SDK 10, CPM) на супервизор, адаптеры, протокол, клиент, presentation, десктоп, тесты. UI — Avalonia: композитор (анимации на потоке рендера), Windows/Linux/macOS/WASM/iOS/Android, NativeAOT. Сборки: Protocol → ни от кого; Client → Protocol; Presentation → Client, Protocol; Supervisor → Protocol, Adapters; Desktop → Presentation (+Avalonia); ниже Desktop Avalonia не знает никто. Бюджет ресурсов: десктоп ≤230 МБ / 0% CPU в простое, супервизор ≤50 МБ — smoke-тест; Workstation GC, ReadyToRun/AOT, source-gen JSON, без polling.
Последствия: один язык — переиспользование в рамках сборок, экосистема владельца; мобильный и WASM-клиент — отдельный UI поверх Presentation, гейт — удалённый доступ (развилка 10). Цена: память +50–80 МБ к Rust, каталог контролов меньше WPF, свой diff-viewer.
Отвергнуто: Rust — порог и потеря экосистемы ради памяти, не видимой рядом с харнесами; Flutter — второй язык, шаред-библиотека только как протокол; WPF — только Windows, Storyboards на UI-потоке; WinUI 3 — runtime, упаковка, темп WinSDK; MAUI — WinUI 3 плюс мобильная прослойка без Linux и WASM.
Откат: UI-фреймворк живёт в одном проекте Desktop — замена не трогает Protocol/Client/Presentation; язык меняется только вместе со всем стеком.
```
```
Поправка 2026-12-26: бюджет памяти десктопа поднят со 150 до 230 МБ (владелец). Замер сборки 1: 211 МБ, из них вся наша логика 13 МБ, остальное — пол пустого окна Avalonia на GPU (драйвер, шрифты, ICU) — 177 МБ. Без GPU / при недоступности GPU-отрисовки программный рендер даёт ~108 МБ ценой CPU на анимации — ресерчится отдельно (references.md, «Надо доизучить»: поведение без GPU, в RDP/VM, на слабых машинах; авто-выбор режима отрисовки).
Поправка 2026-12-26 (ночь): без GPU приложение работает само (ресерч — `references-2/no-gpu.md`): программый адаптер Windows (WARP) есть на всех Windows 8+, наша композиция DXGI на нём даёт 150 МБ и 0 % CPU; единственный опасный случай — падение swap chain на первом кадре (пустое окно, AvaloniaUI/Avalonia#23196) — от него страховка `RenderHealthMonitor`: ≥ 5 «Exception in render loop» за 15 с → метка и один перезапуск в `--rendering=software`. Правила выбора (`RenderModeSelector`): `--rendering=auto|gpu|software` (или `RHARNESS_RENDERING`); в авто — метка «падал», сеанс без дисплея или RDP → software. Для software-режима «0 % CPU в простое» считается как «≈ 0» (замер 0,6–1,2 % одного ядра — источник не найден, вопрос открыт); GPU-режим — как раньше, строго.
```
