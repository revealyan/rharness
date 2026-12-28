# R0.12c — аудит полировки UI: настройки и диалоги, 2026-12-28

Снимки «до» — headless-кадры `SettingsViewTests*`/`MainWindowTests*`/`RemoteControlViewTests`/`ChatChromeViewTests`
(`RHARNESS_SNAPSHOT_DIR`, 1440×900) на main v0.9.0. Эталоны: Perimeter v2 в Figma (`5IUMNJ5h0uUSMeH4sG6LBw`, «03 · Экраны ·
Десктоп»: 12 «Аккаунты и модели» 35:2082, 14 «Архив и хранение», 15 «Статус» 36:2545, модал 09 30:1880, Toast 22:1118; геометрия
`get_metadata`, шрифты `get_design_context`, токены `get_variable_defs`).

Числа эталона (v2, px): страница — padding 34/26, шапка 58 (заголовок **display/28 SemiBold/34** · подзаголовок label/14 dim через 4 ·
кнопка M 36 справа), до секции 10–16; секция 22 (title/17 SemiBold + label/14 dim через 8), после неё 8, перед 22; **строка-карточка
SettingsRow 66** (py 13 · подпись ui/15 Medium/20 + 2 · подпись meta/13/17 · контрол справа, gap 16; строки вплотную, разделитель — линия
9 %), Field 32 (bg surface-2 `#28282be5` · рамка lineS `#ffffff2b` · r8 · px 10 · текст 15 · шеврон 16 · ширина 220); карточка аккаунта
65–86 (иконка 16 на 15 · текст на 45 · имя 15 · подпись 13–14 dim · контрол справа), между ними 8; таблица «Сессии» — th 29 (meta 13 на 12/6),
tr 38 (label/14 на 9), числа справа; **модал** r20 · padding 20/20/16/20 · bg surface-2 · рамка lineS · заголовок title/20 Bold/26 ·
подзаголовок label/14 dim через 2 · подпись поля meta/13 SemiBold dim + 5 + поле 34 (r10, px 12, 15) · блоки через 12 · футер: слева
meta 13 + иконка 16, справа кнопки M 36 через 8 (Primary — текст 15 SemiBold чернильный `#0d1020`, Secondary 15 Medium); Toast 36.
Токены подтверждены: ui/15 · label/14 · meta/13 · caption **12** (11 нет), line 9 % · lineS 17 %, surface `#1e1e20c7`, surface-2, inline `#2c2c2e`.
Задание: пункт навигации 40 · отступ 12 · иконка 16 в колонке · 14 Medium · выбранное белое 10 % + линия; формы — подпись 13 dim над
полем, поле 32–36, между парами 12; диалоги r16 · padding 20 · кнопки справа 30 пилюли.

## Расхождения (было → надо → правка)

