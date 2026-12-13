# Аня (anya-assistant)

Целевая версия — локальный ИИ-ассистент для Windows 11 Pro x64 с двумя
интерфейсами: терминал и Web UI в окне Photino.NET. Аня выполняет команды
пользователя через инструменты: запускает приложения, открывает файлы, папки и
ссылки, ищет информацию, читает и изменяет файлы и помогает работать с кодом.

Мозги сменные: облачная модель, локальная модель или режим без ИИ.
В целевой версии оба интерфейса используют одни прикладные сервисы, сессии,
разрешения и аудит.

> **Статус: интеграция CLI и Application (v0.5).** CLI-хост использует
> прикладное ядро `Application`: цикл агента, разрешения, реестр инструментов,
> CommandOnly, облачный или локальный Brain и инструменты System, Code и Web. Интерактивный TUI на
> SharpConsoleUI показывает ответы, вызовы инструментов, статусы и запросы
> подтверждения. Web UI (Photino Desktop Host, UI Bridge) остаётся каркасом.

## Интерфейсы

| Интерфейс | Проект | Как работает |
| --- | --- | --- |
| CLI | `AnyaAssistant.Cli` | TUI-чат на SharpConsoleUI и one-shot команды (`ask`); глобальные опции `--json`, `--non-interactive`, `--no-color`, `--config` и другие. Работает через Application, не зависит от Photino.NET |
| Web UI | `AnyaAssistant.Desktop` | Окно Photino.NET, HTML/CSS/JS из встроенных ресурсов, обмен JSON через UI Bridge |

## Текущее состояние

| Что | Сейчас |
| --- | --- |
| CLI | Разбор глобальных опций, `--help`/`-h`, `--version`/`-V`, one-shot команды и интерактивный `chat` на SharpConsoleUI. One-shot: `ask`, `tools`, `tool`, `config`, `workspace`, `status`. Slash-команды: `/help`, `/clear`, `/close`, `/tools`, `/config`, `/workspace`, `/status`; выполняются в начале сообщения. При `--json` one-shot результат и ошибки выводятся структурированным JSON в stdout, логи — в stderr |
| Ядро | `AnyaAssistant.Application` подключён к CLI через `ApplicationChatBackend`: цикл агента, `PermissionService`, `ToolRegistry`, CommandOnly/облачный/локальный Brain и инструменты System, Code и Web. Dangerous-действия требуют подтверждения, Critical — явного подтверждения; результат решения возвращается в Brain |
| Плагины | Внешние сборки из `plugins/<id>/plugin.json` загружаются в отдельный `AssemblyLoadContext` и регистрируют свои `ITool`. Ошибка одного плагина не останавливает хост и остальные плагины |
| Web UI | Photino Desktop Host и UI Bridge — заготовки; окно ещё не создаётся |

Ниже описана целевая модель. Возможности из раздела «Возможности целевой
версии» — план, а не текущее состояние.

ASP.NET Core, Kestrel, Blazor, HTTP-сервер и сетевой порт не используются.
Web UI загружается по внутренней схеме `app://`; мост принимает только
зарегистрированные типы сообщений с проверкой схемы и размера.

## Режимы мозга

Это целевая модель: в текущем прототипе ни один режим ещё не подключён.

| Режим | Назначение | Сеть |
| --- | --- | --- |
| `CommandOnly` | Режим по умолчанию. Сопоставляет ввод с зарегистрированными командами и запускает разрешённые инструменты. | Не нужна |
| `Cloud` | Облачная модель через OpenAI-совместимый API или адаптер провайдера. | Нужна |
| `Local` | Локальная модель через Ollama или совместимый endpoint. | Не нужна |

Все режимы реализуют один интерфейс `IBrain`. При неизвестной команде
`CommandOnly` передаёт запрос включённому резервному Cloud/Local-профилю, если
он настроен. Иначе ассистент сообщает, что команда не распознана.

## Возможности целевой версии (план)

