# Структура проекта anya-assistant

Практическая карта репозитория: какой проект за что отвечает и что класть в
каждую папку. Соответствует ТЗ v0.4: локальное CLI-приложение для Windows 11
Pro x64 на .NET 10.

Сейчас это каркас: проекты, папки и контракты. Бизнес-логика добавляется по
этапам из раздела 9 технического задания.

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
CLI Host / Command Router
        │  вызывает прикладные сервисы через DI
        ▼
Application ──────────────► Abstractions
   │  Agent, Modes,            контракты, модели,
   │  Permissions,             enum, ToolDescriptor
   │  Sessions, Tools,
   │  Workspaces
   ├──► Brains         (IBrain: CommandOnly / Cloud / Local)
   ├──► Plugins.*      (ITool: System / Code / Web)
   ├──► Infrastructure (SQLite, секреты, настройки)
   └──► Platform       (Windows: файлы, процессы, Git, терминал)
```

Правила:

- `AnyaAssistant.Abstractions` не зависит ни от чего и публикуется как SDK.
- Проект плагина ссылается только на `AnyaAssistant.Abstractions`.
- `Application` не знает о конкретных мозгах, инструментах и Windows: получает
  их через интерфейсы и DI.
- `CLI` не содержит бизнес-логики: разбирает ввод, вызывает сервис, печатает
  результат.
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
| `AnyaAssistant.Cli` | CLI Host, Command Router, ввод/вывод, подтверждения | GPL-3.0-or-later |

## 4. Что класть в папки

### AnyaAssistant.Abstractions

| Папка | Содержимое |
| --- | --- |
| `Models/` | Сущности и DTO: `Session`, `Message`, `ToolInvocation`, `AuditEntry`, `BrainProfile`, `Workspace`, `PluginRecord`, `SessionArtifact` |
| `Enums/` | `BrainKind`, `SessionMode`, `MessageRole`, `RiskLevel`, `PermissionDecision`, `ToolInvocationStatus`, `AuditDecision`, `ArtifactKind` |
| `Interfaces/` | `IBrain`, `ITool`, `IToolRegistry`, `IPermissionService`, `ISecretStore`, `ISessionService`, `IWorkspaceManager`, `ICodeContextProvider`, репозитории |
| `Tools/` | `ToolDescriptor`, `ToolCall`, `ToolResult` — общие структуры вызова инструмента |

Внешних NuGet-зависимостей быть не должно: этот проект — SDK для авторов
плагинов.

### AnyaAssistant.Application

| Папка | Содержимое |
| --- | --- |
| `Agent/` | `AgentOrchestrator`: цикл brain → tool call → permission → tool result → brain, лимит итераций, отмена |
| `Modes/` | `ModeCoordinator`: выбор `IBrain`, ручной режим «Код», fallback неизвестной команды на резервный профиль |
| `Permissions/` | `PermissionService`, `RiskClassifier`: уровни Safe / Moderate / Dangerous / Critical |
| `Sessions/` | `SessionService`: создание, открытие, история и жизненный цикл chat/code-сессий |
| `Tools/` | `ToolRegistry`: регистрация инструментов, поиск по имени, описания для модели |
| `Workspaces/` | `WorkspaceManager`: выбор, проверка и нормализация путей рабочей области |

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
| `Git/` | `GitAdapter`: status, log, diff, branch, commit |
| `Terminal/` | `TerminalAdapter`: запуск команд, захват вывода, таймауты |

### AnyaAssistant.Plugins.System

| Папка | Содержимое |
| --- | --- |
| `Tools/` | `OpenApplicationTool`, `OpenPathTool`, `OpenUrlTool`, `SearchFilesTool`, `ListDirectoryTool`, `ReadFileTool`, `WriteFileTool`, `MoveFileTool` |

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
| корень | `Program.cs`: сборка DI, запуск интерактивного или однокомандного режима |
| `Commands/` | `CommandRouter` и обработчики: сессии, режимы, рабочие области, настройки, аудит |
| `Input/` | Разбор аргументов, валидация ввода, интерактивное чтение строк |
| `Output/` | Вывод ответов и стриминга, отображение вызовов инструментов, диалоги подтверждения |

### tests и samples

| Путь | Содержимое |
| --- | --- |
| `tests/AnyaAssistant.Application.Tests` | Тесты агента, разрешений, сессий, режимов |
| `tests/AnyaAssistant.Plugins.Tests` | Тесты System, Code и Web инструментов |
| `samples/AnyaAssistant.Plugins.Sample` | Пример внешнего плагина, ссылается только на Abstractions |
| `plugins/` | Пользовательские плагины `plugins/<id>/plugin.json` |

## 5. Куда добавлять новое

| Задача | Куда |
| --- | --- |
| Новая CLI-команда | `Cli/Commands`, зарегистрировать в `CommandRouter` |
| Новый инструмент | Класс `ITool` в `Plugins.<Набор>/Tools` и регистрация в DI |
| Новый мозг или провайдер | `Brains/<Kind>`, реализация `IBrain` |
| Новая сущность БД | `Abstractions/Models`, конфигурация и миграция в `Infrastructure/Persistence` |
| Новый системный вызов Windows | Интерфейс в `Abstractions`, реализация в `Platform` |
| Новая настройка | Модель в `Infrastructure/Settings`, секреты — только в `ISecretStore` |

## 6. Соглашения

- Пространство имён совпадает с путём: `AnyaAssistant.Plugins.System.Tools`.
- Один публичный тип — один файл.
- Все методы с вводом-выводом принимают `CancellationToken`.
- Заголовок `SPDX-License-Identifier: GPL-3.0-or-later` (в Abstractions —
  `LGPL-3.0-or-later`).
- API-ключи не попадают в SQLite, JSON, логи и артефакты.

## 7. Пустые папки и `.gitkeep`

Git не хранит пустые каталоги. Пока в папке нет `.cs`-файлов, там лежит
`.gitkeep`, чтобы структура попала в репозиторий. Файл ничего не делает и
удаляется, как только в папке появляется реальный код.

## 8. Документы

- `docs/anya-assistant_Technical_Specification_v0.4.docx` — требования.
- `docs/anya-assistant_SQLite_Data_Model_v0.4.docx` — сущности, DDL, индексы.
- `docs/anya-assistant_UML_Models_v0.4.docx` — компоненты, классы, сценарии.
- `README.md` — краткое описание и команды сборки.
