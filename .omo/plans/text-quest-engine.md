# text-quest-engine - Work Plan

## TL;DR (Для людей)
<!-- Обычный язык для не-инженера: БЕЗ путей к файлам, БЕЗ номеров todo, БЕЗ имён волн/агентов/инструментов. -->

**Что вы получите:** Рабочий консольный движок для текстовых приключений на C#: читает файлы историй в простом JSON-формате, выводит повествование в стилизованных панелях с эффектом печатной машинки и ASCII-арт заголовком, позволяет игроку выбирать ветвления из меню (или вводить глагольные команды вроде «look»/«inventory»/«save»), хранит флаги/переменные/инвентарь и поддерживает сохранение+загрузку прогресса. В комплекте — одна полноценная демо-история («Фонарь») с несколькими концовками, так что движок демонстрируемо является готовым продуктом, а не просто библиотекой.

**Почему такой подход:** Два ключевых решения: (1) **собственный движок + собственный JSON-формат историй вместо встраивания существующего IF-рантайма вроде Ink** — вы сказали «мы пишем движок», поэтому владение парсером, моделью состояния и графом истории держит эту цель честной и полностью тестируемой; Ink остаётся доступным как опциональный адаптер на будущее, а не вшитой зависимостью. (2) **Spectre.Console как единственная зависимость рендеринга/ввода** — это индустриальный стандарт C#-библиотеки для красивого консольного вывода (панели, markup-цвета, фигурный текст, выбираемые меню) правильного уровня для скроллящегося IF-движка; полноэкранные TUI-тулкиты были бы избыточны.

**Чего план НЕ делает:** Не встраивает Ink/Yarn/Twine/Terminal.Gui; не превращается в полноэкранный оконный TUI с мышью; не запускает произвольный скриптовый код из историй; не включает мультиплеер/сеть/облачные сохранения и CI-пайплайн.

