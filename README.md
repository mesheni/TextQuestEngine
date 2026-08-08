# TextQuestEngine

Консольный движок интерактивной литературы (text quest / interactive fiction) на C# (.NET 8).
Движок читает истории в собственном JSON-формате v1 (node-graph: узлы, выборы, условия, сайд-эффекты),
рендерит их через Spectre.Console (печатная машинка, панели, figlet) и поддерживает сохранения
в именованных слотах. В комплекте — демо-квест «Фонарь» с тремя концовками, упражняющий все функции
формата. Архитектура: фиксированный цикл input → update → render, иммутабельный `GameState`,
чистые evaluator'ы условий/эффектов, абстракции `IRenderer`/`IInput`/`ISaveManager` поверх Spectre.

## Запуск

```sh
# Демо-история «Фонарь» (копируется рядом с exe при сборке)
dotnet run --project src/TextQuestEngine

# Произвольная история
dotnet run --project src/TextQuestEngine -- --story <path>

# Параметры
dotnet run --project src/TextQuestEngine -- --story stories/TheLantern/story.json \
                                              --saves-dir stories/.saves \
                                              --no-typewriter
```

| Аргумент | Назначение | По умолчанию |
| --- | --- | --- |
| `--story <path>` | Путь к story.json | `<output>/stories/TheLantern/story.json` |
| `--saves-dir <path>` | Корень директории сохранений | `<output>/stories/.saves` |
| `--no-typewriter` | Отключить эффект печатной машинки (`TypewriterMsPerChar=0`) | выключен |

Управление в игре: меню выборов (стрелки + Enter), `Escape` — выход с подтверждением,
free-text режим с глаголами (`look`, `inventory`, `save [слот]`, `load <слот>`, `quit`, `help`, `go <nodeId>`).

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
`hasItem` (+`item`). Отсутствующий флаг → `false`; отсутствующая переменная → ошибка загрузки исполнения
(числовые переменные инициализируются через `setVar`).

**Формы сайд-эффектов** (`$type`): `setFlag` (+`flag`, `value`), `clearFlag` (+`flag`, удаляет ключ),
`setVar` (+`var`, `value`), `incVar` (+`var`, `delta`), `addItem`/`removeItem` (+`item`),
`goto` (+`targetNodeId`).

Терминальные узлы (концовки) — с пустым `choices: []`; рекомендуется помечать концовку эффектом
`{ "$type": "setFlag", "flag": "ending", "value": true }` на выборе, ведущем в неё (иначе валидатор
выдаст предупреждение).

## Сохранения

Снимки состояния пишутся в `stories/.saves/<storyId>/<slot>.json` (схема v1, версия 1).
`storyId` — id истории из story.json. Слот по умолчанию (команда `save` без имени) — `autosave`.
Загрузка слота, принадлежащего другой истории, отклоняется.

## Новая история

1. Создайте `stories/<Name>/story.json` в формате v1 (см. выше; за основу можно взять
   `stories/TheLantern/story.json`).
2. Прогоните валидацию: `dotnet test --filter ~StoryLoaderTests` (или добавьте тест по образцу
   `TheLanternStoryTests`) — висячие `target`/`goto`, тупики и неизвестные ссылки в условиях будут найдены.
3. Запустите: `dotnet run --project src/TextQuestEngine -- --story stories/<Name>/story.json`.

## Сборка и тесты

```sh
dotnet build TextQuestEngine.sln -c Release
dotnet test --nologo
```
