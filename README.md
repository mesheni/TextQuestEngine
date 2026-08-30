# TextQuestEngine

Консольный движок интерактивной литературы (text quest / interactive fiction) на C# (.NET 8).
Движок читает истории в собственном JSON-формате v1 (node-graph: узлы, выборы, условия, сайд-эффекты)
и рендерит их в полноэкранном TUI на Spectre.Console (несмываемая раскладка: панель узла, сайдбар
инвентаря, журнал сообщений, меню в футере; печатная машинка, figlet-сплэш) с поддержкой сохранений
в именованных слотах. В комплекте — демо-квест «Фонарь» с тремя концовками, упражняющий все функции
формата. Архитектура: фиксированный цикл input → update → render, иммутабельный `GameState`,
чистые evaluator'ы условий/эффектов, абстракции `IRenderer`/`IInput`/`ISaveManager` поверх Spectre.

## Запуск

```sh
# Демо-история «Фонарь» (копируется рядом с exe при сборке) — полноэкранный TUI
dotnet run --project src/TextQuestEngine

# Произвольная история
dotnet run --project src/TextQuestEngine -- --story <path>

# Все параметры
dotnet run --project src/TextQuestEngine -- --story stories/TheLantern/story.json \
                                              --saves-dir stories/.saves \
                                              --no-typewriter \
                                              --plain
```

| Аргумент | Назначение | По умолчанию |
| --- | --- | --- |
| `--story <path>` | Путь к story.json | `<output>/stories/TheLantern/story.json` |
| `--saves-dir <path>` | Корень директории сохранений | `<output>/stories/.saves` |
| `--no-typewriter` | Отключить эффект печатной машинки (`TypewriterMsPerChar=0`) | выключен |
| `--plain` | Потоковый режим (скроллящийся вывод + меню Spectre) вместо TUI — для неинтерактивных консолей | выключен |
| `--help` | Справка по аргументам | — |

Имена аргументов регистронезависимы; значения по умолчанию разрешаются от директории exe
(build-вывод), а не от cwd.

## Управление (TUI)

Полноэкранный режим работает в интерактивном терминале (Windows Terminal, современный conhost;
кодировка UTF-8 включается автоматически).

| Клавиша | Действие |
| --- | --- |
| `↑`/`↓`, `Enter` | Выбор варианта в меню |
| `S` | Сохранить (ввод имени слота; Enter — `autosave`) |
| `L` | Загрузить (меню существующих слотов) |
| `I` | Инвентарь |
| `H`, `?` | Помощь |
| `F` | Free-text режим: ввод команд вручную |
| `Q`, `Esc` | Выход с подтверждением (`y`/`n`) |
| `Ctrl+C` | Тихий выход |

Глаголы free-text режима (`F`): `look`/`l`, `inventory`/`inv`/`i`, `save [<слот>]`,
`load <слот>`, `quit`/`q`, `help`/`?` (`go <nodeId>` распознаётся, но зарезервирован и не работает).
В режиме `--plain` доступны только стрелки/Enter/Esc меню.

## Формат story.json (v1)

Имена свойств — camelCase; узлы — словарь «id узла → узел»; выборы содержат `target` и `effects`;
union'ы условий и сайд-эффектов сериализуются через полиморфный дискриминатор `$type`.

Минимальный пример:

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

**Формы условий** (`$type`): `flagIsSet` (+`flag`), `varEq`/`varGt`/`varLt` (+`var`, `value`),
`hasItem` (+`item`). Отсутствующий флаг → `false`; отсутствующая переменная → ошибка исполнения
с внятным сообщением и выходом (числовые переменные инициализируются через `setVar`).

**Формы сайд-эффектов** (`$type`): `setFlag` (+`flag`, `value`), `clearFlag` (+`flag`, удаляет ключ),
`setVar` (+`var`, `value`), `incVar` (+`var`, `delta`), `addItem`/`removeItem` (+`item`),
`goto` (+`targetNodeId` — перекрывает `target` выбора: игрок попадает в goto-узел).

Терминальные узлы (концовки) — с пустым `choices: []`; рекомендуется помечать концовку эффектом
`{ "$type": "setFlag", "flag": "ending", "value": true }` на выборе, ведущем в неё (иначе валидатор
выдаст предупреждение). Валидатор также проверяет существование стартового узла и предупреждает
о дублирующихся `label` в узле.

В телах узлов и метках выборов допустим Spectre markup (`[bold]…[/]`); литеральные квадратные
скобки экранируются удвоением: `[[` и `]]`.

## Сохранения

Снимки состояния пишутся атомарно (temp + rename) в `<saves-dir>/<storyId>/<slot>.json`
(схема v1, `schemaVersion: 1`; версии проверяются при загрузке). `<saves-dir>` по умолчанию —
`stories/.saves` в директории exe (build-вывод — не репозиторий: `dotnet clean` её очищает);
`storyId` — детерминированный GUID, вычисленный из id истории (каталог не совпадает с строкой
id в story.json). Слот по умолчанию (`save` без имени) — `autosave`. Загрузка слота другой истории,
битого файла или несовместимой схемы отклоняется с сообщением, без падения. Имена слотов
санитизируются (без `/`, `\`, `..`).

## Новая история

1. Создайте `stories/<Name>/story.json` в формате v1 (см. выше; за основу можно взять
   `stories/TheLantern/story.json`).
2. Прогоните валидацию: `dotnet test --filter ~StoryLoaderTests` (или добавьте тест по образцу
   `TheLanternStoryTests`) — висячие `target`/`goto`, отсутствующий стартовый узел, тупики,
   дубликаты label и неизвестные ссылки в условиях будут найдены.
3. Запустите: `dotnet run --project src/TextQuestEngine -- --story stories/<Name>/story.json`.

## Сборка и тесты

```sh
dotnet build TextQuestEngine.sln -c Release
dotnet test --nologo
```