- **Управление ПК.** Запуск приложений, открытие файлов, папок и URL, поиск,
  просмотр каталогов, чтение, создание, изменение и перемещение файлов в
  разрешённых областях.
- **Режим «Код».** Контекст выбранной рабочей области, Git, терминал, diff,
  контрольные точки, сборка, тесты и откат изменений.
- **Веб-инструменты.** `web_search` и `web_fetch` с очисткой HTML, лимитами
  размера и времени и защитой от обращений в локальную сеть.
- **Разрешения.** Четыре уровня риска, подтверждение опасных действий, рабочие
  области и журнал аудита.
- **Плагины.** Внешние инструменты подключаются через SDK
  `AnyaAssistant.Abstractions`.
- **Хранение.** SQLite и EF Core для сессий, сообщений, вызовов инструментов,
  рабочих областей, профилей мозга, плагинов, артефактов и аудита.

## Безопасность

Решение о выполнении принимает код, а не модель. Enum `RiskLevel` и таблица ниже
совпадают: `Safe`, `Moderate`, `Dangerous`, `Critical`. Каждый вызов инструмента
проходит `PermissionService` до исполнения.

| Уровень | Примеры | Политика |
| --- | --- | --- |
| `Safe` | Чтение файлов, поиск, `git status/log/diff`, сборка и тесты | Выполнять автоматически |
| `Moderate` | Изменение файлов в рабочей области, патчи, staging, обычный commit | Выполнять автоматически, показывать diff |
| `Dangerous` | Запуск приложений, удаление и массовая перезапись, `git reset --hard`, `git clean`, force push, обращения в сеть | Показать последствия и ждать подтверждения |
| `Critical` | Права администратора, реестр, службы, выключение ПК, разделы дисков | Требовать отдельного явного подтверждения |

Запуск приложений всегда идёт с вопросом пользователю. Приложения ищутся
автоматически (Program Files, ProgramData, меню «Пуск», реестр); модель передаёт
только название, путь берётся из каталога, аргументы запуска не принимаются.
Инструменты, которые сейчас ещё помечены `Dangerous` (веб, запись файлов), по ТЗ
можно перевести в `Moderate` отдельным решением.

Ключи API хранятся в Windows Credential Manager через `ISecretStore` и не
попадают в SQLite, JSON-настройки и логи. Внешний контент считается
недоверенными данными, а не инструкциями.

Web UI считается недоверенным: каждое сообщение из JavaScript проверяется по
типу, схеме и размеру. Подтверждение Dangerous и Critical привязано к `id`
запроса `PermissionService`; ответ без запроса отклоняется. Текст модели и
инструментов выводится как текст, не как HTML.

## Архитектура

Контракты отделены от реализаций. Модели, enum и интерфейсы живут в
`AnyaAssistant.Abstractions`; остальные проекты зависят от него, а не друг от
друга. Всё, что обращается к Windows, спрятано за интерфейсами платформенного
слоя. Хосты (CLI и Desktop) не содержат бизнес-логики.

| Проект | Назначение |
| --- | --- |
| `AnyaAssistant.Abstractions` | Модели, enum, интерфейсы. SDK для авторов плагинов, без внешних зависимостей |
| `AnyaAssistant.Application` | Прикладные сервисы, Agent Orchestrator, Mode Coordinator, PermissionService, Tool Registry, сессии и рабочие области |
| `AnyaAssistant.Brains` | `CommandOnlyBrain`, `CloudBrain`, `LocalBrain` и выбор активного мозга |
| `AnyaAssistant.Infrastructure` | SQLite через EF Core, настройки, системное хранилище секретов, репозитории |
| `AnyaAssistant.Platform` | Платформенные адаптеры Windows: процессы, файловая система, Git, терминал |
| `AnyaAssistant.Plugins.System` | Инструменты ПК: приложения, файлы, URL, поиск |
| `AnyaAssistant.Plugins.Code` | Инструменты кода: чтение, поиск, правка, Git, терминал, сборка и тесты |
| `AnyaAssistant.Plugins.Web` | `web_search`, `web_fetch`, очистка HTML и защита от локальной сети |
| `AnyaAssistant.Cli` | CLI Host: глобальные аргументы, справка и версия, one-shot `ask` и TUI-чат на SharpConsoleUI. Работает через `Application` |
| `AnyaAssistant.UiBridge` | Проверка сообщений Web UI, вызов прикладных сервисов, события обратно в JavaScript |
| `AnyaAssistant.Desktop` | Photino Desktop Host: окно, встроенный Web UI, подключение моста |