**Объём работ:** Средний
**Риск:** Низкий — greenfield-бутстрап на стабильном стеке (.NET 8 LTS + Spectre.Console); единственный дизайн-риск — форма v1 story.json, она маленькая и полностью наша, так что обратима.
**Решения, принятые за вас:** (приняты, потому что бриф был открытым; ветируйте любое — переключусь на режим «спрашивать, а не предполагать»)
- Target framework: **.NET 8 LTS** (не 9/10). Обратимо: бампнете позже.
- Библиотека рендеринга/ввода: только **Spectre.Console** (без Terminal.Gui/SharpConsoleUI). Обратимо через адаптер `IRenderer`.
- Формат историй: **собственный JSON node-graph + тонкий интерпретатор** — НЕ Ink-рантайм вшит. Чтит «мы пишем движок». Ink остаётся опциональным будущим адаптером. Обратимо.
- Сериализация: **System.Text.Json** для снимков состояния (без MessagePack). Обратимо.
- Стиль ввода: **menu-first** (выбираемые списки вариантов) как основной; глагольный парсер «verb+object» («look», «inventory», «save») как второстепенный режим. Обратимо.
- Тесты: **xUnit + встроенные `Assert.*`** (без FluentAssertions — её v8-лицензия изменилась; встроенные assert'ы xUnit лицензионно-свободны). Golden-state replay-тесты для демо-истории. Обратимо.
- Эффект печатной машинки: async посимвольно, настраиваемый, в тестах выключен. Обратимо.
- Демо-квест поставляется с движком: «Фонарь» (~12-15 узлов) с несколькими концовками, флагами, инвентарём и save/resume. Обратимо.
- Layout: единственное решение `src/TextQuestEngine` (движок) + `stories/<game>/story.json` (контент) + `tests/TextQuestEngine.Tests`. Обратимо.

> Я отнёсся к этому как к открытой задаче и выбрал дефолты; если у вас был конкретный результат на уме (например, вы ДЕЙСТВИТЕЛЬНО хотите встроенный Ink, или Terminal.Gui на весь экран, или другую версию .NET), скажите — и я перепланирую как clear-intent интервью.

Ваш следующий шаг: **утвердить** план (или ветировать любое решение выше), затем он авто-запускает состязательную проверку, и вы стартуете исполнение через `$start-work`. Полная детализация исполнения ниже.

---

> TL;DR (машинный): Средний объём, Низкий риск; поставляет .NET 8 консольный IF-движок (Spectre.Console + собственный JSON-формат + System.Text.Json сохранения + демо-квест) за 15 todo в 4 волны, с xUnit golden-state тестами.

## Scope
### Must have
- C#-решение `TextQuestEngine.sln` в корне репо с проектом `src/TextQuestEngine` (`net8.0`, `OutputType=Exe`, `Program.cs` запускает демо-историю) и `tests/TextQuestEngine.Tests` (`net8.0`, xUnit).
- NuGet-зависимости (движок): `Spectre.Console` (зафиксируйте выбранную при restore версию в `RunNotes` драфта). Тесты: `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `Spectre.Console.Testing` (даёт `TestConsole` для тестов со скриптованным вводом/захватом вывода). БЕЗ FluentAssertions, Terminal.Gui, Ink/Yarn, MessagePack, Markdig.
- Ядро движка (`src/TextQuestEngine/Core/`): `IEngine`, `Engine` (фиксированный async-цикл input -> update -> render), абстрактный `Command` base record + sealed-подтипы, `IRenderer` (минимальный интерфейс на стороне движка, async-aware), `RendererOptions` (с enum `PanelBorderStyle` без зависимости от Spectre, маппится в Spectre в имплементации), `IInput`, `GameState`, `SaveManager` (реализует `ISaveManager`).
- Истории (`src/TextQuestEngine/Stories/`): `StoryDocument`, `Node`, `Choice`, абстрактные `Condition`/`SideEffect` + sealed-подтипы, `StoryLoader` (System.Text.Json, v1-форма), `StoryValidator`, `Evaluator` условий/сайд-эффектов (чистые функции).
- Рендеринг (`src/TextQuestEngine/Rendering/`): `SpectreConsoleRenderer` реализует `IRenderer`; async-эффект печатной машинки, панели, правила, markup-проход, Figlet-заголовок, ASCII-арт-блок (`Panel` из preformatted-текста), region-layout (header/body/footer). БЕЗ `CanvasImage` (это пиксельная отрисовка изображений; мы используем только ASCII-блоки).
- Ввод (`src/TextQuestEngine/Input/`): `ConsoleInput` реализует `IInput` (оборачивает `SelectionPrompt<Choice>` + `ConfirmationPrompt` через инжектируемый `IAnsiConsole`), `HotkeyMap`, `CommandParser` (глагол+объект).
- Мини-модель условий/сайд-эффектов (set/unset флаг, has флаг, eq/gt/lt перем., add/remove инвентарь, goto) — НЕ скриптовый язык. Контракты: отсутствие ключа в `Flags` → `false`; отсутствие ключа в `Vars` → бросает `KeyNotFoundException` (без молчаливого дефолта числовых переменных).
- Сохранение/загрузка: `SaveManager` конструируется с явным путём `savesRoot`; JSON-снимок v1 только `GameState` (STJ-дружественные типы: `Visited` — `IReadOnlyList<string>`), версионированная схема, autosave-слот + именованные слоты, загрузка при старте, защита от чужой истории.
- Демо-история `stories/TheLantern/story.json` (~12-15 узлов), упражняющая: ветвление с ≥3 концовками, флаги, условия, инвентарь (подобрать + использовать предмет для разблокировки узла), save+resume; копируется в build-вывод через `<Content Include="../../stories/TheLantern/story.json" CopyToOutputDirectory="PreserveNewest" Link="stories\TheLantern\story.json" />` в ОБА csproj-файла, чтобы `Program.cs` нашёл её рядом с exe; с аргументом `--story <path>` для переопределения.
- CI-ready: `dotnet build` и `dotnet test` проходят чисто из корня репо. README с инструкциями. `.gitignore` создаётся при scaffolding.

### Must NOT have (защитные ограждения, anti-slop, границы скоупа)
- БЕЗ Ink/Yarn/Twine-рантайма, вшитого в движок — только собственный JSON-формат. Ink-адаптер отложен (НЕ в этом плане).
- БЕЗ полноэкранного TUI (Terminal.Gui / SharpConsoleUI / XenoAtom), БЕЗ перекрывающихся окон, БЕЗ мыши, БЕЗ попиксельного композитинга.
- БЕЗ realtime-анимаций / 60 FPS-цикла; печатная машинка — единственная «анимация».
- БЕЗ скриптового языка, БЕЗ интерпретатора Lua/Python/eval, БЕЗ произвольного исполнения кода из историй.
- БЕЗ сети / мультиплеера / облачных сохранений.
- БЕЗ GUI-таргетов (WPF/Blazor/Avalonia). `IRenderer` абстрактный, но сейчас поставляется только `SpectreConsoleRenderer`.
- БЕЗ CI YAML-пайплайна (GitHub Actions workflows). Только CI-READY сборка.
- БЕЗ i18n / фреймворка локализации; хардкод строк допустим.
- БЕЗ ассет-паков / отрисовки изображений (`CanvasImage` / Sixel); только ASCII-арт-блоки.
- БЕЗ FluentAssertions (лицензия изменилась в v8); используйте встроенные `Assert.*` xUnit.

## Verification strategy
> Ноль вмешательства человека — вся верификация исполняется агентом.
- Решение по тестам: **tests-after** (реализация + её тесты в ОДНОМ todo; xUnit). Чистая логика — классические unit-тесты; поток истории — golden-state replay-тесты (детерминированная входная последовательность -> ожидаемый снимок `GameState`). Рендерер ассертит против захваченного вывода `Spectre.Console.Testing.TestConsole`.
- Фреймворк: встроенные `Assert.*` xUnit (без FluentAssertions). Сборка/запуск: `dotnet build` затем `dotnet test --nologo` из корня репо.
- Сравнение `GameState`: авто-равенство record'ов НЕ структурное для членов `IReadOnlyDictionary`/`IReadOnlyList` по умолчанию — используйте `static readonly IEqualityComparer<GameState> ValueComparer` (или `Assert.Equal` проекции), сравнивающий поля по полям (`CurrentNodeId`, `Visited` как множества, `Flags` как словари, `Vars` как словари, `Inventory` как последовательность). В КАЖДОМ ассерте снимков используется этот компаратор.
- Happy + failure QA каждого todo пишут артефакт-доказательство в `.omo/evidence/task-<N>-text-quest-engine.<ext>` (`.txt` для транскриптов команд, `.json` для diff'ов снимков).
- Движок детерминирован в тестах: печатная машинка выключена (`RendererOptions.TypewriterMsPerChar = 0`), ввод подаётся из `TestConsole.Input.PushText(...)`/`ScriptedInput`, так что golden-state replays воспроизводимы.

## Execution strategy
### Parallel execution waves
> 4 волны. Волна 1: фундаментальные типы (T1-T4, параллельно по файлам). Волна 2: загрузка + абстракции ядра движка (T5/T6 после T2; T7 после T2/T3/T4 — T7 ВЛАДЕЕТ абстракциями IRenderer/IInput/Command; T8 после T3). Волна 3: имплементации рендеринга + ввода (T9 после T7 реализует IRenderer; T10 после T9; T11 после T9/T7 реализует IInput; T12 после T11). Волна 4: демо-история + golden-тесты + README (T13 после T5/T6; T14 после всех подсистем; T15 последним).

### Dependency matrix
| Todo | Зависимости | Блокирует | Можно параллелить с |
| --- | --- | --- | --- |
| T1 Scaffold | - | T2,T3,T9,T13 | - |
| T2 Story model | T1 | T4,T5,T6,T7 | T3 |
| T3 GameState | T1 | T4,T7,T8 | T2 |
| T4 Cond/effects evaluator | T2,T3 | T7 | T5 |
| T5 StoryLoader (JSON) | T2 | T6,T13 | T4,T6,T8,T7 |
| T6 StoryValidator | T2 | T13 | T5,T7,T8 |
| T7 Core abstractions + Engine loop | T2,T3,T4 | T9,T11,T14 | T5,T6,T8 |
| T8 SaveManager (ISaveManager impl) | T3,T7(контракт) | T14 | T5,T6,T7 |
| T9 SpectreConsoleRenderer (impl of IRenderer) | T7 | T10,T11,T14 | T8 |
| T10 Render features (panels/rules/markup/figlet/ascii/region/typewriter) | T9 | T14 | T11,T12 |
| T11 ConsoleInput (impl of IInput) + HotkeyMap + confirm | T9,T7 | T12,T14 | T10 |
| T12 CommandParser + help/inv/look | T11 | T14 | T10 |
| T13 Demo story TheLantern story.json | T5,T6 (build-time csproj wiring via T1) | T14 | T9,T10 |
| T14 Golden-state integration test + save/resume | T7,T8,T9,T10,T11,T12,T13 | T15 | - |
| T15 Final dotnet build+test clean + README | T14 | F1-F4 | - |

## Todos
> Implementation + Test = ОДНО todo. Никогда не разделять.
<!-- ДОБАВЛЯЙТЕ ПАКЕТЫ ЗАДАЧ НИЖЕ ЭТОЙ ЛИНИЕЙ edit/apply_patch — никогда не переписывайте заголовки выше. -->
- [x] 1. Scaffold решения + проекты + NuGet-зависимости + .gitignore + CI-ready сборка
  What to do / Must NOT do: Создать `TextQuestEngine.sln`, `src/TextQuestEngine/TextQuestEngine.csproj` (`net8.0`, `OutputType=Exe`, с `<Program.cs>`, печатающим "TextQuestEngine scaffold OK" через `AnsiConsole.MarkupLine`), и `tests/TextQuestEngine.Tests/TextQuestEngine.Tests.csproj` (`net8.0`, ссылается на проект движка). PackageReferences: движок `Spectre.Console`; тесты `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `Spectre.Console.Testing`. НЕ добавлять FluentAssertions, Terminal.Gui, Ink, Yarn, MessagePack, Markdig. Worker: при restore проверьте nuget.org на последнюю стабильную версию `Spectre.Console`, выберите её, запишите выбранную версию + дату в `.omo/drafts/text-quest-engine.md` в секции `## RunNotes`. Создать папки `stories/`, `.omo/evidence/`. Добавить `.gitignore` в корень СЕЙЧАС (bin/, obj/, stories/.saves/, .omo/evidence/, .codegraph/, *.user, .vs/).
  Parallelization: Волна 1 | Blocked by: - | Blocks: T2,T3,T9,T13
  References: .omo/drafts/text-quest-engine.md (Open assumptions A1,A2 — проверить Spectre.Console на nuget.org); .gitignore по ограждениям.
  Acceptance criteria (agent-executable): Из корня репо `dotnet build TextQuestEngine.sln -c Debug` выходит 0; `dotnet run --project src/TextQuestEngine` печатает строку, содержащую "TextQuestEngine scaffold OK"; `.gitignore` существует и содержит `bin/`, `obj/`, `stories/.saves/`, `.omo/evidence/`.
  QA scenarios (name the exact tool + invocation): happy -> `dotnet build TextQuestEngine.sln` -> записать транскрипт в `.omo/evidence/task-1-text-quest-engine.txt`; `dotnet run --project src/TextQuestEngine` -> assert stdout содержит "scaffold OK". failure -> удалить ссылку на Spectre.Console -> `dotnet build` вернёт nonzero (затем восстановить). Доказательство `.omo/evidence/task-1-text-quest-engine.txt`.
  Commit: Y | chore(scaffold): бутстрап решения, проектов, зависимостей, gitignore

- [x] 2. Типы story-модели (Node, Choice, Condition union, SideEffect union, StoryDocument)
  What to do / Must NOT do: В `src/TextQuestEngine/Stories/Model/` создать иммутабельные record'ы: `StoryDocument(Guid Id, string Title, string Author, string StartNodeId, IReadOnlyDictionary<string,Node> Nodes)`, `Node(string Id, string Title, string Body, IReadOnlyList<Choice> Choices)`, `Choice(string Label, string TargetNodeId, Condition? Condition, IReadOnlyList<SideEffect> SideEffects)`. Плюс **abstract** `Condition` base record + **sealed**-подтипы: `FlagIsSet(string Flag)`, `VarEq(string Var, int Value)`, `VarGt(string Var, int Value)`, `VarLt(string Var, int Value)`, `HasItem(string Item)`. (База НЕ МОЖЕТ быть `sealed` — C# запрещает наследование от sealed-типов. База `abstract`; только подтипы `sealed`. Намеренно нет `FlagIsClear`/`FlagNotSet` — чтобы гейтить выбор по отсутствию флага, автор пишет `FlagIsSet` на противоположном выборе.) Плюс **abstract** `SideEffect` base + **sealed**-подтипы: `SetFlag(string Flag, bool Value)`, `ClearFlag(string Flag)`, `SetVar(string Var, int Value)`, `IncVar(string Var, int Delta)`, `AddItem(string Item)`, `RemoveItem(string Item)`, `Goto(string TargetNodeId)`. Все public, nullable-аннотации включены, XML doc-комментарии. НЕ реализовывать evaluator здесь (T4); только типы. НЕ добавлять JSON-атрибуты пока (T5 владеет сериализацией — T5 ретроактивно добавит `[JsonPolymorphic]`/`[JsonDerivedType]` в эти же файлы модели).
  Parallelization: Волна 1 | Blocked by: T1 | Blocks: T4,T5,T6,T7
  References: .omo/drafts/text-quest-engine.md Findings (форма Node/Choice); модель Item из NetAF для инвентаря.
  Acceptance criteria: `dotnet build` чисто. Новый `tests/TextQuestEngine.Tests/Stories/ModelTests.cs` конструирует 3-узловый StoryDocument через record'ы/`with` и ассертит `StartNodeId` и `TargetNodeId` выбора через `Assert.Equal`.
  QA scenarios: happy -> `dotnet test --filter FullyQualifiedName~ModelTests` проходит; `.omo/evidence/task-2-text-quest-engine.txt`. failure -> конструирование `Choice` с пустым `Label` бросает `ArgumentException` (добавить guard-конструктор).
  Commit: Y | feat(stories): добавить типы story node-graph модели

- [x] 3. Модель GameState (currentNodeId, visited, flags, vars, inventory) + структурное равенство
  What to do / Must NOT do: В `src/TextQuestEngine/Core/` создать record `GameState`: `string CurrentNodeId`, `IReadOnlyList<string> Visited` (НЕ `IReadOnlySet` — для дружелюбности к System.Text.Json; дедупликация внутри `MarkVisited`), `IReadOnlyDictionary<string,bool> Flags`, `IReadOnlyDictionary<string,int> Vars`, `IReadOnlyList<string> Inventory`. Предоставить `GameState.Initial(string startNodeId)` и функциональные мутаторы, возвращающие новые экземпляры: `MarkVisited(id)` (без дублей id), `SetFlag(k,v)`, `SetVar(k,v)`, `IncVar(k,delta)`, `AddItem(id)`, `RemoveItem(id)`, `Goto(nodeId)`, `With(...)` для массовых обновлений. Поскольку авто-равенство record'ов референсное для членов-словарей/списков, ТАКЖЕ предоставить `static readonly IEqualityComparer<GameState> ValueComparer`, сравнивающий `CurrentNodeId`, `Visited` как множества (`Visited.ToHashSet().SetEquals(other.Visited.ToHashSet())`), `Flags` по ключу+значению, `Vars` по ключу+значению, `Inventory` как последовательность. Все ассерты снимков/значений в кодбейзе используют этот компаратор. НЕ сериализовать здесь (T8); без JSON-атрибутов. НЕ связывать с StoryDocument.
  Parallelization: Волна 1 | Blocked by: T1 | Blocks: T4,T7,T8
  References: .omo/drafts text (иммутабельный снимок). NetAF persistence.
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Core/GameStateTests.cs`: из `GameState.Initial("start")` применить `MarkVisited("start").Goto("cave").SetFlag("lit",true).AddItem("lantern")`, assert `CurrentNodeId=="cave"`, `Flags["lit"]==true`, `Inventory.Contains("lantern")`, исходный экземпляр не изменился (иммутабельность). Также assert двух независимо-сконструированных одинаковых состояний равны через `Assert.Equal(expected, actual, GameState.ValueComparer)` и не равны, когда один флаг отличается.
  QA scenarios: happy -> `dotnet test --filter ~GameStateTests` проходит; `.omo/evidence/task-3-text-quest-engine.txt`. failure -> `ValueComparer.Equals` вернёт `false` для состояний, отличающихся только порядком `Visited`; `RemoveItem` отсутствующего id — документированный no-op (assert состояние не изменилось).
  Commit: Y | feat(core): иммутабельный GameState + структурный value comparer

- [x] 4. Evaluator условий + сайд-эффектов (чистые функции над GameState)
  What to do / Must NOT do: В `src/TextQuestEngine/Stories/Evaluator/` добавить `IConditionEvaluator` + `ConditionEvaluator` (чистый `bool Evaluate(Condition, GameState)`) и `ISideEffectApplier` + `SideEffectApplier` (чистый `GameState Apply(SideEffect, GameState)`). Pattern-match через union'ы (switch expressions, exhaustive); неизвестный член -> `ArgumentOutOfRangeException`. КОНТРАКТЫ: `FlagIsSet` читает `Flags` с отсутствующим ключом -> `false` (без throw). `VarEq/VarGt/VarLt` читают `Vars` с отсутствующим ключом -> бросают `KeyNotFoundException` (числовые переменные никогда не дефолтятся молча). `HasItem` через `Inventory.Contains`. `SetFlag/ClearFlag` set/clear (clear = удалить ключ — выбрать «remove key» и задокументировать). `IncVar` на отсутствующей переменной -> `KeyNotFoundException`. `Goto` меняет `CurrentNodeId`. `AddItem` (без дублей), `RemoveItem` (no-op если отсутствует). Без I/O, без рендеринга, без мутации входного состояния.
  Parallelization: Волна 2 | Blocked by: T2,T3 | Blocks: T7
  References: Stories/Model (T2); Core/GameState (T3).
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Stories/EvaluatorTests.cs`: каждый подтип Condition оценивается против сконструированных состояний (true + false); каждый подтип SideEffect применяется и ассертится; иммутабельность (вход не изменился); отсутствующий флаг → `false`; отсутствующая переменная → `Assert.Throws<KeyNotFoundException>`.
  QA scenarios: happy -> `dotnet test --filter ~EvaluatorTests` проходит; `.omo/evidence/task-4-text-quest-engine.txt`. failure -> `IncVar("score",1)` на состоянии без `score` бросает `KeyNotFoundException`.
  Commit: Y | feat(stories): чистый evaluator условий + сайд-эффектов

- [x] 5. StoryLoader (System.Text.Json) + десериализация StoryDocument + форма story.json v1
  What to do / Must NOT do: В `src/TextQuestEngine/Stories/Loading/` добавить `StoryLoader` с `StoryDocument Load(string jsonPath)` и `StoryDocument LoadFromJson(string json, string? basePath=null)`. Стабильная v1-форма через `StoryContract` DTO, `JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }`. Union'ы Condition/SideEffect используют полиморфный дискриминатор `$type` (через `[JsonDerivedType]` + `[JsonPolymorphic(TypeDiscriminator = "$type")]` на базе каждого union'а — современный STJ-подход; worker подтверждает, какой дискриминатор STJ открывает в .NET 8, дефолт `$type`). Минимальный v1-пример как референс для тестов загрузчика И демо-истории в T13:
  ```json
  {
    "id": "demo", "title": "Test", "author": "test", "startNodeId": "n1",
    "nodes": {
      "n1": {
        "title": "Start", "body": "Вы стоите на перекрёстке. [bold]Воет ветер[/].",
        "choices": [
          {
            "label": "Светлая тропa", "target": "n2",
            "condition": { "$type": "flagIsSet", "flag": "lit" },
            "effects": [ { "$type": "setFlag", "flag": "visited_path", "value": true } ]
          },
          { "label": "Ждать", "target": "n1" }
        ]
      },
      "n2": { "title": "End", "body": "Вы дошли.", "choices": [] }
    }
  }
  ```
  Допустимые `$type` для условий: `flagIsSet`, `varEq` (+`var`,`value`), `varGt` (+`var`,`value`), `varLt` (+`var`,`value`), `hasItem` (+`item`). Допустимые `$type` для сайд-эффектов: `setFlag` (+`flag`,`value`), `clearFlag` (+`flag`), `setVar` (+`var`,`value`), `incVar` (+`var`,`delta`), `addItem` (+`item`), `removeItem` (+`item`), `goto` (+`targetNodeId`). Маппить DTO -> иммутабельные record'ы из T2. НЕ изобретать DSL/парсер; только JSON. НЕ валидировать референсы (T6).
  Parallelization: Волна 2 | Blocked by: T2 | Blocks: T6,T13
  References: System.Text.Json `JsonSerializer`, `JsonNamingPolicy.CamelCase`, `JsonDerivedType`/`JsonPolymorphic`; Stories/Model (T2).
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Stories/StoryLoaderTests.cs`: загрузить пример v1 выше (inline) -> assert `StartNodeId=="n1"`, `.Nodes["n1"].Choices[0].Label=="Светлая тропa"`, `Choices[0].Condition` это `FlagIsSet` с `Flag=="lit"`, `Choices[0].SideEffects[0]` это `SetFlag` с `Flag=="visited_path" && Value==true`. Также успешно загрузить из временного файла.
  QA scenarios: happy -> `dotnet test --filter ~StoryLoaderTests` проходит; `.omo/evidence/task-5-text-quest-engine.txt`. failure -> malformed JSON -> `JsonException`; отсутствует `startNodeId` -> `InvalidOperationException`; неизвестный `$type` условия -> STJ бросает `JsonException` с упоминанием дискриминатора.
  Commit: Y | feat(stories): JSON story loader v1 с дискриминатором

- [ ] 6. StoryValidator (уникальные id, висячие таргеты, тупики, некорректные условия)
  What to do / Must NOT do: В `src/TextQuestEngine/Stories/Validation/` добавить `StoryValidator.Validate(StoryDocument)` возвращающий `ValidationReport(IReadOnlyList<ValidationError>)`. Ошибки: любой `Choice.TargetNodeId` не в `Nodes` (висячий); `SideEffect.Goto.TargetNodeId` не в `Nodes`; терминальный узел (ноль выбором) без пометки окончания — ПРЕДУПРЕЖДЕНИЕ (`WarningLevel.MissingEndingFlag`); `Choice.Condition`, ссылающийся на неизвестный флаг/переменную — best-effort ПРЕДУПРЕЖДЕНИЕ (нельзя полностью обнаружить — пропустить строгую проверку). Без мутаций, без загрузки файлов.
  Parallelization: Волна 2 | Blocked by: T2 | Blocks: T13
  References: Stories/Model (T2). (ПРИМЕЧАНИЕ: валидатор НЕ нуждается в загрузчике T5 — blocked-by T2.)
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Stories/StoryValidatorTests.cs`: вручную собранный StoryDocument с одним висячим таргетом → один `ValidationError` с упоминанием node + choice id; чистый 3-узловой документ → `HasErrors==false`; узел без выборов и без флага окончания → одно предупреждение.
  QA scenarios: happy -> `dotnet test --filter ~StoryValidatorTests` проходит; `.omo/evidence/task-6-text-quest-engine.txt`. failure -> идеально валидная 3-узловая история → ноль ошибок; самоссылающийся тупик → только предупреждение.
  Commit: Y | feat(stories): story validator (висячие таргеты, тупики)

