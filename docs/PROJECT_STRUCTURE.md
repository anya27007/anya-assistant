# Структура решения

[Анализ архитектуры](ANALYSIS.md) · [Провайдеры DLL](PROVIDERS.md) · [Схема SQLite](DATA_MODEL.md)

В корне находится AnyaAssistant.slnx. Все проекты собираются для .NET 10,
версии NuGet-пакетов централизованы в `Directory.Packages.props`
(`ManagePackageVersionsCentrally`), общие свойства — в `Directory.Build.props`.

| Проект в src/AnyaAssistant.* | Где искать реализацию |
| --- | --- |
| Abstractions | Interfaces, Models и Tools содержат контракты, имена инструментов и проверку аргументов |
| Application | Agent/AgentService управляет циклом и подтверждениями. Chat/ChatSession — единое ядро диалога: профиль, чат, история, команды, маршрутизация запросов и локальный streaming; ChatSettingsService держит единую логику `/config`, ключей Cloud API и настроек поиска (CLI-команды только делегируют); BrainMode/BrainModes описывают режимы. LiveChat, ChatIntent, Profile и порт хранения `IChatSessionStorage` также здесь. Permissions, Workspaces, Tools и Plugins отвечают за разрешения, область проекта, валидацию аргументов, реестр и загрузку DLL с `plugins.lock` и списком доверенных |
| Brains | CommandOnly разбирает локальные команды, Local и Cloud используют Shared/BrainProtocol для сборки промпта и разбора ответа |
| Platform | Applications собирает каталог Windows, включая ярлыки, реестр, системные и упакованные приложения (AUMID). Files/Process/Terminal — общие адаптеры ОС для Windows и Linux: корзина/проводник или xdg-open, безопасный запуск процессов без shell, shell-команды (cmd.exe или /bin/sh). Git в Platform не входит |
| Infrastructure | Persistence/ConversationStore хранит сообщения и аудит в SQLite через EF Core. Security/WindowsSecretStore читает общие учётные данные Windows |
| Plugins.System | Tools содержит запуск приложения с подтверждением, выполнение shell-команд (`system.run_command`) и инструменты чтения системных данных |
| Plugins.Code | Tools содержит список, поиск, чтение, запись, правку и удаление в корзину файлов, Git-инструменты (`git_status/log/diff/branch/commit`), GitClient поверх ProcessRunner, DirectoryLease и список запретных путей с секретами. Команды сборки/тестов и контрольные точки — в планах |
| Plugins.Web | Tools содержит HTTPS-клиент, проверку адресов, Google, SearXNG и Bing RSS |
| Cli | Hosting/ServiceRegistration собирает зависимости и подключает `ChatSession` к TUI и one-shot `ask`, Input разбирает аргументы, Commands выполняет команды и отображает результат, Ui/ChatWindow — только интерфейс |
| UiBridge | ChatBridge проверяет размер, тип и схему сообщений. Передаёт вопросы, ответы, решения и голосовые события. Структура: `Messages/` — типизированные сообщения и исходящие конверты, `Validation/` — `MessageValidator`, `Handlers/` — обработчики State/Cloud/Ask/Voice/Speak и диспетчер |
| Runtime | RuntimeServices регистрирует общие сервисы и `ChatSession`, CloudRuntime хранит облачный профиль OpenRouter/OpenAI и ключ через Windows Credential Manager, FileChatSessionStorage хранит профиль и сообщения, StudioSession — тонкая оболочка для Console.cmd и Desktop.cmd, LegacyDataMigration переносит старые данные. Пространство имён `AnyaAssistant.Runtime` |
| Desktop | Photino открывает встроенный HTML. Обработчик app:// выдаёт ресурсы из сборки |

## Поставка инструментов

[Штатные плагины](PLUGINS.md) реализуют IAnyaPlugin (API v1) из Abstractions. Runtime передаёт PluginContext в конструктор. Реализация ReviewedWriter находится в Code, фабрика поиска в Web.

## Хранение

Каталог данных по умолчанию — `%LOCALAPPDATA%\AnyaAssistant` (переопределяется
`--data-dir`, `ANYA_DATA`, устаревшим `ANYA_STUDIO_DATA`). Таблица Entries
содержит идентификатор записи, время UTC, имя сессии и либо пару
Question/Answer, либо Tool/Status. История по умолчанию выключена: Studio хранит
чат «Основной» в памяти, а SQLite пишет именованные чаты и режим
`ANYA_SAVE_HISTORY=1`. Для истории сохраняется до 4096 символов каждого
сообщения, модель получает до восьми последних пар. Смена имени сессии не
удаляет предыдущие строки. Аудит пишется на этапе выполнения или решения
(`Executed`/`Denied`/`Failed`), без аргументов и результата. Файл базы
создаётся при первом обращении к истории или аудиту.

## Тесты и примеры

Пять проектов xUnit в tests проверяют ядро, обработчики команд, модели
и инструменты. В Cli.Tests/IntegrationTests.cs находятся проверки на границах
компонентов. Пример плагина с манифестом расположен в samples/AnyaAssistant.Plugins.Sample.
Инструкции по запуску приведены в [CLI_USAGE.md](CLI_USAGE.md).
