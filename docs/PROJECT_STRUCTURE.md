# Структура проекта anya-assistant

Практическая карта репозитория: какой проект за что отвечает и что класть в
каждую папку. Соответствует ТЗ v0.5: локальное приложение для Windows 11 Pro x64
на .NET 10 с двумя интерфейсами — CLI и Web UI в окне Photino.NET.

Сейчас CLI подключён к прикладному ядру: Agent Orchestrator, разрешения,
инструменты System/Code/Web и Brain (CommandOnly, облачный, локальный). Web UI
в Photino.NET остаётся каркасом. Бизнес-логика добавляется по этапам из
раздела 9 технического задания.

## 1. Верхний уровень

```text
anya-assistant/
  AnyaAssistant.slnx        решение .NET
  Directory.Build.props     общие настройки сборки (net10.0, nullable)
  REUSE.toml                лицензии и авторы по путям
  docs/                     ТЗ, модель данных, UML и эта карта
  LICENSES/                 тексты GPL-3.0 и LGPL-3.0
  plugins/                  внешние плагины пользователя (plugin.json)
  samples/                  пример внешнего плагина
  src/                      проекты приложения
  tests/                    unit-тесты
```

## 2. Слои и зависимости

```text
        CLI Host                     Photino Desktop Host
   Command Router                   окно + Web UI (HTML/CSS/JS)
        │                                   │
        │                           UI Bridge (JSON, схема)
        │                                   │
        └──────────────► Application ◄──────┘
                            │
        ┌───────────────────┼────────────────────┐
        ▼                   ▼                    ▼
   Abstractions        Brains / Plugins.*   Infrastructure
   контракты, модели   IBrain, ITool        SQLite, секреты
                            │
                            ▼
                         Platform
                    Windows: файлы, процессы,
                    Git, терминал
```

Правила:

- `AnyaAssistant.Abstractions` не зависит ни от чего и публикуется как SDK.
- Проект плагина ссылается только на `AnyaAssistant.Abstractions`.
- Внешние плагины загружаются `PluginLoader` из `plugins/<id>/plugin.json` в
  отдельный `AssemblyLoadContext`; ошибка одного плагина не останавливает хост.
- `Application` не знает о конкретных мозгах, инструментах, Windows и UI:
  получает их через интерфейсы и DI.
- `CLI` и `Desktop` — хосты. Бизнес-логики в них нет: разобрать ввод, вызвать
  сервис, показать результат.
- `CLI` не зависит от Photino.NET и работает без Web UI.
- `Desktop` не вызывает `Application` напрямую из JavaScript: только через
  `UiBridge`.
- Всё, что обращается к ОС, спрятано за интерфейсами в `Platform`.

## 3. Проекты

| Проект | Ответственность | Лицензия |
| --- | --- | --- |
| `AnyaAssistant.Abstractions` | Контракты, модели, enum, SDK плагинов | LGPL-3.0-or-later |
| `AnyaAssistant.Application` | Прикладное ядро: агент, режимы, разрешения, сессии, реестр инструментов, рабочие области | GPL-3.0-or-later |
| `AnyaAssistant.Brains` | Реализации `IBrain`: CommandOnly, Cloud, Local | GPL-3.0-or-later |
| `AnyaAssistant.Infrastructure` | SQLite/EF Core, репозитории, настройки, секреты | GPL-3.0-or-later |
| `AnyaAssistant.Platform` | Адаптеры Windows: файлы, процессы, Git, терминал | GPL-3.0-or-later |
| `AnyaAssistant.Plugins.System` | Инструменты управления ПК | GPL-3.0-or-later |
| `AnyaAssistant.Plugins.Code` | Инструменты режима «Код» и контекст проекта | GPL-3.0-or-later |
| `AnyaAssistant.Plugins.Web` | `web_search` и `web_fetch` | GPL-3.0-or-later |
| `AnyaAssistant.Cli` | CLI Host: глобальные аргументы, one-shot `ask` и TUI-чат на SharpConsoleUI | GPL-3.0-or-later |
| `AnyaAssistant.UiBridge` | Проверка сообщений Web UI и вызов прикладных сервисов | GPL-3.0-or-later |
| `AnyaAssistant.Desktop` | Photino Desktop Host, окно, встроенный Web UI | GPL-3.0-or-later |

В целевой версии оба хоста используют одни и те же сервисы `Application`,
поэтому сессии, разрешения и аудит у CLI и Web UI общие. Сейчас CLI подключён
к ядру, а Desktop остаётся заготовкой.

## 4. Что класть в папки

### AnyaAssistant.Abstractions

