# Структура решения

[Анализ архитектуры](ANALYSIS.md) · [Провайдеры DLL](PROVIDERS.md) · [Схема SQLite](DATA_MODEL.md) · [WebUI и мост](WEBUI_HANDOFF.md)

В корне находится `AnyaAssistant.slnx`. Все проекты собираются для .NET 10,
версии NuGet-пакетов централизованы в `Directory.Packages.props`
(`ManagePackageVersionsCentrally`), общие свойства — в `Directory.Build.props`.

| Проект в `src/AnyaAssistant.*` | Где искать реализацию |
| --- | --- |
| `Abstractions` | `Interfaces`, `Models` и `Tools` содержат контракты, имена инструментов и проверку аргументов |
| `Application` | `Agent/AgentService` управляет циклом и подтверждениями. `Chat/ChatSession` — единое ядро диалога: профиль, чат, история, команды, маршрутизация и streaming; `Chat/ChatSettingsService` держит `/config`, ключи Cloud API и настройки поиска; `Chat/SearchProfile` описывает провайдеров поиска и правила endpoint; `BrainMode`/`BrainModes` — режимы. `LiveChat`, `ChatIntent`, `Profile`, `IChatSessionStorage` — здесь же. `Permissions`, `Workspaces`, `Tools`, `Plugins` отвечают за разрешения, рабочую папку, валидацию аргументов, реестр и загрузку DLL с `plugins.lock` |
| `Brains` | `CommandOnly` разбирает локальные команды, `Local` и `Cloud` используют `Shared/BrainProtocol` для сборки промпта и разбора ответа |
| `Platform` | `Applications` собирает каталог Windows (ярлыки, реестр, AUMID). `Files`/`Process`/`Terminal` — общие адаптеры ОС: корзина/проводник или xdg-open, безопасный запуск без shell, shell-команды. Git сюда не входит |
| `Infrastructure` | `Persistence/ConversationStore` хранит сообщения и аудит в SQLite через EF Core; `Security/WindowsSecretStore` читает учётные данные Windows |
| `Plugins.System` | Запуск приложения с подтверждением, `system.run_command` и чтение системных данных |
| `Plugins.Code` | Файлы (список, поиск, чтение, запись, правка, удаление в корзину), Git-инструменты (`git_status/log/diff/branch/commit`), `GitClient`, `DirectoryLease`, запрет секретных путей. Команды сборки/тестов и контрольные точки — в планах |
| `Plugins.Web` | HTTPS-клиент, проверка адресов, Google, SearXNG и Bing RSS (плюс штатный DuckDuckGo в ядре поиска) |
| `Cli` | `Hosting/ServiceRegistration` собирает зависимости и подключает `ChatSession` к TUI/one-shot `ask`, `Input` разбирает аргументы, `Commands` выполняет команды, `Ui/ChatWindow` — интерфейс |
| `UiBridge` | `ChatBridge` проверяет размер, тип и схему, ведёт лимиты, отмену и подтверждения. `Messages/` — записи сообщений (`BridgeMessage`, `DesktopMessage`, `HistoryMessage`, `PreferencesMessage`, `ToolSettingsMessage`, `VoiceSettingsMessage`) и `OutgoingMessage`; `Validation/MessageValidator` — строгая схема; `Handlers/` — `State`, `Desktop`, `Preferences`, `History`, `Cloud`, `Search`, `Mode`, `CommandSettings`, `ToolSettings`, `VoiceSettings`, `Ask`, `Voice`, `Speak` и `BridgeHandlerDispatcher`; `Desktop/` — `DesktopPreferences` и `Shortcut`; `Speech/` — захват, распознавание, синтез, каталог голосов и `VoiceSettings` |
| `Runtime` | `RuntimeServices`, `BrainRuntime`, `CloudRuntime`, `SearchRuntime`, `FileChatSessionStorage`, `CommandRegistryStore`, `LegacyDataMigration`, `SessionErrors`, `UiText`, `StudioFileLoggerProvider`, `StudioSession`. `Settings/` — `PreferenceStore` (`preferences.json`: режим, модели, хранилище, поведение, закрепления) и `StudioPreferences`; `History/` — `StudioHistory` (поиск, страницы, закрепление, удаление, экспорт); `Tools/` — `ToolSettingsStore` и ручной запуск инструментов |
| `Desktop` | Photino-окно и встроенный WebUI (`WebUI/`: `index.html`, `core/`, `components/`, `features/`, `styles/`, `assets/`). `EmbeddedUi` отдаёт `app://anya/*` из ресурсов, подставляет CSP/channel и встраивает шрифты; `TrayIcon` и `GlobalHotkeys` обслуживают трей, настройки окна и глобальные сочетания; `Program` поддерживает `--smoke-test` |

