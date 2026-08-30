# TextQuestEngine: багфиксы + полноэкранный TUI

## Контекст

Аудит нашёл 1 критичный баг движка (`Goto`-эффект затирается), 1 критичный пробел (глагольный режим save/load/inventory/help написан, но не подключён — игроку физически недоступен), 5 мажорных проблем (краши на битых сейвах/необъявленных переменных/null-полях, отсутствие UTF-8, пробелы валидатора) и ряд минорных. Поверх этого переводим UI с «скроллящегося потока + SelectionPrompt» на полноэкранный TUI на уже подключённом Spectre.Console 0.57.2 (без новых зависимостей), со своим key-driven меню — это заодно делает хоткеи реальными и убирает баг `IndexOf` на дубликатах выборов.

## Часть A — багфиксы (критичные + мажорные)

**A1. `Goto`-редирект (критичный)** — `src/TextQuestEngine/Core/Engine.cs:137-145`:
- В `ApplyChoice` определить фактическую цель: если среди эффектов есть `Goto` — берём его `TargetNodeId` (последний), иначе `choice.TargetNodeId`. Применить эффекты, затем `Goto(landed).MarkVisited(landed)` — сейчас `MarkVisited` помечает узел выбора, а не узел приземления.
- Симметрично исправить `StoryValidator.cs:43-46`: флаг `ending` атрибутирует узел приземления (с учётом `goto`-редиректа), а не `choice.TargetNodeId` (сейчас даёт ложное предупреждение MissingEndingFlag).
- Тест: выбор с `Goto ≠ target` → движок попадает в goto-узел, Visited содержит его, а не target.

**A2. Обработка исключений вместо крашей**:
- `Engine.HandleLoadAsync` (`Engine.cs:168-180`): дополнительно ловить `JsonException`, `InvalidOperationException`, `IOException` → сообщение «Слот повреждён или из другой истории», цикл продолжается.
- `Engine.RunAsync`: фильтрация выборов (`Engine.cs:70`) и `ApplyChoice` — обёрнуть в try/catch `KeyNotFoundException` → «Ошибка истории: переменная 'X' не задана» + `EngineResult.Error`.
- `Program.cs:23-32`: в try/catch загрузки истории добавить `ArgumentException` (null `label` в story.json) и `IOException`/`UnauthorizedAccessException`; обернуть `engine.RunAsync()` в catch-all → красное сообщение, exit 1.

**A3. UTF-8 (мажорный)** — `Program.cs`: в самом старте задать `Console.OutputEncoding/InputEncoding = Encoding.UTF8` в try/catch, пропуская при перенаправленных потоках (иначе «—» и кириллица превращаются в `?` на CP866-консолях).

**A4. Валидатор (мажорный)** — `Stories/Validation/StoryValidator.cs`:
- Ошибка, если `startNodeId` отсутствует в `Nodes`.
- Ошибка на пустой/whitespace `label` выбора.
- Предупреждение о дублирующихся `label` внутри узла.

**A5. SaveManager (мажорный)** — `Core/Saving/SaveManager.cs`:
- Проверка `schemaVersion == 1` при Load → внятная ошибка для будущих версий схемы.
- Санитизация имени слота: запрет `/ \ ..` и пустых → `ArgumentException` (движок покажет «Недопустимое имя слота»).
- Атомарная запись: temp-файл + `File.Move(overwrite: true)`.

**A6. Дешёвые минорные по ходу**:
- `Look` (`Engine.cs:107-109`): убрать двойной рендер (цикл и так перерисовывает узел).
- Токенизатор печатной машинки (`SpectreConsoleRenderer.cs:19,215`): `[[` обрабатывать как литеральный `[`, а не тег (сейчас — краш «Unbalanced markup»).
- Сообщение о сохранении (`Engine.cs:157`): показывать имя слота, а не абсолютный путь в `bin/`.
- Голое `load` без слота (`CommandParser.cs`): убрать дубль «Подсказка…» + «Неизвестная команда» (одна подсказка вместо двух сообщений).
- `GoldenReplayTests`: заменить вакантный `Assert.DoesNotContain(console.Output…)` на проверку записанных `AvailableCalls` (реальное доказательство гейтинга).
- Извлечь парсинг CLI из top-level `Program.cs` в тестируемый `CliOptions.Parse(args)` (заодно чинит несогласованность case-sensitivity `--story`/`--no-typewriter`).