| Папка | Содержимое |
| --- | --- |
| `Models/` | Сущности и DTO: `Session`, `Message`, `ToolInvocation`, `AuditEntry`, `BrainProfile`, `Workspace`, `PluginRecord`, `SessionArtifact` |
| `Enums/` | `BrainKind`, `SessionMode`, `MessageRole`, `RiskLevel`, `PermissionDecision`, `ToolInvocationStatus`, `AuditDecision`, `ArtifactKind` |
| `Interfaces/` | `IBrain`, `ITool`, `IAnyaPlugin`, `IToolRegistry`, `IPermissionService`, `ISecretStore`, `ISessionService`, `IWorkspaceManager`, `ICodeContextProvider`, репозитории |
| `Tools/` | `ToolDescriptor`, `ToolCall`, `ToolResult` — общие структуры вызова инструмента |

Внешних NuGet-зависимостей быть не должно: этот проект — SDK для авторов
плагинов.

### AnyaAssistant.Application

| Папка | Содержимое |
| --- | --- |
| `Agent/` | `AgentService` (Agent Orchestrator): цикл brain → tool call → permission → tool result → brain, лимит итераций (`AgentOptions.MaxIterations`, по умолчанию 5), отмена. Обработчик подтверждений возвращает решение в Brain на следующей итерации; `ConfirmAsync` остаётся для отложенного режима |
| `Modes/` | `ModeCoordinator`: выбор `IBrain`, ручной режим «Код», fallback неизвестной команды на резервный профиль |
| `Permissions/` | `PermissionService`, `RiskClassifier`: уровни Safe / Moderate / Dangerous / Critical. Safe и Moderate — авто, Dangerous — подтверждение, Critical — отдельное явное подтверждение |
| `Plugins/` | `PluginLoader`, `PluginManifest`, `PluginLoadReport`: чтение `plugin.json`, проверка путей и коллизий имён, загрузка сборки в отдельный `AssemblyLoadContext`, регистрация инструментов |
| `Sessions/` | `SessionService`: создание, открытие, история и жизненный цикл chat/code-сессий |
| `Tools/` | `ToolRegistry`: регистрация инструментов, поиск по имени, описания для модели |
| `Workspaces/` | `WorkspaceManager`: выбор, проверка, нормализация и создание рабочей области. Инструменты папки не создают |

### AnyaAssistant.Brains

| Папка | Содержимое |
| --- | --- |
| `CommandOnly/` | `CommandOnlyBrain`: разбор ввода по зарегистрированным командам без сети |
| `Cloud/` | `CloudBrain`: OpenAI-совместимый endpoint, ключ из `ISecretStore` |
| `Local/` | `LocalBrain`: Ollama или совместимый локальный endpoint |

### AnyaAssistant.Infrastructure

| Папка | Содержимое |
| --- | --- |
| `Persistence/` | `AnyaDbContext`, конфигурации сущностей, миграции EF Core, репозитории сессий, сообщений, вызовов, аудита, профилей и рабочих областей |
| `Security/` | `WindowsCredentialSecretStore` — реализация `ISecretStore` через Windows Credential Manager |
| `Settings/` | Модель настроек, чтение/запись JSON в каталог данных пользователя |

### AnyaAssistant.Platform

| Папка | Содержимое |
| --- | --- |
| `Files/` | Поиск, чтение, запись, перемещение файлов; удаление в Корзину Windows |
| `Process/` | Запуск приложений, открытие файлов, папок и URL |
| `Applications/` | `ApplicationCatalog` и источники: Program Files, ProgramData, меню «Пуск», реестр (App Paths, Uninstall), системные программы. Реализует `IApplicationCatalog` из Abstractions |
| `Git/` | `GitAdapter`: status, log, diff, branch, commit |
| `Terminal/` | `TerminalAdapter`: запуск команд, захват вывода, таймауты |

### AnyaAssistant.Plugins.System

| Папка | Содержимое |
| --- | --- |
| `Tools/` | `OpenAppTool` (`system.open_app`), `OpenPathTool`, `OpenUrlTool`, `SearchFilesTool`, `ListDirectoryTool`, `ReadFileTool`, `WriteFileTool`, `MoveFileTool` |

### AnyaAssistant.Plugins.Code

| Папка | Содержимое |
| --- | --- |
| `Context/` | `CodeContextBuilder`: структура проекта, Git, diff, вывод терминала, ошибки сборки и тестов |
| `Tools/` | `ReadFileWithLinesTool`, `SearchProjectTool`, `ApplyPatchTool`, `GitStatusTool`, `GitDiffTool`, `GitCommitTool`, `RunTerminalTool`, `BuildProjectTool`, `RunTestsTool`, `RollbackTool` |