| № | элемент | было | надо | правка |
|---|---|---|---|---|
| 1 | Навигация, «НАСТРОЙКИ» | caption 11, Margin 16 → левый край 16; у пунктов 8 + 12 = 20 | meta 13 dim, на линии иконок пунктов (20) | `Classes="meta"` · `Margin 20,40,20,8` |
| 2 | Навигация, пункт | MinHeight 36, Padding 12,6, Margin 8,2, иконка+текст Spacing 10 | 40 · Padding 12,0 · зазор 4 (Margin 8,2) · иконка 16 в колонке 16 + 12 | `MinHeight 40`, Grid `16,*` ColumnSpacing 12 |
| 3 | Навигация, выбранное | белое 10 % + рамка lineS — уже так | — | без изменений (подтверждено кадром) |
| 4 | Контент вкладки | Padding 24,40,24,16; заголовок `title` 17; подзаголовок caption 11 | 32/40/32/16; display 28 SemiBold; подзаголовок label 14 dim через 4 (v2 шапка 58) | класс `TextBlock.display`, подпись `body2 dim` |
| 5 | Статус вкладки («Найдено: 3 аккаунта», Error) | caption 11 / caption accent 11 | meta 13 (dim) / meta 13 accent | |
| 6 | ComboBox (селекты) | локальный стиль настроек 30 / 14 / r8 / hover 6 %; в Remote — Fluent с белой рамкой; hover красит системным | v2 Field: 32 · 15 · bg surface-2 · рамка lineS · r8 · px 12; hover/focus — «Стекло» | глобальный стиль `ComboBox` в `Steklo.Styles` + токен `StekloFieldBrush`; локальный убрать |
| 7 | TextBox форм | прозрачный без рамки (`TextControl*` Transparent — для композера): поле **не видно**, водяной знак висит в воздухе | Field 34 · bg surface-2 · рамка lineS · r8 · px 10 · 15 · фокус акцентом | класс `TextBox.field` (bg/рамка через свойства, hover/focus — `/template/ Border#PART_BorderElement`) |
| 8 | TextBox поиска | `search` 28 / 13 / прозрачный | 32 / 14 · как Field | `field` + MinHeight 32 |
| 9 | CheckBox | Fluent: системный синий квадрат 20, рамка белая | «Стекло»: рамка lineS, bg прозрачный; выбран — акцент, галка белая | ресурсы `CheckBoxCheck*` в `Steklo.axaml`, стиль 14 / MinHeight 28 |
| 10 | Карточка аккаунта | имя 15 SemiBold · «база» caption 11 · сводка caption 11 · url caption dim · detail caption mono | «база» meta 12 accent · сводка meta 13 · url meta 13 dim · detail meta mono 13 dim (перенос) | |
| 11 | Карточка аккаунта, кнопки | `VerticalAlignment Top`, пилюли 30 | по центру строки (контрол справа по v2) | `Center` |
| 12 | Строка состояния под карточкой | caption 11 ×4 (статус · маска · когда · «харнес не установлен») | meta 13 | |
| 13 | «Модели ▾» | поиск 28/13 · статус caption · строки 28 · имя caption dim · «в базу» 26 · «база» caption | поиск 32/14 · meta 13 · строки 30 · кнопка 28 · meta 12 accent | |
| 14 | «База по умолчанию» | подпись body2 + caption dim; Grid 220,* — селекты слева, разной ширины; MinHeight 32 | строка-карточка: подпись 15 Medium + meta 13 dim слева, Field 220 **справа**, между строками 12, MinHeight 44 | Grid `*,220` RowSpacing 12 |
| 15 | Форма аккаунта / MCP / секреты | подписи caption 11 ЗАГЛАВНЫМИ слева в колонке 140/120/220, RowSpacing 8 | подпись meta 13 dim **над** полем, поле `.field` 34, между парами 12; команда + аргументы — в один ряд двумя колонками | StackPanel Spacing 12, в паре 6 |
| 16 | Кнопки формы | слева, 30 | справа по правому краю карточки (v2: действия справа) | `HorizontalAlignment Right` |
| 17 | Харнесы, карточка | состояние caption · «каталог» caption dim · путь caption mono (клонится) · «ставится…» caption · кнопка Top | meta 13 · meta 13 dim · meta mono 13 dim + `TextWrapping` · meta · кнопка Center; между карточками 8 | |
| 18 | Окружение, таблица | th caption 11 Padding 12,4; строки tile: имя SemiBold 15, версия/путь/назначение caption 11; «Найдено: 1 из 2» caption | th meta 13 dim h 29 (12/6); tr MinHeight 38 (v2 38): имя 15 Medium, версия meta mono 13, путь meta mono 13 dim, назначение meta 13, подсказка meta 13 orange | |
| 19 | MCP / Навыки, реестр и «мои» | id/версия caption mono · описание caption · запуск caption mono · «Мои серверы»: кнопки третьей строкой справа под текстом; кнопка установки Top | meta mono 12 dim · meta 13 (перенос) · meta mono 13 dim · кнопки — справа **на линии имени** (Grid `*,Auto`, Center); кнопка Center | |
| 20 | MCP, значения (`КЛЮЧ` / значение) | 28 / 13 прозрачные | `.field` 34 / 14 | |
| 21 | Супервизор, ключ-значение | подписи caption 11 колонка 200, RowSpacing 6, пути caption mono MaxWidth 460 с многоточием | meta 13 dim колонка 160, RowSpacing 8, пути meta mono 13 dim **переносом** (без MaxWidth) | |
| 22 | Супервизор, подписи | «Статус ещё не получен» · RestartHint · подсказка журнала · «Журнал пуст» — caption | meta 13 dim | |
| 23 | Архив и хранение | подписи caption, значения body2, «дней» caption, строки вперемешку (RowSpacing 6 / отдельные Grid) | подписи meta 13 dim, значения body 15, «дней» meta, строки-карточки MinHeight 44 через 12; селект Field | |
| 24 | «О программе» | подзаголовок caption; ВЕРСИЯ/УСТАНОВКА caption; CheckBox Fluent | label 14 dim; meta 13 dim; CheckBox «Стекло» | |
| 25 | «Общие» | подзаголовок caption; CheckBox с предложением в 120 знаков | label 14 dim; CheckBox коротко + meta 13 dim пояснение | |
| 26 | Диалог «Импорт» | title 17 · sub caption 11 (рвётся на 2 строки) · Padding 18,16 · поиск 30 · строки body2/caption · footer caption · кнопки 28 · «✕» ghost с фоном | title 20 SemiBold · label 14 dim · 20/20/16/20 · поиск `.field` 32 · 15/meta 13 · meta 13 dim · кнопки 30 · «✕» прозрачная | |
| 27 | Диалог «Remote control» | то же; подписи body2; чекбоксы Fluent; «Выключить через» — подпись слева от селекта; «Копировать»/адреса/«Отозвать» 26; кнопки 28 | title 20; подписи meta 13 SemiBold dim; чекбоксы «Стекло»; подпись над селектом Field 180; кнопки 28; футер 30 | |
| 28 | Первый запуск | title 24; пояснения caption; третья строка рендерится жирнее (headless; проверить живьём) | display 28; meta 13 dim | |
| 29 | Экран соединения | title 17; caption | display 28; label 14 dim; карточка ошибки — meta 13 dim | |
| 30 | Карточка обновления / тосты | «ОБНОВЛЕНИЕ» caption accent; ссылки 13 | meta 12 accent; ссылки 14 | |

Ошибка R0.7b (вне полировки): «Файлы» живьём показывают и дерево, и строку «Выберите папку проекта…» — `FilesViewModel.HasProject`
вычисляемое без уведомления; вид создаётся в черновике без проекта и больше не пересчитывает `IsVisible`. Правка: `PropertyChanged` в `Reset()`
(вызывается из `Rebind()` при смене папки).

## Не трогаю (структура, не полировка)

Ширина колонки навигации 220 и «← на главную» внизу (в v2 настройки — пункты сайдбара); карточки-строки отдельными `Border.card`
состояния под карточкой аккаунта (v2 — статус внутри строки); заголовки секций 15 SemiBold (задание; v2 17); кнопки 30 (v2 36 — общая развилка
R0.12b); текст Primary-кнопки белый (v2 чернильный на акценте — общий токен); подзаголовок и подсказки на каждой вкладке (в v2 один заголовок);
счётчики «Уже импортировано» слева в футере (v2 — meta слева, так же).