## Часть B — TUI (Spectre.Console, полноэкранный)

**Архитектура.** Промпты Spectre (`SelectionPrompt`/`TextPrompt`) не совместимы с активным Live-регионом, поэтому ввод — собственный цикл `console.Input.ReadKey(true)`, а экран — персистентный `Layout`, обновляемый через `LiveDisplayContext.Refresh()` с `AutoClear(true)`. Движковый цикл `Engine.RunAsync` и абстракции `IRenderer`/`IInput`/`Command` сохраняются — меняются только реализации.

**Новые файлы** (namespace `TextQuestEngine.Tui`):
- `TuiShell.cs` — владеет `Layout` и Live-контекстом. Раскладка: header (название+автор), body (панель узла с typewriter — переиспользуем логику `Tokenize`/`Wrap`, вынеся её в общий хелпер `Rendering/MarkupTokenizer.cs`), sidebar (инвентарь/переменные/счётчик посещённых), строка transient-сообщений (сюда пишется всё через `WriteMarkupAsync`), footer (меню/ввод/подтверждение). Методы: `ShowNodeAsync`, `SetMessage`, `SetMenu`, `ShowHelpOverlay` и т.п.
- `TuiRenderer.cs : IRenderer` — `WriteMarkupAsync` → строка сообщений; `NodePanelAsync` → обновление body с посимвольной анимацией через Refresh; `FigletTitleAsync` — сплэш до входа в Live (как сейчас).
- `TuiInput.cs : IInput` — режимный футер:
  - *Menu*: ↑/↓/Enter → `Choose(index)` (индекс трекается напрямую — дубликаты выборов больше не путаются); Q/Esc → inline-подтверждение «Выйти? y/n» (без `ConfirmationPrompt`).
  - *Хоткеи — теперь настоящие*: S — сохранить (ввод имени слота, Enter = autosave), L — меню слотов из `ISaveManager.ListSlots()` (наконец подключаем), I — инвентарь, H или ? — оверлей справки, F — free-text режим.
  - *TextInput*: inline-ввод строки в футере (`>`-промпт, Backspace/Esc/Enter), Enter → `CommandParser.ParseAsync` — глагольный режим подключён в продакшн.
  - *Slots*: меню сохранений + «отмена».
  - Ctrl+C: `Console.CancelKeyPress` → токен → возврат `Quit`.

**Program.cs**: по умолчанию собирается TUI-комбинация (shell + `TuiRenderer` + `TuiInput`); новый флаг `--plain` включает старый потоковый режим (`SpectreConsoleRenderer` + `ConsoleInput`) — фолбэк для неинтерактивных консолей, заодно сохраняет жизнь всем существующим тестам рендера/меню.

## Часть C — тесты

- Новые: движковый тест `Goto ≠ target`; Load битого JSON/чужого storyId в `Engine`; SaveManager (schemaVersion, санитизация); валидатор (startNodeId, пустой label, дубликаты label); `TuiInput` через `TestConsole.Input.PushKey(...)` (стрелки+Enter, S/L/I/H/F-потоки, Esc-поведения); `TuiShell`/`TuiRenderer` в instant-режиме; `CliOptions.Parse`.
- Существующие: остаются зелёными (`--plain`-классы не удаляются); `GoldenReplayTests` — точечная починка вакантной проверки.

## Часть D — документация

README: описание TUI и реальных хоткеев, free-text режим (теперь правда), `--plain`, фактический путь сейвов (`AppContext.BaseDirectory` + MD5-GUID каталог storyId), `go` пометить как зарезервированный.

## Порядок работ и верификация

1. A1–A6 багфиксы + тесты → `dotnet test` зелёный после каждого блока.
2. Вынос `MarkupTokenizer`, затем `TuiShell` → `TuiRenderer` → `TuiInput` + тесты.
3. Программа: кодировка, `--plain`, сплэш, отмена.
4. README, финальные `dotnet build` + `dotnet test` + ручной смоук `dotnet run` (прогон «Фонаря» до концовки, save/load, F-режим).

**Риски:** поведение `Live + AutoClear` в `TestConsole` потребует инстант-режима в тестах (typewriter=0, как уже принято); resize терминала меньше контента — Accept: Spectre обрежет, не крашит; изменение семантики `Goto` не ломает golden-файлы (в демо goto-цель совпадает с целью выбора).