### AnyaAssistant.Plugins.Web

| Папка | Содержимое |
| --- | --- |
| `Tools/` | `WebSearchTool`, `WebFetchTool`; очистка HTML, лимиты размера и времени, блокировка localhost и приватных адресов |

### AnyaAssistant.Cli

| Папка | Содержимое |
| --- | --- |
| корень | `Program.cs` — entry point: разбирает аргументы, собирает DI через `ServiceRegistration` и возвращает код завершения `CliApplication` |
| `Hosting/` | `CliApplication` — `--help`/`--version`, one-shot или интерактивный режим, коды завершения; `ServiceRegistration` — корень композиции DI, конфигурация, Brain, инструменты и логирование; `ApplicationChatBackend` — адаптер `IChatBackend` к `AgentService`; `InteractiveChatRunner` — запуск TUI-чата |
| `Input/` | `CliArgumentParser` — таблица глобальных опций, `--help`/`-h`, `--version`/`-V`, `chat` и имя one-shot команды; `CliOptionCatalog` — дескрипторы опций; `CliInvocation` — результат разбора (`CliAction`, имя команды, аргументы) |
| `Commands/` | CLI Command Router: `ICliCommand`, `CliCommandRouter`, `CliCommandContext`; one-shot `AskCommand` (`ask`), `ToolsCommand` (`tools`), `ToolCommand` (`tool`), `ConfigCommand` (`config`), `WorkspaceCommand` (`workspace`), `StatusCommand` (`status`); общий `ConsoleConfirmation`, `CommandInfo`. Slash-команды TUI: `IChatCommand`, `IChatCommandHost`, `ChatCommandRegistry` (команда в начале ввода, подсказки по слову), `ClearCommand` (`/clear`), `CloseCommand` (`/close`), `HelpCommand` (`/help`), `ToolsChatCommand` (`/tools`), `ConfigChatCommand` (`/config`), `WorkspaceChatCommand` (`/workspace`), `StatusChatCommand` (`/status`) |
| `Ui/` | `ChatWindow` — окно SharpConsoleUI с историей, полем ввода, подсказками, вызовом инструментов и запросом подтверждения; `IChatBackend`/`ChatReply`/`ChatConfirmationRequest` — структурированный контракт чат-бэкенда |

Папки `Output/` больше нет: вывод и TUI-команды живут в `Hosting/`, `Commands/`
и `Ui/`.

### AnyaAssistant.UiBridge

| Папка | Содержимое |
| --- | --- |
| `Messages/` | Модели протокола `id`, `type`, `payload`: запросы из Web UI и события в Web UI |
| `Validation/` | Проверка типа сообщения, схемы payload и максимального размера; отклонение неизвестных сообщений |
| `Handlers/` | Обработчики разрешённых типов сообщений: вызов сервиса `Application`, подписка на события, отмена запроса |
| корень | `UiBridge`: точка входа моста, регистрация обработчиков, отправка событий через `SendWebMessage` |

Мост не даёт вызывать произвольные .NET-методы: только зарегистрированные типы
сообщений с проверенным payload.

### AnyaAssistant.Desktop

| Папка | Содержимое |
| --- | --- |
| корень | `Program.cs`: создание окна Photino.NET, регистрация схемы `app://`, запуск UI Bridge |
| `WebUI/` | `index.html`, `styles.css`, `app.js` — статические файлы, встраиваемые в сборку |
| `Bridge/` | Подключение `UiBridge` к окну: `SendWebMessage`, `window.external.sendMessage`, маршрутизация ответов |

Пакет — только `Photino.NET`. `Photino.NET.Server`, `Photino.Blazor` и
`Microsoft.AspNetCore.*` не подключаются: HTTP-сервера и сетевого порта нет.

### tests и samples

| Путь | Содержимое |
| --- | --- |
| `tests/AnyaAssistant.Application.Tests` | Тесты агента, разрешений, сессий, режимов и загрузчика плагинов |
| `tests/AnyaAssistant.Plugins.Tests` | Тесты System, Code и Web инструментов |
| `samples/AnyaAssistant.Plugins.Sample` | Рабочий пример внешнего плагина: `IAnyaPlugin`, `plugin.json`, инструмент `sample.hello`; ссылается только на Abstractions |
| `plugins/` | Пользовательские плагины `plugins/<id>/plugin.json` |

## 5. Поток сообщений Web UI