- [ ] 7. Абстракции ядра (IRenderer, RendererOptions, IInput, Command union, ISaveManager) + цикл Engine
  What to do / Must NOT do: ВЛАДЕТЬ абстракциями движкоуровня в `src/TextQuestEngine/Core/`. Определить: `IRenderer` минимальная поверхность (async-aware, чтобы эффект печатной машинки в T10 мог `await Task.Delay` без ретрофита) — `Task WriteMarkupAsync(string markup, CancellationToken ct)`, `Task RuleAsync(string? title=null, CancellationToken ct=default)`, `Task FigletTitleAsync(string text, CancellationToken ct)`, `Task AsciiArtBlockAsync(string ascii, CancellationToken ct)`, `Task LayoutAsync(Func<Task> header, Func<Task> body, Func<Task> footer, CancellationToken ct)`, `Task NodePanelAsync(Node node, GameState state, CancellationToken ct)`. `RendererOptions(int TypewriterMsPerChar=12, PanelBorderStyle PanelBorderStyle=PanelBorderStyle.Rounded, bool EnableColor=true)` со Spectre-свободным enum'ом `enum PanelBorderStyle { Rounded, Double, Single, Heavy, None }` в Core (БЕЗ зависимости от Spectre на уровне абстракции — `SpectreConsoleRenderer` в T9 маппит его в `Spectre.Console.BoxBorder`); это решение ФИКСИРОВАНО, не оставлено на worker'а. `IInput` — `Command ReadCommand(IReadOnlyList<Choice> available, GameState state)` и `string? ReadText(string prompt)` (последний питает free-text парсер T12). **abstract** `Command` base record + **sealed**-подтипы: `Choose(int Index)`, `Inventory`, `Look`, `Save(string? SlotName)`, `Load(string SlotName)`, `Help`, `Quit`, `UnknownCommand(string Text)`, `IgnoredCommand` (база ДОЛЖНА быть `abstract`, НЕ `sealed` — C# запрещает наследование от sealed; только подтипы sealed). Интерфейс `ISaveManager` — `string Save(GameState state, string slotName)`, `GameState? Load(string slotName)`, `IReadOnlyList<string> ListSlots()`, `void Delete(string slotName)` (имплементация в T8). Намеренно НЕТ интерфейса `ICommandDispatcher` (диспетчер инлайн в цикле — удалить из драфта, если упоминалось). `IEngine` + `Engine`. Конструктор Engine: `Engine(StoryDocument story, IRenderer renderer, IInput input, ISaveManager? saveManager, RendererOptions options, CancellationToken ct = default)`. Цикл — `async Task<EngineResult> RunAsync()` (async, потому что `NodePanelAsync` async). Цикл: (a) получить текущий узел по id; (b) `await renderer.NodePanelAsync(node, state, ct)` — рендер тела; (c) вычислить выжившие выборы (фильтр через `ConditionEvaluator.Evaluate` против текущего состояния); (d) если НОЛЬ выживших → `await renderer.RuleAsync("— END —", ct)` и вернуть `EngineResult.Finished`; (e) иначе прочитать `Command` через `input.ReadCommand(surviving, state)`; (f) диспетчер: `Choose(i)` → если `i` валидный индекс выжившего выбора, применить `SideEffects` выбора через `SideEffectApplier` (возвращает новый GameState), выполнить `Goto` (CurrentNodeId = TargetNodeId выбора), пометить новый узел посещённым, цикл; out-of-range `Choose(i)` → дружелюбная подсказка и continue без краша; `Save(slot)` → `saveManager.Save(state, slot ?? "autosave")`, рендер подтверждения; `Load(slot)` → `var loaded = saveManager.Load(slot)`, если не null заменить `state` и цикл; `Inventory` → рендер списка инвентаря через `WriteMarkupAsync`; `Look` → ре-рендер тела текущего узла; `Help` → рендер таблицы глаголы/хоткеи; `Quit` → вернуть `EngineResult.Quit`; `UnknownCommand(text)` → рендер "Неизвестная команда: <text>"; `IgnoredCommand` → no-op и continue; (g) цикл до quit/finished/error. Вернуть `EngineResult` (Finished/Quit/Error). Engine общается ТОЛЬКО с `IRenderer`/`IInput`/`ISaveManager` — БЕЗ Spectre здесь.
  Parallelization: Волна 2 | Blocked by: T2,T3,T4 | Blocks: T9,T11,T14
  References: Stories/Model (T2); Core/GameState (T3); Evaluator (T4). ПРИМЕЧАНИЕ: IRenderer/RendererOptions/IInput/Command ОПРЕДЕЛЕНЫ здесь; T9 реализует IRenderer; T11 реализует IInput; T8 реализует ISaveManager. Это РАЗРЫВАЕТ раннюю круговую T7↔T11 зависимость.
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Core/EngineTests.cs`: построить 2-узловую историю + фейковый `IRenderer` (List-рекордер, async-stub'ы `Task.CompletedTask`) + скриптовый фейковый `IInput` возвращающий `Choose(0)` затем `Quit`; assert `EngineResult`, `GameState.CurrentNodeId` сместился, сайд-эффекты применены, первый узел рендерился один раз; терминальный узел без выборов возвращает `EngineResult.Finished` и рендерит END-маркер.
  QA scenarios: happy -> `dotnet test --filter ~EngineTests` проходит; `.omo/evidence/task-7-text-quest-engine.txt`. failure -> `Choose(7)` (out-of-range выживших выборов) отклоняется как невалидный, цикл продолжается без краша.
  Commit: Y | feat(core): абстракции движка + цикл + Command union

- [ ] 8. SaveManager (ISaveManager impl, JSON-снимок v1, autosave + именованные слоты, версия схемы, явный savesRoot)
  What to do / Must NOT do: В `src/TextQuestEngine/Core/Save/` добавить `class SaveManager : ISaveManager` (интерфейс из T7). Конструктор: `SaveManager(string savesRoot, string storyId)` где `storyId` = `StoryDocument.Id.ToString()` (строка). `Save(state, slot)` пишет `Path.Combine(savesRoot, storyId, slot + ".json")`; `Load(slot)` читает; `ListSlots()` список файлов; `Delete(slot)`. DTO снимка `SaveSnapshotV1(int SchemaVersion=1, string StoryId, DateTime SavedAt, GameState State)` сериализуется STJ camelCase. Разрешение `savesRoot`: если относительный, разрешить против `AppContext.BaseDirectory` (директория build-вывода) и создать директории при первом сохранении. Защита от чужой истории: `Load` чей `StoryId !=` ожидаемый бросает `InvalidOperationException`. `Program.cs` (T1/T15) передаёт разумный дефолт `savesRoot = Path.Combine(AppContext.BaseDirectory, "stories", ".saves")` и `storyId = story.Id.ToString()`. НЕ сериализовать StoryDocument. НЕ предполагать cwd.
  Parallelization: Волна 2 | Blocked by: T3 (и контракт T7 — T7 может быть в той же волне; если T7 не готов, кодируйте против сигнатуры `ISaveManager` как специфицировано здесь) | Blocks: T14
  References: Core/GameState (T3); ISaveManager iface (T7).
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Core/SaveManagerTests.cs`: round-trip `GameState` через `Path.GetTempPath()`-базированный `savesRoot`, assert загруженное состояние равно сохранённому через `GameState.ValueComparer` (`Assert.Equal(expected, loaded, GameState.ValueComparer)`), `SchemaVersion==1`, слот в списке `ListSlots`, удаление убирает файл.
  QA scenarios: happy -> `dotnet test --filter ~SaveManagerTests` проходит; `.omo/evidence/task-8-text-quest-engine.txt`. failure -> `Load("nonexistent")` -> `FileNotFoundException`; загрузка слота с отличным `StoryId` -> `InvalidOperationException`.
  Commit: Y | feat(core): save/load manager v1 + версия схемы + явный путь

- [ ] 9. SpectreConsoleRenderer (реализует IRenderer) + привязка TestConsole
  What to do / Must NOT do: В `src/TextQuestEngine/Rendering/` добавить `class SpectreConsoleRenderer : IRenderer` (реализует async-`IRenderer` из T7). Конструктор: `SpectreConsoleRenderer(IAnsiConsole console, RendererOptions options)`. Маппить `options.PanelBorderStyle` (enum Core) → `Spectre.Console.BoxBorder` через маленький приватный lookup (`Rounded→BoxBorder.Rounded`, `Double→BoxBorder.Double`, `Single→BoxBorder.Single`, `Heavy→BoxBorder.Heavy`, `None→BoxBorder.None`). Реализовать каждый метод `IRenderer` как async (возвращающий `Task`): `WriteMarkupAsync` -> `console.Write(new Markup(text))` затем `return Task.CompletedTask`; `RuleAsync(title)` -> `console.Write(new Rule(title ?? string.Empty))`; `FigletTitleAsync` -> `console.Write(new FigletText(text))` (использует дефолтный шрифт; НЕТ свойства `FigletText.DefaultFont` — worker подтверждает через Spectre.Console доки); `AsciiArtBlockAsync(ascii)` -> `console.Write(new Panel(new Text(ascii)) { Border = mappedBorder })` (БЕЗ `CanvasImage` — пиксельная отрисовка, запрещена ограждениями); `LayoutAsync(header,body,footer,ct)` -> `await header()`, `await body()`, `await footer()` по порядку; `NodePanelAsync(node, state, ct)` -> рендер `Panel` со стилизованным Body узла (markup-проход) плюс опциональный заголовок; эффект печатной машинки реализуется здесь (алгоритм в T10). Тесты используют `Spectre.Console.Testing.TestConsole` напрямую (реализует `IAnsiConsole`, поддерживает `Input.PushText(...)`, захватывает `Output`); БЕЗ кастомной обёртки `TestableConsole` — предпочтите встроенный `TestConsole`. Пакет `Spectre.Console.Testing` (уже в T1) в тест-проекте. НЕ определять `IRenderer`/`RendererOptions`/`PanelBorderStyle` здесь — они в T7.
  Parallelization: Волна 3 | Blocked by: T7 | Blocks: T10,T11,T14
  References: Spectre.Console `Markup`, `Rule`, `FigletText`, `Panel`, `Text`, `Align`, `IAnsiConsole`; `Spectre.Console.Testing.TestConsole`. (Решение раннего «Blocked by T1,T9?» self-ref: T9 blocked by T7 only.)
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Rendering/RendererTests.cs`: сконструировать `SpectreConsoleRenderer` над `TestConsole`, вызвать `await WriteMarkupAsync("[red]hi[/]", default)`, `await RuleAsync("ch1")`, `await FigletTitleAsync("TQE")`, `await AsciiArtBlockAsync("  .-.  ")`, `await LayoutAsync(...)`, assert каждый вывод захвачен в `TestConsole.Output` (строка содержит ожидаемые фрагменты вроде "hi", "ch1").
  QA scenarios: happy -> `dotnet test --filter ~RendererTests` проходит; `.omo/evidence/task-9-text-quest-engine.txt`. failure -> `WriteMarkupAsync("[red]unterminated")` (плохой markup) -> `Spectre.Console.MarkupException` прокидывается.
  Commit: Y | feat(rendering): Spectre.Console renderer реализует IRenderer

- [ ] 10. Функции рендеринга: печатная машинка, панели (NodePanel), правила, markup-проход, figlet, ascii, region-layout
  What to do / Must NOT do: Дореализовать `SpectreConsoleRenderer.NodePanelAsync` и эффект печатной машинки внутри рендерера, гейтовый `RendererOptions.TypewriterMsPerChar` (0 = мгновенно, в тестах). Алгоритм печатной машинки: разбить `node.Body` на последовательность рендеримых сегментов через regex, матчащий markup-теги `\[[^\]]+\]` и plain-text-раны; эмить каждый markup ТЕГ одним атомарным `console.Write(new Markup(tag))` (без задержки), а каждый видимый СИМВОЛ plain-text-рана с `Task.Delay(options.TypewriterMsPerChar, ct)` между записями. Уважать `CancellationToken ct` -> при отмене рендерить остаток мгновенно и остановить цикл задержек. `NodePanelAsync` рендерит: строку заголовка (`Markup`), `Rule`, тело печатной машинки внутри `Panel` с `options.PanelBorderStyle`, затем пустое правило-разделитель. Произвольный Spectre markup в `Body` проходит насквозь. Принимать `CancellationToken` из Engine. НЕ добавлять анимации кроме печатной машинки.
  Parallelization: Волна 3 | Blocked by: T9 | Blocks: T14
  References: Spectre.Console `Panel`, `Markup`, `Text`; `System.Text.RegularExpressions.Regex`; `Task.Delay(int, CancellationToken)`. (Коррекция Figlet API: используйте `new FigletText(text)`, НЕ `FigletText.DefaultFont`.)
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Rendering/RenderFeaturesTests.cs`: `NodePanelAsync` с `TypewriterMsPerChar=0` пишет полное тело немедленно; тело с `[bold]boss[/]` рендерит стилизованный текст и `TestConsole.Output` содержит "boss"; `LayoutAsync` вызывает header/body/footer по порядку (записать порядок вызовов в список).
  QA scenarios: happy -> `dotnet test --filter ~RenderFeaturesTests` проходит; `.omo/evidence/task-10-text-quest-engine.txt`. failure -> TypewriterMsPerChar=0 с отменённым токеном -> завершается немедленно без await'а `Task.Delay`; assert `OperationCanceledException` не прокидывается (глотается внутри эффекта).
  Commit: Y | feat(rendering): эффект печатной машинки + region-layout + markup-проход