Структура решения:

```text
anya-assistant/
  AnyaAssistant.slnx
  docs/                  техническое задание, модель данных и UML
  LICENSES/              тексты GPL и LGPL
  plugins/               внешние плагины пользователя
  samples/               пример плагина
  src/                   проекты приложения
  tests/                 проекты unit-тестов ядра и инструментов
```

## Стек

.NET 10, C#, CLI на SharpConsoleUI 2.11.1, Photino.NET + HTML/CSS/JavaScript,
SQLite + EF Core, Windows Credential Manager. Поддерживаемая ОС — Windows 11
Pro x64. Для Web UI нужен WebView2 Runtime (в Windows 11 установлен по
умолчанию). Тесты CLI — xUnit, тесты Application/Brains/Plugins — MSTest; CI
работает на Windows runner.

## Сборка и запуск

Нужен [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet restore AnyaAssistant.slnx
dotnet build AnyaAssistant.slnx
dotnet test AnyaAssistant.slnx
```

Запуск CLI:

```bash
dotnet run --project src/AnyaAssistant.Cli -- --help
dotnet run --project src/AnyaAssistant.Cli -- --version
dotnet run --project src/AnyaAssistant.Cli -- ask "помощь"
dotnet run --project src/AnyaAssistant.Cli -- --json ask "помощь"
dotnet run --project src/AnyaAssistant.Cli -- tools
dotnet run --project src/AnyaAssistant.Cli -- tool system.get_datetime
dotnet run --project src/AnyaAssistant.Cli -- status
dotnet run --project src/AnyaAssistant.Cli -- chat
```

| Команда | Что делает |
| --- | --- |
| `ask <текст>` | один запрос через Application: ответ Brain, вызовы инструментов и подтверждения |
| `tools` | список зарегистрированных инструментов и уровней риска |
| `tool <имя> [json]` | прямой вызов инструмента через `AgentService` с проверкой разрешений |
| `config` | несекретные настройки Brain, WebSearch, workspace и CLI |
| `workspace` | текущая рабочая область для Code-инструментов |
| `status` | версия, Brain, workspace, число инструментов и режим вывода |

Подробная инструкция по запуску, настройке workspace, вызову `code.write_file`,
JSON-режиму и подтверждениям: [docs/CLI_USAGE.md](docs/CLI_USAGE.md).

В интерактивном чате доступны `/help`, `/clear`, `/close`, `/tools`, `/config`,
`/workspace` и `/status`. Без аргументов CLI открывает интерактивный чат.
One-shot команда `ask` отправляет запрос через Application и показывает вызовы
инструментов и их статусы. Опасные действия требуют подтверждения в терминале;
при `--non-interactive` или недоступном вводе они отклоняются.

> TUI-чат требует настоящего терминала. При перенаправлении stdin/stdout
> (`|`, файл, CI) интерактивный режим завершится ошибкой использования и
> предложит `--help` или `ask`.

Коды завершения: 0 — успех, 1 — ошибка выполнения или недоступный интерактивный
режим, 2 — некорректные аргументы или неизвестная команда, 130 — отмена по
Ctrl+C.

Запуск Web UI:

```bash
dotnet run --project src/AnyaAssistant.Desktop
```

Сейчас CLI работает через прикладное ядро: ведёт диалог выбранным Brain,
выполняет инструменты через `ToolRegistry` и `PermissionService`, показывает
результаты и запрашивает подтверждения. Сессии и режимы остаются следующими
этапами. Окно Photino.NET ещё не создаётся. Это ожидаемое состояние каркаса,
а не ошибка сборки.

## Документация

- [docs/CLI_USAGE.md](docs/CLI_USAGE.md) — как запускать CLI, настраивать workspace и вызывать инструменты
- [docs/PROJECT_STRUCTURE.md](docs/PROJECT_STRUCTURE.md) — структура решения: что за проект и что класть в каждую папку
- [docs/anya-assistant_Technical_Specification_v0_5.docx](docs/anya-assistant_Technical_Specification_v0_5.docx) — техническое задание
- [docs/anya-assistant_SQLite_Data_Model_v0.4.docx](docs/anya-assistant_SQLite_Data_Model_v0.4.docx) — модель данных SQLite
- [docs/anya-assistant_UML_Models_v0.4.docx](docs/anya-assistant_UML_Models_v0.4.docx) — архитектура и UML-модели
- [CONTRIBUTING.md](CONTRIBUTING.md) — требования к коду и порядок работы

## Плагины

Плагин — отдельная сборка с манифестом `plugin.json`, которая лежит в
`plugins/<id>/` и загружается в собственный `AssemblyLoadContext`. Проект
плагина может ссылаться только на `AnyaAssistant.Abstractions`; это правило
проверяется тестом архитектуры.

Структура каталога:

```text
plugins/
  sample.hello/
    plugin.json
    AnyaAssistant.Plugins.Sample.dll
```

Пример манифеста:

```json
{
  "id": "sample.hello",
  "name": "Sample Hello Plugin",
  "version": "1.0.0",
  "description": "Пример внешнего плагина.",
  "assembly": "AnyaAssistant.Plugins.Sample.dll",
  "entryType": "AnyaAssistant.Plugins.Sample.SamplePlugin",
  "enabled": true
}
```

Поля:

| Поле | Обязательно | Назначение |
| --- | --- | --- |
| `id` | да | Уникальный идентификатор: латиница, цифры, `.`, `_`, `-` |
| `name` | да | Отображаемое имя |
| `version` | да | Версия плагина |
| `assembly` | да | Относительный путь к `.dll` внутри каталога плагина |
| `entryType` | да | Полное имя типа, реализующего `IAnyaPlugin` |
| `description` | нет | Описание для человека |
| `enabled` | нет | `false` пропускает плагин без загрузки, по умолчанию `true` |

Точка входа реализует `IAnyaPlugin` и возвращает инструменты `ITool`:

```csharp
public sealed class SamplePlugin : IAnyaPlugin
{
    public IReadOnlyCollection<ITool> CreateTools() => [new HelloTool()];
}
```

Готовый пример — в
[samples/AnyaAssistant.Plugins.Sample](samples/AnyaAssistant.Plugins.Sample).
Соберите его, скопируйте DLL и `plugin.json` в `plugins/sample.hello/` и
запустите `anya-assistant tools`: в списке появится `sample.hello`.

Каталог и включение плагинов настраиваются в `appsettings.json`, переменными
окружения `ANYA_Plugins__Directory` / `ANYA_Plugins__Enabled` или через
`--config`:

```json
{
  "Plugins": {
    "Directory": "plugins",
    "Enabled": true
  }
}
```

По умолчанию используется `./plugins`, если он существует, иначе каталог
`plugins` рядом с исполняемым файлом. Ошибки манифеста или загрузки сборки
логируются, но не мешают загрузить остальные плагины. Сборка
`AnyaAssistant.Abstractions` общая для хоста и плагинов, поэтому их `ITool`
совместимы.

Плагин выполняется с правами текущего пользователя Windows. Песочницы нет,
поэтому подключать стоит только доверенный код.

## Лицензия

Приложение и все проекты, кроме SDK, распространяются под
[GPL-3.0-or-later](LICENSES/GPL-3.0-or-later.txt).
`AnyaAssistant.Abstractions` — SDK для авторов плагинов — под
[LGPL-3.0-or-later](LICENSES/LGPL-3.0-or-later.txt), чтобы плагины могли иметь
любую лицензию.