```text
Web UI (JS)
   │ window.external.sendMessage(JSON: id, type, payload)
   ▼
Photino Desktop Host
   │ MessageReceived
   ▼
UiBridge.Validation ──► отклонено: событие error, запись в аудит
   │ ok
   ▼
UiBridge.Handlers ──► Application (сессия, агент, разрешение)
   │
   ▼
SendWebMessage(JSON: id, type, payload) ──► Web UI
```

Правила протокола:

- `id` связывает запрос, потоковый ответ, запрос подтверждения и отмену.
- Отмена — сообщение `cancel` с тем же `id`; оно передаётся в
  `CancellationToken` прикладного сервиса.
- Решение по подтверждению принимается только для `id`, который запрашивал
  `PermissionService`; решение без запроса отклоняется.
- Текст модели, инструментов и веб-страниц выводится как текст, не как HTML.
- В Release DevTools и контекстное меню WebView отключены.

## 6. Куда добавлять новое

| Задача | Куда |
| --- | --- |
| Новая CLI-команда | `Cli/Commands`, реализовать `ICliCommand` и зарегистрировать в DI (`CliCommandRouter` собирается из `IEnumerable<ICliCommand>`) |
| Новая slash-команда TUI | `Cli/Commands`, реализовать `IChatCommand` и зарегистрировать в DI (`ChatCommandRegistry` собирается из `IEnumerable<IChatCommand>`) |
| Новый инструмент | Класс `ITool` в `Plugins.<Набор>/Tools` и регистрация в DI |
| Внешний плагин | Сборка с `IAnyaPlugin` и `plugin.json` в `plugins/<id>/`; ссылаться можно только на `Abstractions` |
| Новый мозг или провайдер | `Brains/<Kind>`, реализация `IBrain` |
| Новая сущность БД | `Abstractions/Models`, конфигурация и миграция в `Infrastructure/Persistence` |
| Новый системный вызов Windows | Интерфейс в `Abstractions`, реализация в `Platform` |
| Новая настройка | Модель в `Infrastructure/Settings`, секреты — только в `ISecretStore` |
| Новый тип сообщения Web UI | Модель в `UiBridge/Messages`, проверка в `Validation`, обработчик в `Handlers` |
| Новый экран Web UI | `Desktop/WebUI`, без бизнес-логики и без прямых вызовов .NET |

## 7. Кто что делает

| Участник | Проекты и папки |
| --- | --- |
| сас | `Desktop`, `UiBridge`, `Abstractions`, `Cli`, `Platform`, `Infrastructure`, `Application/Sessions`, `Application/Workspaces`, `Application/Modes` |
| гей | `Brains`, `Plugins.System`, `Plugins.Code`, `Plugins.Web`, `Application/Agent`, `Application/Permissions`, `Application/Tools` |
| айдк | `Desktop/WebUI` |

Правила работы втроём:

- `Abstractions` меняет только владелец контрактов; остальные присылают PR.
- Новый вызов ОС сначала появляется интерфейсом в `Abstractions`, потом
  реализацией в `Platform`.
- Web UI не обходит `UiBridge` и не вызывает `Application` напрямую.
- Один проект — один владелец, чтобы не ловить конфликты в Git.

## 8. Соглашения

- Пространство имён совпадает с путём: `AnyaAssistant.Plugins.System.Tools`.
- Один публичный тип — один файл.
- Все методы с вводом-выводом принимают `CancellationToken`.
- Заголовок лицензии в исходниках ставится по шаблону ниже (в Abstractions —
  `LGPL-3.0-or-later`).

<!-- REUSE-IgnoreStart -->
```csharp
// SPDX-License-Identifier: GPL-3.0-or-later
```
<!-- REUSE-IgnoreEnd -->
- API-ключи не попадают в SQLite, JSON, логи и артефакты.
- HTML/CSS/JS не содержат бизнес-логики и не обращаются к файлам и сети.

## 9. Пустые папки и `.gitkeep`

Git не хранит пустые каталоги. Пока в папке нет `.cs`-файлов, там лежит
`.gitkeep`, чтобы структура попала в репозиторий. Файл ничего не делает и
удаляется, как только в папке появляется реальный код.

В `src/AnyaAssistant.Cli` папки `Commands/`, `Input/` и `Ui/` содержат реальный
код, поэтому `.gitkeep` там удалён.

## 10. Документы

- `docs/anya-assistant_Technical_Specification_v0_5.docx` — требования.
- `docs/anya-assistant_SQLite_Data_Model_v0.4.docx` — сущности, DDL, индексы.
- `docs/anya-assistant_UML_Models_v0.4.docx` — компоненты, классы, сценарии.
- `README.md` — краткое описание и команды сборки.