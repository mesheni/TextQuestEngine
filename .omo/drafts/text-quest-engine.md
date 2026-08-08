---
slug: text-quest-engine
status: awaiting-approval
intent: unclear
pending-action: план .omo/plans/text-quest-engine.md написан (DONE), ждём явного «окей» пользователя; при одобрении пользователь запускает `$start-work` для исполнения (исполнение — работа worker'а, НЕ этого планировщика).
approach: Собственный консольный IF-движок на C# (.NET 8 LTS). Spectre.Console для рендеринга/ввода. Собственный JSON node-graph формат историй (System.Text.Json). Цикл движка input->update->render с адаптером IRenderer. Menu-first ввод (SelectionPrompt) + опциональный глагольный парсер. Иммутабельный-ish GameState + сохранения/загрузка снимков. xUnit unit + golden-state replay-тесты. Поставляется один полноценный демо-квест.
---

# Драфт: text-quest-engine

## Components (реестр топологии)
| id | результат (одной строкой) | status | путь доказательств |
| --- | --- | --- | --- |
| C1 | Ядро движка: цикл (input->update->render), GameState, save/load, диспетчер команд | active | будет в src/TextQuestEngine/Core/ |
| C2 | Модель истории + загрузчик: типы node-graph + JSON-загрузчик (собственный формат) | active | src/TextQuestEngine/Stories/ |
| C3 | Рендерер: абстракция IRenderer + SpectreConsoleRenderer (печатная машинка, панель, markup, figlet, ascii, region) | active | src/TextQuestEngine/Rendering/ |
| C4 | Ввод/меню: выбираемые списки выборов, хоткеи, типизированный парсер глагол+объект | active | src/TextQuestEngine/Input/ |
| C5 | Демо-история: полноценный квест, упражняющий ветвление/флаги/условия/инвентарь/сохранение | active | stories/<demo>/story.json |
| C6 | Scaffold решения + тесты: layout .sln, xUnit unit + golden-state replay-тесты | active | tests/TextQuestEngine.Tests/ |

## Open assumptions (объявленные дефолты)
| допущение | принятый дефолт | обоснование | обратимо? |
| --- | --- | --- | --- |
| target framework | net8.0 LTS | самый стабильный, широко поддерживается, Spectre.Console поддерживает | да, бампнете позже |
| основная библиотека рендеринга/ввода | Spectre.Console (единственная зависимость) | индустриальный стандарт для красивого консольного вывода в C#; Terminal.Gui/SharpConsoleUI — полноценные TUI-тулкиты = избыточны для IF-движка | да, сменить адаптер |
| формат историй | собственный JSON node-graph + тонкий интерпретатор (НЕ Ink-рантайм вшит) | формулировка «мы пишем движок» => владение им — суть; Ink на будущее как опциональный адаптер | да, добавить Ink-адаптер позже |
| сериализация | System.Text.Json | встроенный, версо-толерантный, достаточен для снимков состояния + графов узлов | да, MessagePack позже |
| стиль ввода | menu-first (выбираемые списки выборов через SelectionPrompt) основноy; типизированный парсер глагол+объект второстепенный | самый доступный для игроков; меню работает в любом терминале | да |
| тестирование | xUnit (+ встроенные Assert.*; без FluentAssertions из-за её лицензии v8) | стандарт экосистемы .NET; встроенные assert'ы лицензионно-свободны | да |
| виды тестов | unit-тесты для чистой логики + golden-state replay-тесты для скриптов | повторяют детерминированные входные последовательности против ожидаемых снимков GameState | да |
| фейковый терминал | Spectre.Console.Testing.TestConsole | позволяет тестам ассертить выведенное и промпты без реального терминала | да |
| эффект печатной машинки | async посимвольно Task.Delay, настраиваемая скорость, выключен в тестах через RendererOptions | классическая IF-эстетика | да |
| layout проекта | единственное решение src/TextQuestEngine, stories/<game>/story.json + saves/, tests/TextQuestEngine.Tests | чёткое разделение движок vs контент | да |
| формат сохранений | JSON-снимок GameState, версионированная схема v1 | минимально, дебажимо | да |
| демо-квест | ДА, один ~12-15 узлов, упражняющий все функции | движок только «приемлемый продукт», если он запускает реальную историю | да |

## Findings (со ссылками - path:lines)
- Spectre.Console: github.com/spectreconsole/spectre.console. Markup `[red]text[/]`, Panel, Rule, Table, BarChart, BreakdownChart, CanvasImage, FigletText, SelectionPrompt<T>, MultiSelectionPrompt, TextPrompt, ConfirmationPrompt, Status, Progress, LiveDisplay, GridLayout. Определяет возможности терминала, понижает цвета кросс-платформенно (Windows Terminal, conhost, Linux, Mac). Поддержка 3/4/8/24-bit цвета. Вдохновлён Python Rich. (результат websearch + знания)
- Spectre vs Terminal.Gui vs SharpConsoleUI (nickprotop.github.io/ConsoleEx COMPARISON.html): Spectre = «принтер — красивый вывод, уходит скроллом»; Terminal.Gui = «диалоговое окно / полноэкранные формы»; SharpConsoleUI = «десктоп / перекрывающиеся окна». Spectre — правильный уровень для IF-движка (скроллящееся повествование + меню выборов). Terminal.Gui/SharpConsoleUI избыточны; они также блокируют Spectre markup в интерактивных контролах.
- Интероп-мост Terminal.Gui + Spectre Terminal.Gui.Interop.Spectre (PR #5393, смержен) существует, но для полноэкранных TUI-приложений — здесь не нужен. (github.com/spectreconsole/spectre.console issue #2128)
- Ink (inkle): исходник=.ink -> скомпилированный JSON; рантайм ink-engine-runtime ЕСТЬ C#, MIT, атрибуция не требуется, ветвление/переменные/условия first-class, Inky-редактор для не-программистов. СИЛЬНЕЙШИЙ опция среди существующих форматов. (librarian bg_ff74ade7 проверен, ink LICENSE.txt MIT)
- Yarn Spinner: .yarn -> bytecode/JSON через ANTLR C#-компилятор, MIT, screenplay-синтаксис; экосистема тяготеет к Unity/Godot. (librarian, YarnSpinner LICENSE.md MIT)
- Twine: редактор GPL-3.0, JS/HTML-рантайм, нет C#-парсера; SugarCube BSD-2 но только JS. Вердикт: плохая подгонка. (librarian, klembot/twinejs GPL-3, sugarcube BSD-2)
- ПРИМЕЧАНИЕ: Мы НЕ вшиваем Ink (см. допущение) — оставляем как опциональный адаптер на будущее, потому что цель — написать собственный движок.
- Референсные C# IF-движки: NetAF (Game, Room, Exit, Item, PlayableCharacter, NonPlayableCharacter, IInterpreter, frames, persistence, GameConfiguration, Game.Execute()), GRIF (.NET 8, GrifLib, IFGame, IFParser, IO, .grod текстовые скрипты), Heretic.InteractiveFiction (фиксированные глаголы + парсер + система событий). (librarian bg_7a01a477 проверен)
- Архитектурный паттерн: фиксированный input->update->render; рендерер за IRenderer/ConsoleAdapter чтобы консольный таргет разделял цикл; иммутабельный-ish снимок GameState = id текущего узла + HashSet посещённых + флаги/переменные-словари + List<Item> инвентарь; сериализовать ТОЛЬКО состояние (не граф узлов) для сохранений. (librarian)
- Граф узлов: Node{Id, Text, List<Choice>}, Choice{Label, Condition(State)->bool, SideEffects(State), TargetNodeId}; рёбра — чистые функции состояния для тестируемости и storage-дружелюбности. (librarian)
- Рендер печатной машинки: IAnsiConsole-независимый async-эффект, посимвольный Task.Delay между AnsiConsole.Write, выключен в тестах. (librarian)
- Тестирование: xUnit + golden-state replay-тесты; фейковый терминал через AnsiConsole.Create(TestableConsole) или мок адаптера. (librarian)

## Decisions (с обоснованием)
- СОБСТВЕННЫЙ движок + собственный JSON-формат историй (не Ink): чтит формулировку «мы пишем движок», полный контроль, полная тестируемость; Ink-адаптер зарезервирован как опциональная будущая фаза (не добавляем сейчас; избегает ещё одного рантайма).
- Spectre.Console единственный (не TG/SharpConsoleUI): правильный уровень; единственная зависимость, AOT-trimmable-friendly, кросс-платформенный.
- net8.0 LTS: стабильность важнее новизны.
- Menu-first ввод: широкий охват терминалов/игроков; типизированный глагольный парсер — второстепенный опциональный слой для ощущения «настоящего» текстового приключения.
- Демо-квест поставляется с движком: «приемлемый продукт» должен запускать реальную историю end-to-end.

## Scope IN
- C#-решение TextQuestEngine.sln, проект src/TextQuestEngine (net8.0, библиотека + вход Program.cs), tests/TextQuestEngine.Tests.
- NuGet-зависимости: Spectre.Console; тесты: xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk, Spectre.Console.Testing. (БЕЗ FluentAssertions — лицензия v8 изменилась.)
- Ядро: IEngine, Engine (цикл), GameState, SaveManager, ISaveManager, IInput, Command union, IRenderer, RendererOptions.
- Истории: StoryDocument, Node, Choice, выражение Condition, список SideEffect, StoryLoader (System.Text.Json), StoryValidator (уникальность id, обнаружение висячих таргетов).
- Рендеринг: IRenderer, SpectreConsoleRenderer, RendererOptions (скорость печатной машинки, стиль панели), эффект печатной машинки, панели, правила, markup-проход, Figlet-заголовок, ASCII-арт-блок, region-layout (header/body/footer).
- Ввод: ChoiceMenu (оборачивает SelectionPrompt), HotkeyMap, CommandParser (глагол+объект -> типизированная команда), yes/no через ConfirmationPrompt.
- Условия/сайд-эффекты: мини-модель выражений (set флаг / unset / has флаг / eq перем / gt / lt / add инвентарь / remove инвентарь / goto) — НЕ полноценный скриптовый язык; достаточно для формата.
- Сохранение/загрузка: JSON-снимок v1, версионированный; autosave-слот + именованные слоты; загрузка при старте.
- Демо-история «Фонарь» (~12-15 узлов), упражняющая: ветвление >=3 концовок, флаги, условия, инвентарь (подобрать + использовать для разблокировки узла), сохранение и возобновление.
- CI-ready: `dotnet build` + `dotnet test` чисто из корня репо; README с инструкциями запуска.

## Scope OUT (Must NOT have)
- Не Ink/Yarn/Twine-рантайм, вшитый в движок (только собственный формат). Ink-адаптер — только отложенная будущая фаза, НЕ в этом плане.
- Не полноэкранный TUI (Terminal.Gui/SharpConsoleUI), не перекрывающиеся окна, не мышь, не попиксельный композитинг.
- Не система realtime-анимаций / 60 FPS-цикл; печатная машинка — единственная «анимация».
- Не скриптовый язык / не интерпретатор Lua/Python; не произвольное исполнение кода из историй.
- Не сеть/мультиплеер, не облачные сохранения.
- Не GUI (WPF/Blazor/Avalonia) — только консоль (несмотря на абстрактность IRenderer, сейчас поставляется только ConsoleRenderer).
- Не CI YAML-пайплайн в этом плане (только CI-ready сборка, не полноценный GitHub Actions workflow).
- Не фреймворк локализации/i18n (хардкод русских/английских строк — ок для демо).
- Не система ассет-паков (изображения/аудио) — только ASCII-арт-блоки.

## Open questions
- Не осталось — все дефолты приняты по UNCLEAR-маршрутизации. Вынесены в TL;DR для вето.

## Log авто-проверки (протокол UNCLEAR)
- Metis gap-analysis (обязательно): запущен bg_86faa3ac → 25 замечаний. Влито: абстрактные (не sealed) базы record union'ов Condition/SideEffect/Command; убран дубликат FlagIsSet; перенесены абстракции IRenderer/RendererOptions/IInput/Command/ISaveManager в T7 (разорвана круговая T7↔T11); GameState.ValueComparer; Visited → IReadOnlyList для дружелюбности к STJ; ConsoleInput использует инстансный ConfirmationPrompt, не статический AnsiConsole.Confirm; убраны CanvasImage & FluentAssertions; .gitignore перенесён в T1; конкретный пример story.json v1; алгоритм BFS-достижимости; явный savesRoot + AppContext.BaseDirectory; OutputType=Exe.
- Двойная высокоточная проверка (авто, не Trivial) — проход 1 из 2: нативный Momus bg_66cec85c → вердикт OKAY с ~13 замечаниями. Влито: async IRenderer (Task-возвращающие методы, включая NodePanelAsync) + async-цикл Engine (`RunAsync`); исправлено `Command`/`Condition`/`SideEffect` база = abstract; убран `ICommandDispatcher`; enum PanelBorderStyle ФИКСИРОВАН (без решения worker'а); Content+Link (не None+LinkBase) для copy-to-output story.json в ОБА csproj; SaveManager storyId = `story.Id.ToString()`; T14 использует ScriptedInput (фейковый IInput) вместо реального SelectionPrompt/PushText для детерминированных replay; T11 использует TestConsole.Input.PushKey (DownArrow+Enter) для реального теста меню.
- Двойная высокоточная проверка — проход 2 из 2 (внешний Codex CLI на gpt-5.5 xhigh в изолированном workspace): НЕ ЗАПУЩЕН в этом окружении (Codex CLI не подключён). Если пользователь хочет второй проход, можно вызвать в момент утверждения; нативный Momus-вердикт уже OKAY. Записано прозрачно согласно протоколу dual-review.

## Approval gate
status: awaiting-approval
pending-action: план .omo/plans/text-quest-engine.md написан (DONE + Metis + нативный Momus fold-in'ы применены + перевод на русский), ждём явного «оке» пользователя; при одобрении пользователь запускает `$start-work` для начала исполнения (исполнение — работа worker'а, НЕ этого планировщика).
approach: см. "approach" в frontmatter выше. Пользователь ветирует любой принятый дефолт на шлюзе через human TL;DR.

## RunNotes
- 2026-08-08 (T1 scaffold): Spectre.Console **0.57.2** — последняя стабильная на nuget.org (проверено по api.nuget.org/v3-flatcontainer/spectre.console/index.json; 0.57.3-alpha.0.7 — превью, не стабильная). Тестовые пакеты: xunit 2.9.3, xunit.runner.visualstudio 3.0.2, Microsoft.NET.Test.Sdk 17.13.0, Spectre.Console.Testing 0.57.2.