- [ ] 11. ConsoleInput (реализует IInput) + HotkeyMap + ConfirmationPrompt
  What to do / Must NOT do: В `src/TextQuestEngine/Input/` добавить `class ConsoleInput : IInput` (реализует `IInput` из T7 — НЕ переобъявлять `IInput`). Конструктор: `ConsoleInput(IAnsiConsole console, RendererOptions options)`. `ReadCommand`: напечатать легенду хoткеев (`HotkeyMap`: Q=Quit, I=Inventory, L=Look, S=Save, ?=Help) затем построить `SelectionPrompt<Choice>` из выживших выборов (уже отфильтрованы Engine) с `.PageSize(10)`, вызвать `console.Prompt(prompt)` чтобы получить выбранный `Choice`, вернуть `Choose(index)` где index — позиция в исходном surviving-списке. Для набранного free-text режима: `ReadText(prompt)` -> `console.Prompt(new TextPrompt<string>(prompt))`. Для "выйти без сохранения?" используйте `console.Prompt(new ConfirmationPrompt(prompt))` (инстансный — НЕ статический `AnsiConsole.Confirm`, нетестируемый через `TestConsole`). Menu-first по допущению A4.
  Parallelization: Волна 3 | Blocked by: T9,T7 | Blocks: T12,T14
  References: Spectre.Console `SelectionPrompt<T>`, `TextPrompt<T>`, `ConfirmationPrompt`; `IAnsiConsole.Prompt<T>(IPrompt<T>)`; типы Core (T7 command union + IInput).
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Input/ChoiceMenuTests.cs`: с `TestConsole`, драйвить `SelectionPrompt` через `TestConsole.Input.PushKey(ConsoleKey.DownArrow)` (один раз для индекса 1 из 3 — worker'ы подтверждают существование API `TestConsoleInput.PushKey` в Spectre.Console.Testing; если нет — используйте `Input.PushTextWithEnter` против лейбла выбора) + `TestConsole.Input.PushKey(ConsoleKey.Enter)`; assert возвращённый `Command` это `Choose(1)` и ДРУГОЙ (отфильтрованный Engine) выбор отсутствует в выведенном промпте; легенда хoткеев присутствует до меню; `Quit` триггерит confirmation-промпт через `console.Prompt(new ConfirmationPrompt(...))` с запушенным "n" возвратом в цикл.
  QA scenarios: happy -> `dotnet test --filter ~ChoiceMenuTests` проходит; `.omo/evidence/task-11-text-quest-engine.txt`. failure -> если Engine передаёт пустой surviving-список, `ConsoleInput` бросает `InvalidOperationException("No choices available")` (Engine должен был уже short-circuit к `Finished` — assert контракта).
  Commit: Y | feat(input): menu-first ConsoleInput + хoткеи + confirm prompt

- [ ] 12. CommandParser (глагол+объект) + help / inventory / look
  What to do / Must NOT do: В `src/TextQuestEngine/Input/` добавить `CommandParser`, принимающий свободный текст из `IInput.ReadText` (T11) формы `<verb> [<object>]` (case-insensitive) и маппящий глаголы: `look`/`l`, `inventory`/`inv`/`i`, `save [<slot>]`, `load <slot>`, `quit`/`q`, `help`/`?`, `go <nodeId>` (алиас). Неизвестный глагол → `UnknownCommand(text)` (подтип УЖЕ в `Command` union из T7 — НЕ переопределять). Пустой/whitespace ввод → `IgnoredCommand` (тоже из T7). Добавить `HelpCommand`, рендерящий таблицу глаголов + легенду хoткеев через `IRenderer`. НЕ делать это дефолтным режимом ввода (`ConsoleInput` menu-first) — подключать только когда игрок переключает "free text" режим через хоткей (напр. `F`). НЕ поддерживать глаголы вне `Command` union.
  Parallelization: Волна 3 | Blocked by: T11 | Blocks: T14
  References: Core command union (T7); IInput.ReadText (T7/T11).
  Acceptance criteria: `dotnet build` чисто. `tests/TextQuestEngine.Tests/Input/CommandParserTests.cs`: парсить `"look"`, `"l"`, `"inventory"`, `"inv"`, `"save"`, `"save slot1"`, `"load slot1"`, `"quit"`, `"q"`, `"help"`, `"?"`, `"go cave"`, `"xyz"`, `""`, `"   "` → assert правильный подтип `Command` (`Choose` только через меню, никогда здесь; `UnknownCommand`/`IgnoredCommand` из T7).
  QA scenarios: happy -> `dotnet test --filter ~CommandParserTests` проходит; `.omo/evidence/task-12-text-quest-engine.txt`. failure -> `"load"` без слота -> `UnknownCommand` с текстом "load" и подсказка `load <slot>`.
  Commit: Y | feat(input): глагольный парсер + help

- [ ] 13. Демо-история «Фонарь» (story.json ~12-15 узлов), упражняющая все функции
  What to do / Must NOT do: Авторизовать `stories/TheLantern/story.json` в v1-формате (форма T5 + дискриминатор). Условия/сайд-эффекты для упражнения: `SetFlag`/`ClearFlag`/`FlagIsSet`, `IncVar`/`VarGt`/`VarLt`, `AddItem`/`RemoveItem`/`HasItem`, `Goto`. Ветвление с ≥3 концовками (`ending_escape`, `ending_lost`, `ending_devoured`). Инвентарь `lantern` + `old_key`; узел, гейтовый `HasItem("old_key")`, узел, гейтовый `FlagIsSet("lit_lantern")`. Переменная `fear` инкрементится на определённых выборах. Всего ~12-15 узлов, терминальные с пустыми `choices`. ТАКЖЕ добавить в ОБА `src/TextQuestEngine/TextQuestEngine.csproj` И `tests/TextQuestEngine.Tests/TextQuestEngine.Tests.csproj` (ПРИМЕЧАНИЕ: `<Content>` — не `<None>` — с `Link=` — не `LinkBase=` — потому что `CopyToOutputDirectory` уважает `Link` для output-относительного пути, а `LinkBase` влияет только на дерево Visual Studio и копировал бы в КОРЕНЬ вывода):
```xml
<Content Include="../../stories/TheLantern/story.json"
         CopyToOutputDirectory="PreserveNewest"
         Link="stories\TheLantern\story.json" />