## Поставка инструментов

[Штатные плагины](PLUGINS.md) реализуют `IAnyaPlugin` (API v1) из
`Abstractions`. Runtime передаёт `PluginContext` в конструктор. Реализация
`ReviewedWriter` находится в `Plugins.Code`, фабрика поиска — в `Plugins.Web`.
Пользовательские переключатели плагинов и инструментов хранятся в
`tool-settings.json` (через `ToolSettingsStore`), изменения применяются без
перезапуска; критические действия требуют подтверждения.

## Хранение

Каталог данных по умолчанию — `%LOCALAPPDATA%\AnyaAssistant` (переопределяется
`--data-dir`, `ANYA_DATA`, устаревшим `ANYA_STUDIO_DATA`). В нём лежат
`preferences.json`, `cloud.json`, `search.json`, `voice.json`, `desktop.json`,
`plugins.lock`, журналы, экспорт истории и SQLite-база.

- `preferences.json` хранит только явные настройки пользователя: режим,
  модели, пути хранилища, поведение и закреплённые чаты. Ключи и конфиг
  приложения туда не копируются; переменные `ANYA_*` имеют приоритет.
- `voice.json` — выбранные микрофон/модель/голос и параметры записи/синтеза.
- `desktop.json` — поведение окна и горячие клавиши; при повреждении
  используются умолчания с предупреждением.
- `search.json` — провайдер веб-поиска и endpoint; `cloud.json` — провайдер,
  адрес и модель облака, ключ API хранится только в Windows Credential Manager.

Таблица `Entries` SQLite содержит идентификатор записи, время UTC, имя сессии
и либо пару `Question`/`Answer`, либо `Tool`/`Status`. История по умолчанию
выключена: чат «Основной» живёт в памяти, SQLite пишет именованные чаты и
режим с `ANYA_SAVE_HISTORY=1` (либо включённый в настройках). Сохраняется до
4096 символов каждого сообщения, модель получает до восьми последних пар.
Поиск по истории отдаёт страницы по 50 записей, догрузка сообщений — по 30.
Экспорт пишет JSON в `Exports/history-<UTC>.json`. Аудит пишется на этапе
выполнения или решения (`Executed`/`Denied`/`Failed`) без аргументов и
результата. Файл базы создаётся при первом обращении к истории или аудиту.

## Тесты и примеры

В `tests/` лежат пять xUnit-проектов: `Brains.Tests`, `Application.Tests`,
`Plugins.Tests`, `Studio.Tests`, `Cli.Tests`. В `Studio.Tests` помимо общих
проверок есть регрессии для истории (`HistoryTests`), сохранения настроек и
валидации (`SettingsRegressionTests`), отмены/занятости моста
(`BridgeReliabilityTests`), голоса (`VoiceSettingsTests`, `VoiceTests`),
инструментов (`ToolSettingsTests`), режимов (`ModeSwitchTests`), поиска
(`SearchSettingsTests`), окна (`DesktopSettingsTests`) и облака
(`CloudRuntimeTests`). В `Cli.Tests/IntegrationTests.cs` — проверки на
границах компонентов. Пример плагина с манифестом — в
`samples/AnyaAssistant.Plugins.Sample`. Инструкции по запуску — в
[CLI_USAGE.md](CLI_USAGE.md).