```
чтобы `Program.cs` нашёл его в `Path.Combine(AppContext.BaseDirectory, "stories", "TheLantern", "story.json")` рядом с exe (и `Program.cs` принимает `--story <path>`). НЕ добавлять C#-логику для истории; чистые данные. НЕ превышать 15 узлов.
  Parallelization: Волна 4 | Blocked by: T5,T6 (csproj-проводка через T1/T15) | Blocks: T14
  References: Stories v1-форма + пример (T5); Validator (T6); Conditions/SideEffects модель (T2/T4).
  Acceptance criteria: В `tests/TextQuestEngine.Tests/Stories/TheLanternStoryTests.cs`: `StoryLoader.Load(Path.Combine(AppContext.BaseDirectory, "stories", "TheLantern", "story.json"))` succeeds (файл копируется в test-вывод через `<Content Link=...>` этого todo); `StoryValidator.Validate` возвращает `HasErrors==false`; `Nodes.Count` в [12,15]; ≥3 узлов с id, начинающимся с `ending_`; проверка достижимости: BFS из `startNodeId` по всем `Choice.TargetNodeId` И `SideEffect.Goto.TargetNodeId` (условные рёбра включены — достижимость считает все рёбра достижимыми независимо от условия), assert каждый id узла посещён; ≥1 условие `HasItem` и ≥1 `FlagIsSet` в истории.
  QA scenarios: happy -> `dotnet test --filter ~TheLanternStoryTests` проходит; `.omo/evidence/task-13-text-quest-engine.txt`. failure -> удалить `target` одного узла → висячая ссылка -> `HasErrors==true` с упоминанием узла+выбора.
  Commit: Y | feat(stories): добавить демо-квест «Фонарь»

- [ ] 14. Golden-state интеграционный тест: детерминированный replay + save/resume
  What to do / Must NOT do: В `tests/TextQuestEngine.Tests/Integration/GoldenReplayTests.cs`: построить `Engine` над «Фонарём» с `SpectreConsoleRenderer` над `TestConsole` (печатная машинка off), но использовать фейковый **`ScriptedInput : IInput`** (объявленный в этом тест-файле), возвращающий пред-очередённую последовательность `Command` (`Choose(0)`, `Choose(1)`, `Save("slot1")`, `Quit`, ... `Load("slot1")`, `Choose(2)`, ...) БЕЗ реального `SelectionPrompt`/`TestConsole.Input.PushText` — это держит replay полностью детерминированным и обходит неоднозначность стрелочных клавиш vs текст-матчинга с `SelectionPrompt`. (`ReadText` на `ScriptedInput` здесь не нужен, может вернуть `null`.) Assert `GameState` на ≥3 именованных чекпойнтах равен ожидаемым снимкам, хранимым как embedded-ресурсы `Expected/golden_*.json` (загружаются и сравниваются через `GameState.ValueComparer`). Покрыть save+resume round-trip: на чекпойнте `Save("slot1")`, `Quit`, построить новый Engine с реальным `SaveManager` над temp-директорией, `Load("slot1")`, продолжить до концовки, assert `CurrentNodeId` идентичен до quit и после load. Покрыть гейтовый выбор корректно отсутствующим: assert `TestConsole.Output` (захваченный `SpectreConsoleRenderer`) не содержит текст лейбла гейтового выбора на этом шаге. НЕ использовать реальный терминальный I/O. НЕ зависеть от wall-clock. `SaveManager` здесь конструируется с реальным `story.Id.ToString()` и `Path.GetTempPath()`-базированным `savesRoot`.
  Parallelization: Волна 4 | Blocked by: T7,T8,T9,T10,T11,T12,T13 | Blocks: T15
  References: Все подсистемы T2-T13; SaveManager (T8); SpectreConsoleRenderer (T9/T10); ConsoleInput (T11); демо-история (T13); GameState.ValueComparer (T3).
  Acceptance criteria: `dotnet build` чисто. `dotnet test --filter ~GoldenReplayTests` проходит с ≥3 golden-чекпойнт-снимками, asserted и save+load+resume-чекпойнт доказывает `CurrentNodeId` идентичен до quit и после load через `Assert.Equal(before, after, GameState.ValueComparer)`.
  QA scenarios: happy -> `dotnet test --filter ~GoldenReplayTests` проходит; `.omo/evidence/task-14-text-quest-engine.txt`. failure -> мутировать ожидаемый golden-снимок (перевернуть `Flags.lit_lantern`) -> `Assert.Equal` падает через `GameState.ValueComparer` и сообщение называет отличающийся член.
  Commit: Y | test(integration): golden-state replay + save/resume

- [ ] 15. Финальный `dotnet build` + `dotnet test` чисто + README
  What to do / Must NOT do: Из корня репо `dotnet build TextQuestEngine.sln -c Release` и `dotnet test --nologo` — оба выходят 0. Добавить `README.md` в корень с: обзором в один абзац, инструкциями `dotnet run --project src/TextQuestEngine [--story <path>]`, короткой докой v1-схемы story.json (node/choice/condition/effect-формы — переиспользуйте пример из T5), расположением файлов сохранений (`stories/.saves/<storyId>/<slot>.json`), как добавить новую историю. Добавить парсинг аргументов в `Program.cs`: `--story <path>` (дефолт: `stories/TheLantern/story.json` рядом с exe), `--saves-dir <path>` (дефолт: `Path.Combine(AppContext.BaseDirectory, "stories", ".saves")`), `--no-typewriter` (ставит `TypewriterMsPerChar=0`). `.gitignore` уже добавлен в T1. НЕ добавлять CI YAML. НЕ добавлять LICENSE, если не попросят.
  Parallelization: Волна 4 | Blocked by: T14 | Blocks: F1-F4
  References: Все предыдущие todo; Open assumption A7 (layout).
  Acceptance criteria: `dotnet build -c Release` и `dotnet test` оба выходят 0; `README.md` существует и содержит "dotnet run" и "story.json"; `Program.cs` парсит три аргумента.
  QA scenarios: happy -> захватить оба транскрипта в `.omo/evidence/task-15-text-quest-engine.txt`; assert README содержит "dotnet run" и v1-пример. failure -> намеренно сломать тест (откатить условие) -> `dotnet test` вернёт nonzero (затем восстановить).
  Commit: Y | docs(readme): использование + v1-схема story.json + CLI-аргументы

## Final verification wave
> Запускается параллельно после ВСЕХ todo. ВСЕ должны APPROVE. Покажите результаты и ждите явного «окей» пользователя перед объявлением завершённым.
- [ ] F1. Аудит соответствия плану — каждое todo T1-T15 реализовано как написано, все "Must NOT do" соблюдены (без Terminal.Gui/Ink/Yarn/MessagePack/Markdig/FluentAssertions/CanvasImage), подтипы `Command` union определены в T7 (T11/T12 только потребляют), разрешение путей сохранений через `AppContext.BaseDirectory` не cwd, csproj копирует `story.json` в вывод. Доказательство `.omo/evidence/F1-text-quest-engine.txt`.
- [ ] F2. Ревью качества кода — nullable-аннотации везде, record'ы где заявлена иммутабельность, методы evaluator чистые (без мутации), `dotnet build -c Release -warnaserror` для проекта движка. Доказательство `.omo/evidence/F2-text-quest-engine.txt`.
- [ ] F3. Реальная ручная QA — агент-исполнимый бинарный smoke + end-to-end-через-скриптованный-ввод: (a) запустить `dotnet run --project src/TextQuestEngine --no-typewriter` с захватом stdout, assert запускается и рендерит Figlet-заголовок и тело первого узла «Фонаря» (stdout содержит ожидаемые фрагменты); (b) полное покрытие multi-ending + save/resume уже детерминированно ассертится `GoldenReplayTests` T14 через `ScriptedInput` — F3 подтверждает T14 зелёный. Краевой случай реального stdin: опциональный прогон через piped скрипты стрелок + Enter через маленький хелпер, если worker хочет упражнить реальный путь `ConsoleInput`; если семантика `TestConsole.PushKey` отличается от реального терминала, трактовать как документированное ограничение и полагаться на T14. Доказательство `.omo/evidence/F3-text-quest-engine.txt`.
- [ ] F4. Верность скоупу — подтвердить отсутствие Ink/Yarn/Twine/Terminal.Gui/FluentAssertions/MessagePack/Markdig/CanvasImage в любом .csproj или исходном файле; `stories/TheLantern/story.json` — чистые данные (без C#); демо и тесты зелёные; README соответствует отгружаемому поведению. Доказательство `.omo/evidence/F4-text-quest-engine.txt`.

## Commit strategy
- Один коммит на todo (15 коммитов), формат сообщения `<type>(<scope>): <summary>` (conventional-style). Типы: `chore`, `feat`, `test`, `docs`. Scopes: `scaffold`, `stories`, `core`, `rendering`, `input`, `integration`, `readme`.
- Коммитить только после того, как `dotnet build` + `dotnet test` (отфильтрованные к новым тестам) этого todo зелёные; никогда не коммитить красное.
- Каждая волна заканчивается wave-зелёным как неявный чекпойнт; без squash.
- Финальная верификация (F1-F4) НЕ коммитит продукт-код, если не находит дефект; фиксы получают свои коммиты `fix(<scope>): ...`.

## Success criteria
- `dotnet build TextQuestEngine.sln -c Release` выходит 0 из чистого корня репо.
- `dotnet test --nologo` выходит 0 со всеми зелёными тестами в `EngineTests`, `ModelTests`, `GameStateTests`, `EvaluatorTests`, `StoryLoaderTests`, `StoryValidatorTests`, `SaveManagerTests`, `RendererTests`, `RenderFeaturesTests`, `ChoiceMenuTests`, `CommandParserTests`, `TheLanternStoryTests`, `GoldenReplayTests`.
- `dotnet run --project src/TextQuestEngine --no-typewriter` запускается и печатает заголовок «Фонаря» + тело первого узла; полное multi-ending + save/resume верифицировано зелёным `GoldenReplayTests` через `ScriptedInput`.
- В движке НЕТ ссылок на Ink / Yarn Spinner / Twine / Terminal.Gui / SharpConsoleUI / XenoAtom / MessagePack / Markdig / FluentAssertions / `CanvasImage` в любом .csproj или исходном файле.
- `stories/TheLantern/story.json` существует, валидируется без ошибок и является чистыми JSON-данными.